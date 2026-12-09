using Dapper;
using InTask.Infra.Contracts.Outbox;
using Npgsql;

namespace InTask.Infra.Repositories;

internal sealed class OutboxRepository(NpgsqlDataSource dataSource)
{
    public async Task<ClaimedOutboxMessage?> ClaimNextAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            WITH pending AS (
                SELECT "Id" FROM "OutboxMessages"
                WHERE "PublishedAt" IS NULL AND "FailedAt" IS NULL AND "NextAttemptAt" <= now()
                ORDER BY "NextAttemptAt", "Id"
                LIMIT 1 FOR UPDATE SKIP LOCKED
            )
            UPDATE "OutboxMessages" AS message
            SET "Attempts" = message."Attempts" + 1,
                "NextAttemptAt" = clock_timestamp() + interval '1 minute'
            FROM pending
            WHERE message."Id" = pending."Id"
            RETURNING message."Id", message."EventType", message."Payload"::text AS "Payload", message."Attempts", message."NackCount", message."OccurredAt", message."TraceParent", message."TraceState"
            """;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<ClaimedOutboxMessage>(
            new CommandDefinition(sql, cancellationToken: cancellationToken));
    }

    public async Task<bool> MarkPublishedAsync(ClaimedOutboxMessage message, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE "OutboxMessages" SET "PublishedAt" = clock_timestamp()
            WHERE "Id" = @Id AND "Attempts" = @Attempts AND "PublishedAt" IS NULL
            """;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(sql, new { message.Id, message.Attempts }, cancellationToken: cancellationToken)) == 1;
    }

    public async Task<bool> ScheduleRetryAsync(ClaimedOutboxMessage message, TimeSpan delay, int nackCount, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE "OutboxMessages" SET "NextAttemptAt" = clock_timestamp() + @Delay, "NackCount" = @NackCount
            WHERE "Id" = @Id AND "Attempts" = @Attempts AND "PublishedAt" IS NULL
            """;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteAsync(new CommandDefinition(sql, new { message.Id, message.Attempts, Delay = delay, NackCount = nackCount }, cancellationToken: cancellationToken)) == 1;
    }

    public async Task<bool> FailAsync(ClaimedOutboxMessage message, string reason, int nackCount, CancellationToken token)
    {
        const string sql = """
            UPDATE "OutboxMessages" SET "FailedAt" = clock_timestamp(), "FailureReason" = @Reason, "NackCount" = @NackCount
            WHERE "Id" = @Id AND "Attempts" = @Attempts AND "PublishedAt" IS NULL
            """;
        await using var connection = await dataSource.OpenConnectionAsync(token);
        return await connection.ExecuteAsync(new CommandDefinition(sql, new { message.Id, message.Attempts, Reason = reason, NackCount = nackCount }, cancellationToken: token)) == 1;
    }
}
