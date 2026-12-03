using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace InTask.IntegrationTests;

internal static class DatabaseSchema
{
    public static async Task ApplyAsync(PostgreSqlContainer postgres, CancellationToken token)
    {
        var schema = new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "Schema"));
        await postgres.CopyAsync(schema, "/tmp/intask-schema/", ct: token);
        var database = new NpgsqlConnectionStringBuilder(postgres.GetConnectionString());
        var result = await postgres.ExecAsync(
            ["psql", "-U", database.Username!, "-d", database.Database!, "-f", "/tmp/intask-schema/migrate.sql"], token);
        Assert.True(result.ExitCode == 0, result.Stderr);
    }
}
