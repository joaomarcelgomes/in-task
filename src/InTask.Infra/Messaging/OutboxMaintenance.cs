using Dapper;
using Npgsql;

namespace InTask.Infra.Messaging;

public sealed class OutboxMaintenance(NpgsqlDataSource dataSource)
{
    public async Task RecordOldestPendingAsync(CancellationToken token)
    {
        const string sql = """
            SELECT COALESCE(EXTRACT(EPOCH FROM now() - MIN("OccurredAt")), 0)::double precision
            FROM "OutboxMessages" WHERE "PublishedAt" IS NULL AND "FailedAt" IS NULL
            """;
        await using var connection = await dataSource.OpenConnectionAsync(token);
        OutboxMetrics.Oldest.Record(await connection.ExecuteScalarAsync<double>(new CommandDefinition(sql, cancellationToken: token)));
    }

    public async Task PurgePublishedAsync(int retentionDays, CancellationToken token)
    {
        const string sql = """
            DELETE FROM "OutboxMessages" WHERE "Id" IN (
                SELECT "Id" FROM "OutboxMessages" WHERE "PublishedAt" < now() - @Retention
                ORDER BY "PublishedAt" LIMIT 1000 FOR UPDATE SKIP LOCKED
            )
            """;
        await using var connection = await dataSource.OpenConnectionAsync(token);
        var command = new CommandDefinition(sql, new { Retention = TimeSpan.FromDays(retentionDays) }, cancellationToken: token);
        while (await connection.ExecuteAsync(command) == 1000)
        {
            token.ThrowIfCancellationRequested();
        }
    }
}
