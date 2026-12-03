extern alias GrpcHost;

using System.Diagnostics;
using Dapper;
using Grpc.Net.Client;
using InTask.Host.Grpc.Tasks.Contracts;
using InTask.Host.Worker;
using Microsoft.Extensions.Hosting;
using Npgsql;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Xunit;
using Xunit.Sdk;
using TasksGrpcHost = GrpcHost::InTask.Host.Grpc.Tasks.TasksGrpcHost;

namespace InTask.IntegrationTests.EndToEnd;

public sealed class TaskSystemFixture : IAsyncLifetime
{
    private readonly DisposalTracker _resources = new();
    private NpgsqlDataSource _database = null!;
    private IChannel _queue = null!;
    public TaskService.TaskServiceClient Client { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var token = TestContext.Current.CancellationToken;
        var postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
        _resources.Add(postgres);
        var rabbit = new RabbitMqBuilder("rabbitmq:4-management-alpine").Build();
        _resources.Add(rabbit);
        await Task.WhenAll(postgres.StartAsync(token), rabbit.StartAsync(token));
        await DatabaseSchema.ApplyAsync(postgres, token);

        var databaseSetting = $"--ConnectionStrings:InTask={postgres.GetConnectionString()}";
        var api = TasksGrpcHost.Build([databaseSetting, "--urls=http://127.0.0.1:0", "--Kestrel:EndpointDefaults:Protocols=Http2"]);
        await StartHostAsync(api, token);
        var worker = OutboxWorkerHost.Build([databaseSetting, $"--ConnectionStrings:RabbitMQ={rabbit.GetConnectionString()}"]);
        await StartHostAsync(worker, token);

        var grpc = GrpcChannel.ForAddress(api.Urls.Single());
        _resources.Add(grpc);
        Client = new TaskService.TaskServiceClient(grpc);
        _database = NpgsqlDataSource.Create(postgres.GetConnectionString());
        _resources.Add(_database);
        var factory = new ConnectionFactory { Uri = new Uri(rabbit.GetConnectionString()) };
        var connection = await factory.CreateConnectionAsync(token);
        _resources.Add(connection);
        _queue = await connection.CreateChannelAsync(cancellationToken: token);
        _resources.Add(_queue);
    }

    private async Task StartHostAsync(IHost host, CancellationToken token)
    {
        _resources.Add(host);
        await host.StartAsync(token);
        _resources.AddAsyncAction(async () => await host.StopAsync(TimeSpan.FromSeconds(15)));
    }

    internal async Task<PublishedTask> WaitForPublishedTaskAsync(Guid requestId, CancellationToken token)
    {
        const string query = """
            SELECT t."Id" AS "TaskId", t."Title", t."Description", e."Id" AS "EventId"
            FROM "CreateTaskRequests" r
            JOIN "TaskItems" t ON t."Id" = r."TaskId"
            JOIN "OutboxMessages" e ON e."TaskId" = t."Id"
            WHERE r."RequestId" = @RequestId AND e."EventType" = 'TaskCreated.v1' AND e."PublishedAt" IS NOT NULL
            """;
        await using var sql = await _database.OpenConnectionAsync(token);
        var command = new CommandDefinition(query, new { RequestId = requestId }, cancellationToken: token);
        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TimeSpan.FromMinutes(2))
        {
            var task = await sql.QuerySingleOrDefaultAsync<PublishedTask>(command);
            if (task is not null)
            {
                return task;
            }
            await Task.Delay(TimeSpan.FromMilliseconds(500), token);
        }
        throw new TimeoutException($"Hangfire did not confirm TaskCreated.v1 for request {requestId} within two minutes.");
    }

    internal async Task<BasicGetResult?> ReadTaskCreatedMessageAsync(CancellationToken token)
    {
        return await _queue.BasicGetAsync("intask.task-created.v1", autoAck: true, token);
    }

    public ValueTask DisposeAsync() => _resources.DisposeAsync();

    internal sealed record PublishedTask(Guid TaskId, string Title, string Description, Guid EventId);
}
