using System.Diagnostics;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace InTask.Observability;

public static class Telemetry
{
    public static readonly ActivitySource Activities = new("InTask");
    public static readonly Meter Meter = new("InTask");
    private static readonly Gauge<int> Readiness = Meter.CreateGauge<int>("intask.service.ready");

    public static void AddInTaskTelemetry(this IHostApplicationBuilder builder, string service)
    {
        if (string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
            return;

        builder.Services.AddHealthChecks();
        builder.Services.AddSingleton<IHealthCheckPublisher, ReadinessPublisher>();
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(service, autoGenerateServiceInstanceId: true))
            .WithTracing(tracing => tracing
                .AddProcessor(new DatabaseSpanProcessor())
                .AddAspNetCoreInstrumentation()
                .AddSource("System.Net.Http", "Grpc.Net.Client", "Npgsql", Activities.Name))
            .WithMetrics(metrics => metrics.AddMeter("System.Runtime", "Microsoft.AspNetCore.Hosting",
                "InTask.Outbox", Meter.Name))
            .WithLogging(logging => { }, options => options.IncludeFormattedMessage = true)
            .UseOtlpExporter();
    }

    private sealed class ReadinessPublisher : IHealthCheckPublisher
    {
        public Task PublishAsync(HealthReport report, CancellationToken cancellationToken)
        {
            Readiness.Record(report.Status == HealthStatus.Healthy ? 1 : 0);
            return Task.CompletedTask;
        }
    }
}
