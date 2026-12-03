using System.Text;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace InTask.Infra.Messaging;

public sealed class TaskCreatedPublisher(ConnectionFactory factory) : IAsyncDisposable
{
    private const string QueueName = "intask.task-created.v1";
    private readonly SemaphoreSlim _publishLock = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    internal async Task PublishAsync(Guid messageId, string eventType, string payload, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        var token = deadline.Token;
        await _publishLock.WaitAsync(token);
        try
        {
            var channel = await GetChannelAsync(token);
            var properties = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                Type = eventType,
                MessageId = messageId.ToString()
            };
            await channel.BasicPublishAsync(string.Empty, QueueName, mandatory: true, properties,
                Encoding.UTF8.GetBytes(payload), token);
        }
        catch (PublishException exception) when (exception.IsReturn && _channel is not null)
        {
            var unroutableChannel = _channel;
            _channel = null;
            await unroutableChannel.DisposeAsync();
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
            await channel.QueueDeclareAsync(QueueName, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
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
