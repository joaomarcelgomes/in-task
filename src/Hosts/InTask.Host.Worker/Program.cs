using InTask.Host.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Npgsql;

if (args is ["--check-ready"])
{
    var configuration = Host.CreateApplicationBuilder().Configuration;
    var connection = configuration.GetConnectionString("InTask")
        ?? throw new InvalidOperationException("Connection string 'InTask' is required.");
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
    try
    {
        return await WorkerReadiness.CheckAsync(connection, Environment.MachineName, timeout.Token) ? 0 : 1;
    }
    catch (Exception ex) when (ex is NpgsqlException or OperationCanceledException or TimeoutException)
    {
        return 1;
    }
}

using var host = OutboxWorkerHost.Build(args);
await host.RunAsync();
return 0;
