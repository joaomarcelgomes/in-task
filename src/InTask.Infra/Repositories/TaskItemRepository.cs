using InTask.Observability;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Dapper;
using InTask.Domain.Entities;
using InTask.Domain.Exceptions;
using InTask.Domain.Repositories;
using InTask.Infra.Contracts.Events;
using InTask.Infra.Messaging;
using Npgsql;

namespace InTask.Infra.Repositories;

public sealed class TaskItemRepository(NpgsqlDataSource dataSource) : ITaskItemRepository
{
    public async IAsyncEnumerable<TaskItem> ListAsync(bool? isCompleted, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        const string query = """
            SELECT "Id", "Title", "Description", "IsCompleted", "CompletedAt", "CreatedAt", "UpdatedAt"
            FROM "TaskItems"
            WHERE "DeletedAt" IS NULL AND (CAST(@IsCompleted AS boolean) IS NULL OR "IsCompleted" = @IsCompleted)
            ORDER BY "CreatedAt" DESC, "Id" DESC
            """;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = connection.QueryUnbufferedAsync<TaskItem>(query, new { IsCompleted = isCompleted });
        await foreach (var task in rows.WithCancellation(cancellationToken))
        {
            yield return task;
        }
    }

    public async Task<TaskItem?> UpdateAsync(Guid id, string title, string description, bool isCompleted, CancellationToken cancellationToken = default)
    {
        const string query = """
            UPDATE "TaskItems"
            SET "Title" = @Title, "Description" = @Description, "IsCompleted" = @IsCompleted,
                "CompletedAt" = CASE WHEN @IsCompleted THEN COALESCE("CompletedAt", statement_timestamp()) END,
                "UpdatedAt" = CASE
                    WHEN ("Title", "Description", "IsCompleted") IS DISTINCT FROM (@Title, @Description, @IsCompleted)
                    THEN GREATEST("UpdatedAt", statement_timestamp()) ELSE "UpdatedAt" END
            WHERE "Id" = @Id AND "DeletedAt" IS NULL
            RETURNING "Id", "Title", "Description", "IsCompleted", "CompletedAt", "CreatedAt", "UpdatedAt"
            """;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var command = new CommandDefinition(query, new { Id = id, Title = title, Description = description, IsCompleted = isCompleted },
            cancellationToken: cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<TaskItem>(command);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        const string query = """
            UPDATE "TaskItems" SET "DeletedAt" = statement_timestamp()
            WHERE "Id" = @Id AND "DeletedAt" IS NULL
            """;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var command = new CommandDefinition(query, new { Id = id }, cancellationToken: cancellationToken);
        return await connection.ExecuteAsync(command) == 1;
    }

    public async Task<Guid> AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default, Guid? requestId = null)
    {
        using var span = Telemetry.Activities.StartActivity("task.create and enqueue");
        try
        {
            return await PersistCreationAsync(taskItem, requestId, cancellationToken);
        }
        catch (Exception error)
        {
            span?.SetStatus(ActivityStatusCode.Error, error.GetType().Name);
            throw;
        }
    }

    private async Task<Guid> PersistCreationAsync(TaskItem taskItem, Guid? requestId, CancellationToken cancellationToken)
    {
        const string insertTask = """
            INSERT INTO "TaskItems" ("Id", "Title", "Description", "IsCompleted", "CompletedAt", "CreatedAt", "UpdatedAt")
            VALUES (@Id, @Title, @Description, @IsCompleted, @CompletedAt, @CreatedAt, @UpdatedAt)
            """;

        const string insertEvent = """
            INSERT INTO "OutboxMessages" ("Id", "TaskId", "EventType", "Payload", "OccurredAt", "NextAttemptAt", "TraceParent", "TraceState")
            VALUES (@EventId, @Id, @EventType, CAST(@Payload AS jsonb), @OccurredAt, @OccurredAt, @TraceParent, @TraceState)
            """;

        var created = new TaskCreatedV2(taskItem.Id, taskItem.Title, taskItem.Description ?? string.Empty,
            taskItem.IsCompleted ? TaskCreatedV2.Completed : TaskCreatedV2.Pending, taskItem.CreatedAt, taskItem.UpdatedAt);
        var message = new
        {
            EventId = Guid.CreateVersion7(),
            taskItem.Id,
            TaskCreatedV2.EventType,
            Payload = JsonSerializer.Serialize(created, JsonSerializerOptions.Web),
            TraceParent = Activity.Current?.Id,
            TraceState = Activity.Current?.TraceStateString,
            OccurredAt = created.CreatedAt
        };
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (requestId.HasValue)
        {
            var existingId = await ReserveRequestAsync(connection, transaction, requestId.Value, taskItem, cancellationToken);
            if (existingId.HasValue)
            {
                await transaction.CommitAsync(cancellationToken);
                return existingId.Value;
            }
        }
        await connection.ExecuteAsync(new CommandDefinition(insertTask, taskItem, transaction, cancellationToken: cancellationToken));
        await connection.ExecuteAsync(new CommandDefinition(insertEvent, message, transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
        OutboxMetrics.Created.Add(1);
        return taskItem.Id;
    }

    private static async Task<Guid?> ReserveRequestAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid requestId, TaskItem task, CancellationToken token)
    {
        const string reserve = """
            INSERT INTO "CreateTaskRequests" ("RequestId", "Fingerprint", "TaskId")
            VALUES (@RequestId, @Fingerprint, @TaskId) ON CONFLICT ("RequestId") DO NOTHING
            """;
        var fingerprint = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[] { task.Title, task.Description }));
        var parameters = new { RequestId = requestId, Fingerprint = fingerprint, TaskId = task.Id };
        if (await connection.ExecuteAsync(new CommandDefinition(reserve, parameters, transaction, cancellationToken: token)) == 1)
        {
            return null;
        }

        const string lookup = """
            SELECT "TaskId" FROM "CreateTaskRequests" WHERE "RequestId" = @RequestId AND "Fingerprint" = @Fingerprint
            """;
        return await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(lookup, parameters, transaction, cancellationToken: token))
            ?? throw new IdempotencyConflictException();
    }
}
