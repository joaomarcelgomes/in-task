using Hangfire;
using Hangfire.Server;
using InTask.Infra.Messaging;

namespace InTask.Host.Worker.Jobs;

public sealed class DispatchOutboxJob(IBackgroundJobClient jobs, OutboxDispatcher dispatcher)
{
    public Task ScheduleLanesAsync(PerformContext context, int lanes, CancellationToken token)
    {
        var until = context.BackgroundJob.CreatedAt.AddMinutes(1);
        if (DateTime.UtcNow >= until)
        {
            return Task.CompletedTask;
        }

        for (var lane = 0; lane < lanes; lane++)
        {
            token.ThrowIfCancellationRequested();
            jobs.Enqueue<DispatchOutboxJob>(job => job.DrainAsync(until, CancellationToken.None));
        }
        return Task.CompletedTask;
    }

    [Queue("outbox")]
    public async Task DrainAsync(DateTime untilUtc, CancellationToken token)
    {
        while (DateTime.UtcNow < untilUtc)
        {
            if (!await dispatcher.DispatchNextAsync(token))
            {
                await Task.Delay(TimeSpan.FromSeconds(1), token);
            }
        }
    }
}
