using Tasks;
using History;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

builder.Services.AddControllers();

builder.Services.AddGrpcClient<TasksService.TasksServiceClient>(o =>
{
    o.Address = new Uri(builder.Configuration["GrpcServices:TaskServiceUrl"] ?? "http://localhost:5001");
});

builder.Services.AddGrpcClient<HistoryService.HistoryServiceClient>(o =>
{
    o.Address = new Uri(builder.Configuration["GrpcServices:HistoryServiceUrl"] ?? "http://localhost:5002");
});

var app = builder.Build();

app.UseCors("AllowFrontend");
app.MapControllers();

app.Run();