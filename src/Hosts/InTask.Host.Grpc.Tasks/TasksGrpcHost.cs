using InTask.Observability;
using InTask.Application.UseCases;
using InTask.Domain.Repositories;
using InTask.Host.Grpc.Tasks.Interceptors;
using InTask.Host.Grpc.Tasks.Services;
using InTask.Infra.Repositories;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace InTask.Host.Grpc.Tasks;

public static class TasksGrpcHost
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddInTaskTelemetry("intask-grpc-tasks");
        var connectionString = builder.Configuration.GetConnectionString("InTask")
            ?? throw new InvalidOperationException("Connection string 'InTask' is required.");

        builder.Services.AddGrpc(options => options.Interceptors.Add<ValidationInterceptor>());
        builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        builder.Services.AddScoped<ITaskItemRepository, TaskItemRepository>();
        builder.Services.AddScoped<CreateTaskUseCase>();
        builder.Services.AddScoped<ListTasksUseCase>();
        builder.Services.AddScoped<UpdateTaskUseCase>();
        builder.Services.AddScoped<DeleteTaskUseCase>();

        builder.Services.AddGrpcHealthChecks(options =>
        {
            options.Services.Map("live", registration => registration.Name == "self");
            options.Services.Map("ready", _ => true);
        })
        .AddCheck("self", () => HealthCheckResult.Healthy())
        .AddCheck<PostgresHealthCheck>("postgres", timeout: TimeSpan.FromSeconds(2));

        var app = builder.Build();
        app.MapGrpcHealthChecksService();
        app.MapGrpcService<TaskService>();
        return app;
    }
}
