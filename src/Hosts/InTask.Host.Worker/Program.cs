using InTask.Host.Worker;
using Microsoft.Extensions.Hosting;

using var host = OutboxWorkerHost.Build(args);
await host.RunAsync();
