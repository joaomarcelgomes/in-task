using System.Diagnostics;
using InTask.Observability;
using InTask.Infra.Repositories;
using Microsoft.Extensions.Logging;
using Npgsql;
using RabbitMQ.Client.Exceptions;

namespace InTask.Infra.Messaging;

public sealed class OutboxDispatcher(
    NpgsqlDataSource dataSource,
    TaskCreatedPublisher publisher,
    ILogger<OutboxDispatcher> logger)
{
    private readonly OutboxRepository _outbox = new(dataSource);

    public async Task<bool> DispatchNextAsync(CancellationToken cancellationToken)
    {
        var message = await _outbox.ClaimNextAsync(cancellationToken);
        if (message is null)
        {
            return false;
        }

        using var dispatch = Telemetry.Activities.StartActivity("outbox.dispatch", ActivityKind.Internal,
            MessageTrace.Parent(message.TraceParent, message.TraceState));
        dispatch?.SetTag("messaging.message.id", message.Id.ToString());
        dispatch?.SetTag("intask.outbox.attempt", message.Attempts);
        var start = Stopwatch.GetTimestamp();
        try
        {
            await publisher.PublishAsync(message.Id, message.EventType, message.Payload, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            dispatch?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
            var nackCount = message.NackCount;
            if (exception is PublishException { IsReturn: false })
            {
                nackCount++;
            }
            if (RequiresIntervention(exception, nackCount))
            {
                if (await _outbox.FailAsync(message, exception.Message, nackCount, cancellationToken))
                {
                    OutboxMetrics.Failed.Add(1);
                    logger.LogError(exception, "Outbox message {MessageId} requires intervention.", message.Id);
                }
                return true;
            }

            var delay = TimeSpan.FromMinutes(1 << Math.Min(message.Attempts - 1, 5));
            if (await _outbox.ScheduleRetryAsync(message, delay, nackCount, cancellationToken))
            {
                OutboxMetrics.Deferred.Add(1);
                logger.LogWarning(exception, "Outbox message {MessageId} will retry after {Delay}.", message.Id, delay);
            }
            return exception is not BrokerUnreachableException;
        }

        OutboxMetrics.Confirmation.Record(Stopwatch.GetElapsedTime(start).TotalSeconds);
        if (await _outbox.MarkPublishedAsync(message, cancellationToken))
        {
            OutboxMetrics.Published.Add(1);
            OutboxMetrics.Delivery.Record((DateTime.UtcNow - message.OccurredAt).TotalSeconds);
        }
        return true;
    }

    private static bool RequiresIntervention(Exception exception, int nackCount) => exception switch
    {
        OperationInterruptedException { ShutdownReason: { ReplyCode: 406 } reason } =>
            reason.ReplyText.Contains("message size", StringComparison.OrdinalIgnoreCase),
        NotSupportedException => true,
        PublishException { IsReturn: false } => nackCount >= 8,
        _ => false
    };
}
