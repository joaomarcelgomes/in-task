using System.Net;
using System.Net.Http.Json;
using Grpc.Health.V1;
using Grpc.Net.Client;
using Npgsql;
using Xunit;
using ServingStatus = Grpc.Health.V1.HealthCheckResponse.Types.ServingStatus;

namespace InTask.IntegrationTests.EndToEnd;

public class HealthProbeTests(TaskGatewayFixture system) : IClassFixture<TaskGatewayFixture>
{
    [Fact]
    public async Task Readiness_ShouldFollowDatabaseAvailability_WhenConnectionsAreDisabledAndRestored()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var channel = GrpcChannel.ForAddress(system.TaskServiceAddress);
        var health = new Health.HealthClient(channel);
        var settings = new NpgsqlConnectionStringBuilder(system.Database.ConnectionString);
        var database = settings.Database!;
        // Use the fixture's original credentials. Npgsql redacts passwords on open data sources.
        await using var admin = new NpgsqlConnection(system.AdminConnectionString);
        await admin.OpenAsync(token);
        await AssertProbesAsync(health, ready: true, token);

        // Act
        try
        {
            await using var disable = admin.CreateCommand();
            disable.CommandText = $"ALTER DATABASE \"{database}\" ALLOW_CONNECTIONS false";
            await disable.ExecuteNonQueryAsync(token);
            await using var terminate = admin.CreateCommand();
            terminate.CommandText = "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = $1";
            terminate.Parameters.Add(new NpgsqlParameter { Value = database });
            await terminate.ExecuteNonQueryAsync(token);

            // Assert
            await AssertProbesAsync(health, ready: false, token);
        }
        finally
        {
            await using var restore = admin.CreateCommand();
            restore.CommandText = $"ALTER DATABASE \"{database}\" ALLOW_CONNECTIONS true";
            await restore.ExecuteNonQueryAsync(token);
        }
        await AssertProbesAsync(health, ready: true, token);
    }

    [Fact]
    public async Task CreateTask_ShouldAcceptTask_WhenBrokerIsAbsent()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;

        // Act
        using var ready = await system.Gateway.GetAsync("/health/ready", token);
        using var created = await system.Gateway.PostAsJsonAsync("/api/tasks", new { title = "Review", description = "Offline broker" }, token);

        // Assert
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
    }

    private async Task AssertProbesAsync(Health.HealthClient health, bool ready, CancellationToken token)
    {
        using var live = await system.Gateway.GetAsync("/health/live", token);
        using var readiness = await system.Gateway.GetAsync("/health/ready", token);
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        Assert.Equal(ready ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable, readiness.StatusCode);
        var grpcLive = await health.CheckAsync(new HealthCheckRequest { Service = "live" }, cancellationToken: token);
        var grpcReady = await health.CheckAsync(new HealthCheckRequest { Service = "ready" }, cancellationToken: token);
        Assert.Equal(ServingStatus.Serving, grpcLive.Status);
        Assert.Equal(ready ? ServingStatus.Serving : ServingStatus.NotServing, grpcReady.Status);
    }
}
