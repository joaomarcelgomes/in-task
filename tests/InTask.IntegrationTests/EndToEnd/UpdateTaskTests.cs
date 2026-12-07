using System.Net;
using System.Net.Http.Json;
using Dapper;
using Xunit;

namespace InTask.IntegrationTests.EndToEnd;

public class UpdateTaskTests(TaskGatewayFixture system) : IClassFixture<TaskGatewayFixture>
{
    [Fact]
    public async Task UpdateTask_ShouldPersistEditsAndTransitions_WhenTaskExists()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        var task = await CreateTaskAsync(token);

        // Act
        var edited = await UpdateAsync(task.Id, "Edited", "pending", token);
        var completed = await UpdateAsync(task.Id, "Edited", "completed", token);
        var completedAt = await ReadCompletedAtAsync(task.Id, token);
        var completedIds = await ListIdsAsync("completed", token);
        var pendingBeforeReopen = await ListIdsAsync("pending", token);
        var replay = await UpdateAsync(task.Id, "Edited", "completed", token);
        var editedCompleted = await UpdateAsync(task.Id, "Reviewed", "completed", token);
        var afterEdit = await ReadCompletedAtAsync(task.Id, token);
        var reopened = await UpdateAsync(task.Id, "Reviewed", "pending", token);

        // Assert
        Assert.Equal("Edited", edited.Title);
        Assert.Equal("New description", edited.Description);
        Assert.Equal(task.Id, reopened.Id);
        Assert.Equal(task.CreatedAt, reopened.CreatedAt);
        Assert.True(edited.UpdatedAt > task.UpdatedAt);
        Assert.Equal("completed", completed.Status);
        Assert.Equal(completed.UpdatedAt, completedAt);
        Assert.Equal(completed, replay);
        Assert.Equal(completedAt, afterEdit);
        Assert.True(editedCompleted.UpdatedAt > completed.UpdatedAt);
        Assert.Contains(task.Id, completedIds);
        Assert.DoesNotContain(task.Id, pendingBeforeReopen);
        Assert.Equal("pending", reopened.Status);
        Assert.Null(await ReadCompletedAtAsync(task.Id, token));
        Assert.Contains(task.Id, await ListIdsAsync("pending", token));
        Assert.DoesNotContain(task.Id, await ListIdsAsync("completed", token));
    }

    [Theory]
    [InlineData("invalid", HttpStatusCode.BadRequest)]
    [InlineData("bedde118-9420-4923-b19b-97ff79216938", HttpStatusCode.NotFound)]
    public async Task UpdateTask_ShouldReturnExpectedError_WhenIdIsInvalidOrAbsent(string id, HttpStatusCode expected)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        var input = new { title = "Edited", description = "Text", status = "pending" };

        // Act
        using var response = await system.Gateway.PutAsJsonAsync($"/api/tasks/{id}", input, token);

        // Assert
        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData(null, "New", "completed")]
    [InlineData("New", null, "completed")]
    [InlineData("New", "New", "unknown")]
    public async Task UpdateTask_ShouldPreserveTask_WhenBodyIsInvalid(string? title, string? description, string status)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        var original = await CreateTaskAsync(token);

        // Act
        using var response = await system.Gateway.PutAsJsonAsync($"/api/tasks/{original.Id}", new { title, description, status }, token);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var list = await system.Gateway.GetFromJsonAsync<TaskList>("/api/tasks", token);
        Assert.Equal(original, Assert.Single(list!.Items, item => item.Id == original.Id));
    }

    private async Task<WebTask> CreateTaskAsync(CancellationToken token)
    {
        var title = Guid.NewGuid().ToString();
        using var response = await system.Gateway.PostAsJsonAsync("/api/tasks", new { title, description = "Original" }, token);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var list = await system.Gateway.GetFromJsonAsync<TaskList>("/api/tasks", token);
        return Assert.Single(list!.Items, item => item.Title == title);
    }

    private async Task<WebTask> UpdateAsync(Guid id, string title, string status, CancellationToken token)
    {
        using var response = await system.Gateway.PutAsJsonAsync($"/api/tasks/{id}", new { title, description = "New description", status }, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Assert.IsType<WebTask>(await response.Content.ReadFromJsonAsync<WebTask>(token));
    }

    private async Task<Guid[]> ListIdsAsync(string status, CancellationToken token)
    {
        var result = await system.Gateway.GetFromJsonAsync<TaskList>($"/api/tasks?status={status}", token);
        return result!.Items.Select(item => item.Id).ToArray();
    }

    private async Task<DateTimeOffset?> ReadCompletedAtAsync(Guid id, CancellationToken token)
    {
        await using var connection = await system.Database.OpenConnectionAsync(token);
        const string query = """SELECT "CompletedAt" FROM "TaskItems" WHERE "Id" = @Id""";
        return await connection.QuerySingleAsync<DateTime?>(new CommandDefinition(query, new { Id = id }, cancellationToken: token));
    }

    private sealed record TaskList(WebTask[] Items);
    private sealed record WebTask(Guid Id, string Title, string Description, string Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
}
