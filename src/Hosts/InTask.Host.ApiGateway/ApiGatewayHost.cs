using InTask.Observability;
using Grpc.Health.V1;
using InTask.Host.Grpc.Tasks.Contracts;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace InTask.Host.ApiGateway;

public static class ApiGatewayHost
{
    private const string FrontendPolicy = "Frontend";

    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddInTaskTelemetry("intask-api-gateway");
        var taskServiceUrl = builder.Configuration["GrpcServices:TaskServiceUrl"]
            ?? throw new InvalidOperationException("Setting 'GrpcServices:TaskServiceUrl' is required.");
        var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

        builder.Services.AddCors(options => options.AddPolicy(FrontendPolicy, policy =>
        {
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
        }));
        builder.Services.AddControllers().AddApplicationPart(typeof(ApiGatewayHost).Assembly);
        builder.Services.AddGrpcClient<TaskService.TaskServiceClient>(options => options.Address = new Uri(taskServiceUrl))
            // A task accepted near the 4 MiB create limit also carries ID, status and timestamps on read.
            .ConfigureChannel(options => options.MaxReceiveMessageSize = 8 * 1024 * 1024);

        builder.Services.AddGrpcClient<Health.HealthClient>(options => options.Address = new Uri(taskServiceUrl));
        builder.Services.AddHealthChecks().AddCheck<TaskServiceHealthCheck>("task-service");

        var app = builder.Build();
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready");
        app.UseCors(FrontendPolicy);
        app.MapControllers();
        return app;
    }
}
