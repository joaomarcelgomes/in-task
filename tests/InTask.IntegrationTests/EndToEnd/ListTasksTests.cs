using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using Xunit;

namespace InTask.IntegrationTests.EndToEnd;

public class ListTasksTests(TaskGatewayFixture system) : IClassFixture<TaskGatewayFixture>, IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        await using var connection = await system.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            """TRUNCATE "TaskItems", "OutboxMessages", "CreateTaskRequests" """, cancellationToken: TestContext.Current.CancellationToken));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Fact]
    public async Task ListTasks_ShouldReturnEmptyArray_WhenThereAreNoTasks()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;

        // Act
        var items = await ReadItemsAsync("/api/tasks", token);

        // Assert
        Assert.Empty(items);
    }

    [Fact]
    public async Task ListTasks_ShouldReturnWebTask_WhenCreatedThroughGateway()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var created = await system.Gateway.PostAsJsonAsync("/api/tasks",
            new { title = "Review", description = "Review the changes" }, token);
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);

        // Act
        var items = await ReadItemsAsync("/api/tasks", token);

        // Assert
        var task = Assert.Single(items);
        Assert.NotEqual(Guid.Empty, task.GetProperty("id").GetGuid());
        Assert.Equal("Review", task.GetProperty("title").GetString());
        Assert.Equal("Review the changes", task.GetProperty("description").GetString());
        Assert.Equal("pending", task.GetProperty("status").GetString());
        Assert.Equal(task.GetProperty("createdAt").GetDateTimeOffset(), task.GetProperty("updatedAt").GetDateTimeOffset());
    }

    [Theory]
    [InlineData("pending", 1)]
    [InlineData("completed", 2)]
    public async Task ListTasks_ShouldReturnMatchingTasks_WhenFiltered(string status, int expectedCount)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        await SeedTasksAsync(0, token);

        // Act
        var items = await ReadItemsAsync($"/api/tasks?status={status}", token);

        // Assert
        Assert.Equal(expectedCount, items.Length);
        Assert.All(items, item => Assert.Equal(status, item.GetProperty("status").GetString()));
    }

    [Fact]
    public async Task ListTasks_ShouldReturnAllItemsInOrder_WhenResponseExceedsGrpcMessageLimit()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        const int descriptionLength = 2 * 1024 * 1024;
        await SeedTasksAsync(descriptionLength, token);

        // Act
        var items = await ReadItemsAsync("/api/tasks", token);

        // Assert
        Assert.Equal(new[] { "2", "1", "3" }, items.Select(item => item.GetProperty("title").GetString()));
        Assert.All(items, item => Assert.Equal(descriptionLength, item.GetProperty("description").GetString()!.Length));
    }

    private async Task SeedTasksAsync(int descriptionLength, CancellationToken token)
    {
        const string insert = """
            INSERT INTO "TaskItems" ("Id", "Title", "Description", "IsCompleted", "CreatedAt", "UpdatedAt")
            SELECT lpad(n::text, 32, '0')::uuid, n::text, repeat('a', @DescriptionLength), n > 1,
                   CASE WHEN n = 3 THEN timestamptz '2020-01-01Z' ELSE timestamptz '2021-01-01Z' END, now()
            FROM generate_series(1, 3) AS n
            """;
        await using var connection = await system.Database.OpenConnectionAsync(token);
        await connection.ExecuteAsync(new CommandDefinition(insert, new { DescriptionLength = descriptionLength }, cancellationToken: token));
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("")]
    public async Task ListTasks_ShouldReturnBadRequest_WhenStatusIsInvalid(string status)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;

        // Act
        using var response = await system.Gateway.GetAsync($"/api/tasks?status={status}", token);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<JsonElement[]> ReadItemsAsync(string path, CancellationToken token)
    {
        using var response = await system.Gateway.GetAsync(path, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(token);
        return body.GetProperty("items").EnumerateArray().ToArray();
    }
}
