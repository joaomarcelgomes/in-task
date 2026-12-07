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
    public async Task DispatchNextAsync_ShouldDeliverOriginalEvent_WhenTaskWasDeletedBeforePublication()
    {
        // Arrange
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
        var task = TaskItemFactory.Create("Review", "Original");
        var key = Guid.NewGuid();
        await repository.AddAsync(task, token, key);
        const string pendingEvent = """
            SELECT "Id" FROM "OutboxMessages" WHERE "TaskId" = @Id AND "PublishedAt" IS NULL
            """;
        var eventId = await sql.QuerySingleAsync<Guid>(new CommandDefinition(pendingEvent, new { task.Id }, cancellationToken: token));
        Assert.True(await repository.DeleteAsync(task.Id, token));
        var retry = TaskItemFactory.Create(task.Title, task.Description!);
        Assert.Equal(task.Id, await repository.AddAsync(retry, token, key));

        // Act
        var dispatched = await dispatcher.DispatchNextAsync(token);

        // Assert
        Assert.True(dispatched);
        var message = await channel.BasicGetAsync("intask.task-created.v2", autoAck: true, token);
        Assert.NotNull(message);
        Assert.Equal(eventId.ToString(), message.BasicProperties.MessageId);
        using var payload = JsonDocument.Parse(message.Body);
        Assert.Equal(task.Id, payload.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(task.Title, payload.RootElement.GetProperty("title").GetString());
        Assert.False(await dispatcher.DispatchNextAsync(token));
    }

    [Fact]
    public async Task DispatchNextAsync_ShouldPreservePayloadAndMessageId_WhenLegacyEventIsPending()
    {
        // Arrange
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
        var id = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var payload = JsonSerializer.Serialize(new { taskId = id, title = "Legacy", description = "Old task", createdAt = DateTimeOffset.UtcNow });
        const string insert = """
            INSERT INTO "TaskItems" ("Id", "Title", "IsCompleted", "UpdatedAt") VALUES (@Id, 'Legacy', false, now());
            INSERT INTO "OutboxMessages" ("Id", "TaskId", "EventType", "Payload", "OccurredAt", "NextAttemptAt")
            VALUES (@EventId, @Id, 'TaskCreated.v1', CAST(@Payload AS jsonb), now(), now());
            """;
        await sql.ExecuteAsync(new CommandDefinition(insert, new { Id = id, EventId = eventId, Payload = payload }, cancellationToken: token));

        // Act
        await dispatcher.DispatchNextAsync(token);

        // Assert
        var message = await channel.BasicGetAsync("intask.task-created.v1", autoAck: true, token);
        Assert.NotNull(message);
        Assert.Equal("TaskCreated.v1", message.BasicProperties.Type);
        Assert.Equal(eventId.ToString(), message.BasicProperties.MessageId);
        Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(System.Text.Json.Nodes.JsonNode.Parse(payload),
            System.Text.Json.Nodes.JsonNode.Parse(message.Body.Span)));
    }

    [Fact]
    public async Task DispatchNextAsync_ShouldDeliverEligibleAndDeferredEvents_WhenQueueIsDeleted()
    {
        // Arrange
        const string queue = "intask.task-created.v2";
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
        Assert.Equal(next.Id, deliveredPayload.RootElement.GetProperty("id").GetGuid());
        const string retryDue = """
            UPDATE "OutboxMessages" SET "NextAttemptAt" = now()
            WHERE "TaskId" = @Id AND "Attempts" = 1 AND "PublishedAt" IS NULL AND "NextAttemptAt" > now()
            """;
        Assert.Equal(1, await sql.ExecuteAsync(new CommandDefinition(retryDue, new { deferred.Id }, cancellationToken: token)));
        await dispatcher.DispatchNextAsync(token);
        var retried = await channel.BasicGetAsync(queue, autoAck: true, token);
        Assert.NotNull(retried);
        using var retriedPayload = JsonDocument.Parse(retried.Body);
        Assert.Equal(deferred.Id, retriedPayload.RootElement.GetProperty("id").GetGuid());
    }
}
