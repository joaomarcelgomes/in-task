using Grpc.Health.V1;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace InTask.Host.ApiGateway;

internal sealed class TaskServiceHealthCheck(Health.HealthClient client) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        var reply = await client.CheckAsync(new HealthCheckRequest { Service = "ready" },
            deadline: DateTime.UtcNow.AddSeconds(3), cancellationToken: cancellationToken);
        return reply.Status == HealthCheckResponse.Types.ServingStatus.Serving
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy();
    }
}
