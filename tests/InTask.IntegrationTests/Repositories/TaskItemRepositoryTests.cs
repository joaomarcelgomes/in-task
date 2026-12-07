using System.Text.Json;
using Dapper;
using InTask.Domain.Entities;
using InTask.Domain.Exceptions;
using InTask.Domain.Factories;
using InTask.Infra.Repositories;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace InTask.IntegrationTests.Repositories;

public class TaskItemRepositoryTests
{
    [Fact]
    public async Task ListAsync_ShouldReturnPersistedDates_WhenTaskHasBeenCompleted()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
        await postgres.StartAsync(token);
        await DatabaseSchema.ApplyAsync(postgres, token);
        await using var database = NpgsqlDataSource.Create(postgres.GetConnectionString());
        var repository = new TaskItemRepository(database);
        var createdAt = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var task = new TaskItem
        {
            Id = Guid.NewGuid(),
            Title = "Review",
            Description = "Reviewed",
            IsCompleted = true,
            CreatedAt = createdAt,
            CompletedAt = createdAt.AddDays(1),
            UpdatedAt = createdAt.AddDays(2)
        };
        await repository.AddAsync(task, token);

        // Act
        var result = await repository.ListAsync(true, token).SingleAsync(token);

        // Assert
        Assert.Equal(task.CreatedAt, result.CreatedAt);
        Assert.Equal(task.CompletedAt, result.CompletedAt);
        Assert.Equal(task.UpdatedAt, result.UpdatedAt);
    }

    [Fact]
    public async Task ListAsync_ShouldPreserveCreationTime_WhenExistingTasksAreMigrated()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
        await postgres.StartAsync(token);
        await using var database = NpgsqlDataSource.Create(postgres.GetConnectionString());
        await using var connection = await database.OpenConnectionAsync(token);
        var originalSchema = await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Schema", "Migrations", "001_task_outbox.sql"), token);
        await connection.ExecuteAsync(new CommandDefinition(originalSchema, cancellationToken: token));
        var created = new DateTimeOffset(2024, 2, 3, 4, 5, 6, TimeSpan.Zero);
        const string seed = """
            INSERT INTO "TaskItems" ("Id", "Title", "IsCompleted", "UpdatedAt") VALUES (@Id, 'Legacy', false, @Created)
            """;
        await connection.ExecuteAsync(new CommandDefinition(seed, new
        {
            Id = Guid.NewGuid(),
            Created = created
        }, cancellationToken: token));

        // Act
        await DatabaseSchema.ApplyAsync(postgres, token);
        const string update = """UPDATE "TaskItems" SET "UpdatedAt" = now()""";
        await connection.ExecuteAsync(new CommandDefinition(update, cancellationToken: token));
        await DatabaseSchema.ApplyAsync(postgres, token);
        var items = await new TaskItemRepository(database).ListAsync(null, token).ToListAsync(token);

        // Assert
        var task = Assert.Single(items);
        Assert.Equal(created, task.CreatedAt);
        Assert.True(task.UpdatedAt > task.CreatedAt);
    }

    [Fact]
    public async Task AddAsync_ShouldPersistTaskAndPendingEvent_WhenTaskIsNew()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
        await postgres.StartAsync(cancellationToken);
        await using var dataSource = NpgsqlDataSource.Create(postgres.GetConnectionString());
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await DatabaseSchema.ApplyAsync(postgres, cancellationToken);
        var repository = new TaskItemRepository(dataSource);
        var task = new TaskItem
        {
            Id = Guid.CreateVersion7(),
            Title = "Review",
            Description = "Review the changes",
            CreatedAt = new DateTimeOffset(2026, 1, 14, 10, 30, 0, TimeSpan.Zero),
            UpdatedAt = new DateTimeOffset(2026, 1, 15, 10, 30, 0, TimeSpan.Zero)
        };

        // Act
        await repository.AddAsync(task, cancellationToken);

        // Assert
        const string query = """
            SELECT "Id", "Title", "Description", "IsCompleted", "CompletedAt", "UpdatedAt"
            FROM "TaskItems"
            WHERE "Id" = @Id
            """;
        var saved = await connection.QuerySingleAsync<TaskItem>(new CommandDefinition(query, new { task.Id }, cancellationToken: cancellationToken));
        Assert.Equal(task.Id, saved.Id);
        Assert.Equal(task.Title, saved.Title);
        Assert.Equal(task.Description, saved.Description);
        Assert.Equal(task.UpdatedAt, saved.UpdatedAt);
        Assert.False(saved.IsCompleted);
        Assert.Null(saved.CompletedAt);
        const string eventQuery = """
            SELECT "Id", "EventType", "Payload"::text, "Attempts",
                   ("PublishedAt" IS NULL AND "NextAttemptAt" <= now()) AS "Pending"
            FROM "OutboxMessages" WHERE "TaskId" = @Id
            """;
        var message = await connection.QuerySingleAsync<(Guid Id, string Type, string Payload, int Attempts, bool Pending)>(
            new CommandDefinition(eventQuery, new { task.Id }, cancellationToken: cancellationToken));
        Assert.NotEqual(task.Id, message.Id);
        Assert.Equal("TaskCreated.v2", message.Type);
        Assert.Equal(0, message.Attempts);
        Assert.True(message.Pending);
        using var payload = JsonDocument.Parse(message.Payload);
        Assert.Equal(task.Id, payload.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(task.Title, payload.RootElement.GetProperty("title").GetString());
        Assert.Equal(task.Description, payload.RootElement.GetProperty("description").GetString());
        Assert.Equal("pending", payload.RootElement.GetProperty("status").GetString());
        Assert.Equal(task.CreatedAt, payload.RootElement.GetProperty("createdAt").GetDateTimeOffset());
        Assert.Equal(task.UpdatedAt, payload.RootElement.GetProperty("updatedAt").GetDateTimeOffset());
        Assert.False(payload.RootElement.TryGetProperty("taskId", out _));
    }

    [Fact]
    public async Task AddAsync_ShouldRollBackTask_WhenOutboxInsertFails()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
        await postgres.StartAsync(cancellationToken);
        await using var dataSource = NpgsqlDataSource.Create(postgres.GetConnectionString());
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await DatabaseSchema.ApplyAsync(postgres, cancellationToken);
        var repository = new TaskItemRepository(dataSource);
        var task = new TaskItem
        {
            Id = Guid.CreateVersion7(),
            Title = "Review",
            Description = "Review the changes",
            CreatedAt = new DateTimeOffset(2026, 1, 14, 10, 30, 0, TimeSpan.Zero),
            UpdatedAt = new DateTimeOffset(2026, 1, 15, 10, 30, 0, TimeSpan.Zero)
        };

        const string rejectEvent = """ALTER TABLE "OutboxMessages" ADD CONSTRAINT reject_event CHECK (false)""";
        await connection.ExecuteAsync(new CommandDefinition(rejectEvent, cancellationToken: cancellationToken));

        // Act
        var failure = await Assert.ThrowsAsync<PostgresException>(() => repository.AddAsync(task, cancellationToken));

        // Assert
        Assert.Equal("reject_event", failure.ConstraintName);
        const string exists = """SELECT EXISTS (SELECT 1 FROM "TaskItems" WHERE "Id" = @Id)""";
        Assert.False(await connection.ExecuteScalarAsync<bool>(
            new CommandDefinition(exists, new { task.Id }, cancellationToken: cancellationToken)));
    }

    [Fact]
    public async Task AddAsync_ShouldCreateOneTaskAndEvent_WhenConcurrentRequestsShareAKey()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        await using var postgres = new PostgreSqlBuilder("postgres:18-alpine").Build();
        await postgres.StartAsync(token);
        await DatabaseSchema.ApplyAsync(postgres, token);
        await using var dataSource = NpgsqlDataSource.Create(postgres.GetConnectionString());
        var repository = new TaskItemRepository(dataSource);
        var key = Guid.NewGuid();

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            repository.AddAsync(TaskItemFactory.Create("Review", "Original"), token, key)));
        await Assert.ThrowsAsync<IdempotencyConflictException>(() =>
            repository.AddAsync(TaskItemFactory.Create("Review", "Different"), token, key));

        // Assert
        Assert.Single(results.Distinct());
        await using var connection = await dataSource.OpenConnectionAsync(token);
        const string counts = """
            SELECT (SELECT count(*) FROM "TaskItems"), (SELECT count(*) FROM "OutboxMessages")
            """;
        Assert.Equal((1L, 1L), await connection.QuerySingleAsync<(long, long)>(
            new CommandDefinition(counts, cancellationToken: token)));
    }
}
