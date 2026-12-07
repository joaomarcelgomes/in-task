using System.Diagnostics;
using InTask.Observability;
using System.Text;
using InTask.Infra.Contracts.Events;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace InTask.Infra.Messaging;

public sealed class TaskCreatedPublisher(ConnectionFactory factory) : IAsyncDisposable
{
    private static readonly IReadOnlyDictionary<string, string> QueueByEventType = new Dictionary<string, string>
    {
        [TaskCreatedV1.EventType] = "intask.task-created.v1",
        [TaskCreatedV2.EventType] = "intask.task-created.v2"
    };
    private readonly SemaphoreSlim _publishLock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    internal async Task PublishAsync(Guid messageId, string eventType, string payload, CancellationToken cancellationToken)
    {
        if (!QueueByEventType.TryGetValue(eventType, out var queueName))
        {
            throw new NotSupportedException($"Event type '{eventType}' has no queue.");
        }

        using var send = Telemetry.Activities.StartActivity($"send {queueName}", ActivityKind.Producer);
        send?.SetTag("messaging.system", "rabbitmq");
        send?.SetTag("messaging.destination.name", queueName);
        send?.SetTag("messaging.message.id", messageId.ToString());
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        var token = deadline.Token;
        await _publishLock.WaitAsync(token);
        try
        {
            var channel = await GetChannelAsync(token);
            var properties = new BasicProperties
            {
                Headers = MessageTrace.Inject(Activity.Current),
                Persistent = true,
                ContentType = "application/json",
                Type = eventType,
                MessageId = messageId.ToString()
            };
            await channel.BasicPublishAsync(string.Empty, queueName, mandatory: true, properties,
                Encoding.UTF8.GetBytes(payload), token);
        }
        catch (Exception exception)
        {
            send?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
            if (exception is PublishException { IsReturn: true } && _channel is not null)
            {
                var unroutableChannel = _channel;
                _channel = null;
                await unroutableChannel.DisposeAsync();
            }
            throw;
        }
        finally
        {
            _publishLock.Release();
        }
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        if (_channel is not null)
        {
            await _channel.DisposeAsync();
            _channel = null;
        }

        if (_connection is null || !_connection.IsOpen)
        {
            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }
            _connection = await factory.CreateConnectionAsync(cancellationToken);
        }

        var options = new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);
        var channel = await _connection.CreateChannelAsync(options, cancellationToken);
        try
        {
            foreach (var queueName in QueueByEventType.Values)
            {
                await channel.QueueDeclareAsync(queueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            }
            _channel = channel;
            return channel;
        }
        catch
        {
            await channel.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }
        _publishLock.Dispose();
    }
}
