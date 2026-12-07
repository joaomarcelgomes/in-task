extern alias GrpcHost;
extern alias GatewayHost;

using Microsoft.AspNetCore.Builder;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;
using Xunit.Sdk;

namespace InTask.IntegrationTests.EndToEnd;

public sealed class TaskGatewayFixture : IAsyncLifetime
{
    private readonly DisposalTracker _resources = new();
    internal NpgsqlDataSource Database { get; private set; } = null!;
    internal string AdminConnectionString { get; private set; } = null!;
    internal Uri TaskServiceAddress { get; private set; } = null!;
    internal HttpClient Gateway { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var token = TestContext.Current.CancellationToken;
        var postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
        _resources.Add(postgres);
        await postgres.StartAsync(token);
        await DatabaseSchema.ApplyAsync(postgres, token);
        AdminConnectionString = new NpgsqlConnectionStringBuilder(postgres.GetConnectionString()) { Database = "template1" }.ConnectionString;
        Database = NpgsqlDataSource.Create(postgres.GetConnectionString());
        _resources.Add(Database);

        var api = GrpcHost::InTask.Host.Grpc.Tasks.TasksGrpcHost.Build(
            [$"--ConnectionStrings:InTask={postgres.GetConnectionString()}", "--urls=http://127.0.0.1:0",
                "--Kestrel:EndpointDefaults:Protocols=Http2"]);
        await StartAsync(api, token);
        TaskServiceAddress = new Uri(api.Urls.Single());
        var gateway = GatewayHost::InTask.Host.ApiGateway.ApiGatewayHost.Build(
            [$"--GrpcServices:TaskServiceUrl={api.Urls.Single()}", "--urls=http://127.0.0.1:0",
                "--Kestrel:EndpointDefaults:Protocols=Http1"]);
        await StartAsync(gateway, token);
        Gateway = new HttpClient { BaseAddress = new Uri(gateway.Urls.Single()) };
        _resources.Add(Gateway);
    }

    private async Task StartAsync(WebApplication host, CancellationToken token)
    {
        _resources.Add(host);
        await host.StartAsync(token);
        _resources.AddAsyncAction(async () => await host.StopAsync());
    }

    public ValueTask DisposeAsync() => _resources.DisposeAsync();
}
