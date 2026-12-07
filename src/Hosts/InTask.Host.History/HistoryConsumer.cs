using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace InTask.Host.History;

internal sealed class HistoryConsumer(
    ConnectionFactory factory, NpgsqlDataSource history, ILogger<HistoryConsumer> logger) : BackgroundService
{
    private const string Queue = "intask.task-created.v2";
    private const string ReadyFile = "/tmp/intask-history-ready";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        File.Delete(ReadyFile);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(error, "History consumer session failed. Retrying in five seconds.");
            }
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    private async Task ConsumeAsync(CancellationToken token)
    {
        await using var probe = history.CreateCommand("SELECT event_id FROM task_created_history LIMIT 0");
        await probe.ExecuteNonQueryAsync(token);

        await using var connection = await factory.CreateConnectionAsync(token);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: token);
        await channel.QueueDeclareAsync(Queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: token);
        await channel.BasicQosAsync(0, 1, global: false, token);

        var sessionEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        channel.ChannelShutdownAsync += (_, _) =>
        {
            sessionEnded.TrySetResult();
            return Task.CompletedTask;
        };
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.UnregisteredAsync += (_, _) =>
        {
            sessionEnded.TrySetResult();
            return Task.CompletedTask;
        };
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                await using var insert = history.CreateCommand("""
                    INSERT INTO task_created_history (event_id, payload)
                    VALUES ($1, $2) ON CONFLICT (event_id) DO NOTHING
                    """);
                insert.Parameters.AddWithValue(Guid.Parse(delivery.BasicProperties.MessageId!));
                insert.Parameters.AddWithValue(NpgsqlDbType.Jsonb, Encoding.UTF8.GetString(delivery.Body.Span));
                await insert.ExecuteNonQueryAsync(token);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, token);
            }
            catch (Exception error)
            {
                // Closing the channel returns the unacknowledged delivery to RabbitMQ.
                sessionEnded.TrySetException(error);
            }
        };

        await channel.BasicConsumeAsync(Queue, autoAck: false, consumer: consumer, cancellationToken: token);
        try
        {
            await File.WriteAllTextAsync(ReadyFile, string.Empty, token);
            await sessionEnded.Task.WaitAsync(token);
        }
        finally
        {
            File.Delete(ReadyFile);
        }
    }
}
