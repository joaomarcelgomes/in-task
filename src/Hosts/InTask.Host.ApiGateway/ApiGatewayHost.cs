using InTask.Host.Grpc.Tasks.Contracts;

namespace InTask.Host.ApiGateway;

public static class ApiGatewayHost
{
    private const string FrontendPolicy = "Frontend";

    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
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

        var app = builder.Build();
        app.UseCors(FrontendPolicy);
        app.MapControllers();
        return app;
    }
}
