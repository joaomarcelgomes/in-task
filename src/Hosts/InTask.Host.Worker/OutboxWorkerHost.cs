using InTask.Observability;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Hangfire;
using Hangfire.PostgreSql;
using InTask.Host.Worker.Jobs;
using InTask.Infra.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using RabbitMQ.Client;

namespace InTask.Host.Worker;

public static class OutboxWorkerHost
{
    public static IHost Build(string[] args)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder(args);
        builder.AddInTaskTelemetry("intask-worker");
        var postgres = builder.Configuration.GetConnectionString("InTask")
            ?? throw new InvalidOperationException("Connection string 'InTask' is required.");
        builder.Services.AddHealthChecks().AddAsyncCheck("worker-heartbeat", async token =>
            await WorkerReadiness.CheckAsync(postgres, Environment.MachineName, token)
                ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy());
        var rabbit = builder.Configuration.GetConnectionString("RabbitMQ")
            ?? throw new InvalidOperationException("Connection string 'RabbitMQ' is required.");
        var parallelism = builder.Configuration.GetValue("Outbox:Parallelism", 2);
        var workers = builder.Configuration.GetValue("Outbox:WorkersPerInstance", 2);
        var retentionDays = builder.Configuration.GetValue("Outbox:RetentionDays", 30);
        if (parallelism is < 1 or > 32 || workers is < 1 or > 32 || retentionDays is < 1 or > 3650)
        {
            throw new InvalidOperationException("Outbox:Parallelism and Outbox:WorkersPerInstance must be 1–32; Outbox:RetentionDays must be 1–3650.");
        }

        builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(postgres));
        builder.Services.AddSingleton(new ConnectionFactory { Uri = new Uri(rabbit) });
        builder.Services.AddScoped<TaskCreatedPublisher>();
        builder.Services.AddScoped<OutboxDispatcher>();
        builder.Services.AddScoped<OutboxMaintenance>();
        builder.Services.AddHangfire(config => config.UsePostgreSqlStorage(options => options.UseNpgsqlConnection(postgres)));
        builder.Services.AddHangfireServer(options =>
        {
            options.Queues = ["default"];
            options.WorkerCount = 2;
        });
        builder.Services.AddHangfireServer(options =>
        {
            options.Queues = ["outbox"];
            options.WorkerCount = workers;
        });

        var host = builder.Build();
        var jobs = host.Services.GetRequiredService<IRecurringJobManager>();
        // Keep the existing recurring ID when moving dispatch from the gRPC host.
        jobs.AddOrUpdate<DispatchOutboxJob>("dispatch-task-outbox",
            job => job.ScheduleLanesAsync(null!, parallelism, CancellationToken.None), Cron.Minutely);
        jobs.AddOrUpdate<OutboxMaintenance>("outbox-oldest-pending",
            job => job.RecordOldestPendingAsync(CancellationToken.None), Cron.Minutely);
        jobs.AddOrUpdate<OutboxMaintenance>("outbox-retention",
            job => job.PurgePublishedAsync(retentionDays, CancellationToken.None), Cron.Daily);
        return host;
    }
}
