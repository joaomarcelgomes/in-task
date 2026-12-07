using InTask.Application.UseCases;
using InTask.Domain.Repositories;
using InTask.Host.Grpc.Tasks.Interceptors;
using InTask.Host.Grpc.Tasks.Services;
using InTask.Infra.Repositories;
using Npgsql;

namespace InTask.Host.Grpc.Tasks;

public static class TasksGrpcHost
{
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var connectionString = builder.Configuration.GetConnectionString("InTask")
            ?? throw new InvalidOperationException("Connection string 'InTask' is required.");

        builder.Services.AddGrpc(options => options.Interceptors.Add<ValidationInterceptor>());
        builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(connectionString));
        builder.Services.AddScoped<ITaskItemRepository, TaskItemRepository>();
        builder.Services.AddScoped<CreateTaskUseCase>();
        builder.Services.AddScoped<ListTasksUseCase>();
        builder.Services.AddScoped<UpdateTaskUseCase>();
        builder.Services.AddScoped<DeleteTaskUseCase>();

        var app = builder.Build();
        app.MapGrpcService<TaskService>();
        return app;
    }
}
