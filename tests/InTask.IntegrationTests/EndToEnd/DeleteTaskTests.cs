using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace InTask.IntegrationTests.EndToEnd;

public class DeleteTaskTests(TaskGatewayFixture system) : IClassFixture<TaskGatewayFixture>
{
    [Fact]
    public async Task DeleteTask_ShouldRemoveTaskFromListsAndRejectUpdates_WhenTaskExists()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        var key = Guid.NewGuid();
        var title = key.ToString();
        Assert.Equal(HttpStatusCode.Accepted, await CreateAsync(key, title, token));
        var task = Assert.Single(await ListAsync("", token), item => item.Title == title);
        var path = $"/api/tasks/{task.Id}";
        var update = new { title, description = "Edited", status = "completed" };
        using var edited = await system.Gateway.PutAsJsonAsync(path, update, token);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        Assert.Contains(await ListAsync("?status=completed", token), item => item.Id == task.Id);

        // Act
        using var deleted = await system.Gateway.DeleteAsync(path, token);

        // Assert
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Empty(await deleted.Content.ReadAsByteArrayAsync(token));
        using var repeated = await system.Gateway.DeleteAsync(path, token);
        Assert.Equal(HttpStatusCode.NotFound, repeated.StatusCode);
        using var editAfterDelete = await system.Gateway.PutAsJsonAsync(path, update, token);
        Assert.Equal(HttpStatusCode.NotFound, editAfterDelete.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, await CreateAsync(key, title, token));
        Assert.Equal(HttpStatusCode.Conflict, await CreateAsync(key, "Different", token));
        Assert.DoesNotContain(await ListAsync("", token), item => item.Id == task.Id || item.Title == title);
        Assert.DoesNotContain(await ListAsync("?status=completed", token), item => item.Id == task.Id);
    }

    [Fact]
    public async Task DeleteTask_ShouldSucceedOnce_WhenRequestsAreConcurrent()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        var key = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Accepted, await CreateAsync(key, key.ToString(), token));
        var task = Assert.Single(await ListAsync("", token), item => item.Title == key.ToString());

        // Act
        var statuses = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            using var response = await system.Gateway.DeleteAsync($"/api/tasks/{task.Id}", token);
            return response.StatusCode;
        }));

        // Assert
        Assert.Single(statuses, status => status == HttpStatusCode.NoContent);
        Assert.Equal(3, statuses.Count(status => status == HttpStatusCode.NotFound));
        Assert.DoesNotContain(await ListAsync("?status=pending", token), item => item.Id == task.Id);
    }

    [Theory]
    [InlineData("invalid", HttpStatusCode.BadRequest)]
    [InlineData("00000000-0000-0000-0000-000000000000", HttpStatusCode.BadRequest)]
    [InlineData("a4f83722-65cd-4a4e-89a7-de831b913154", HttpStatusCode.NotFound)]
    public async Task DeleteTask_ShouldReturnExpectedError_WhenIdIsInvalidOrMissing(string id, HttpStatusCode expected)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;

        // Act
        using var response = await system.Gateway.DeleteAsync($"/api/tasks/{id}", token);

        // Assert
        Assert.Equal(expected, response.StatusCode);
    }

    private async Task<HttpStatusCode> CreateAsync(Guid key, string title, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/tasks")
        {
            Content = JsonContent.Create(new { title, description = "Original" })
        };
        request.Headers.Add("Idempotency-Key", key.ToString());
        using var response = await system.Gateway.SendAsync(request, token);
        return response.StatusCode;
    }

    private async Task<TaskSummary[]> ListAsync(string query, CancellationToken token)
    {
        var result = await system.Gateway.GetFromJsonAsync<TaskList>($"/api/tasks{query}", token);
        return result!.Items;
    }

    private sealed record TaskList(TaskSummary[] Items);
    private sealed record TaskSummary(Guid Id, string Title);
}
