using System.Text.Json;
using Dapper;
using InTask.Domain.Factories;
using InTask.Infra.Messaging;
using InTask.Infra.Repositories;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using RabbitMQ.Client;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Xunit;

namespace InTask.IntegrationTests.Messaging;

public class OutboxDispatcherTests
{
    [Fact]
    public async Task DispatchNextAsync_ShouldDeliverEligibleAndDeferredEvents_WhenQueueIsDeleted()
    {
        // Arrange
        const string queue = "intask.task-created.v1";
        var token = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
        await using var rabbit = new RabbitMqBuilder("rabbitmq:4-management-alpine").Build();
        await Task.WhenAll(postgres.StartAsync(token), rabbit.StartAsync(token));
        await using var database = NpgsqlDataSource.Create(postgres.GetConnectionString());
        await using var sql = await database.OpenConnectionAsync(token);
        await DatabaseSchema.ApplyAsync(postgres, token);
        var factory = new ConnectionFactory { Uri = new Uri(rabbit.GetConnectionString()) };
        await using var publisher = new TaskCreatedPublisher(factory);
        await using var connection = await factory.CreateConnectionAsync(token);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: token);
        var dispatcher = new OutboxDispatcher(database, publisher, NullLogger<OutboxDispatcher>.Instance);
        var repository = new TaskItemRepository(database);
        await repository.AddAsync(TaskItemFactory.Create("Initial", "Initialize the publisher channel"), token);
        await dispatcher.DispatchNextAsync(token);
        await channel.QueueDeleteAsync(queue, ifUnused: false, ifEmpty: false, cancellationToken: token);
        var deferred = TaskItemFactory.Create("First", "Queue is missing");
        await repository.AddAsync(deferred, token);
        var next = TaskItemFactory.Create("Second", "Same batch");
        await repository.AddAsync(next, token);

        // Act
        await dispatcher.DispatchNextAsync(token);
        await dispatcher.DispatchNextAsync(token);

        // Assert
        var delivered = await channel.BasicGetAsync(queue, autoAck: true, token);
        Assert.NotNull(delivered);
        using var deliveredPayload = JsonDocument.Parse(delivered.Body);
        Assert.Equal(next.Id, deliveredPayload.RootElement.GetProperty("taskId").GetGuid());
        const string retryDue = """
            UPDATE "OutboxMessages" SET "NextAttemptAt" = now()
            WHERE "TaskId" = @Id AND "Attempts" = 1 AND "PublishedAt" IS NULL AND "NextAttemptAt" > now()
            """;
        Assert.Equal(1, await sql.ExecuteAsync(new CommandDefinition(retryDue, new { deferred.Id }, cancellationToken: token)));
        await dispatcher.DispatchNextAsync(token);
        var retried = await channel.BasicGetAsync(queue, autoAck: true, token);
        Assert.NotNull(retried);
        using var retriedPayload = JsonDocument.Parse(retried.Body);
        Assert.Equal(deferred.Id, retriedPayload.RootElement.GetProperty("taskId").GetGuid());
    }
}
