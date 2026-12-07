using Npgsql;

namespace InTask.Host.Worker;

internal static class WorkerReadiness
{
    // Hangfire runs separate scheduling and delivery servers in each worker pod.
    public static async Task<bool> CheckAsync(string connectionString, string hostname, CancellationToken token)
    {
        const string query = """
            SELECT COALESCE(bool_or(data->'Queues' ? 'default'), false)
               AND COALESCE(bool_or(data->'Queues' ? 'outbox'), false)
            FROM hangfire.server
            WHERE split_part(id, ':', 1) = lower($1)
              AND lastheartbeat > now() - interval '2 minutes'
            """;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(token);
        await using var command = new NpgsqlCommand(query, connection);
        command.Parameters.AddWithValue(hostname);
        return await command.ExecuteScalarAsync(token) is true;
    }
}
