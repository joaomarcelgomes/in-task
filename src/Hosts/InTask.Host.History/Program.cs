using InTask.Host.History;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using RabbitMQ.Client;

var builder = Host.CreateApplicationBuilder(args);
string ConnectionString(string name) => builder.Configuration.GetConnectionString(name)
    ?? throw new InvalidOperationException($"Connection string '{name}' is required.");

var history = ConnectionString("History");
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(history));
builder.Services.AddSingleton(new ConnectionFactory
{
    Uri = new Uri(ConnectionString("RabbitMQ")),
    AutomaticRecoveryEnabled = false // The consumer reopens the entire session on failure.
});
builder.Services.AddHostedService<HistoryConsumer>();
using var host = builder.Build();
await host.RunAsync();
