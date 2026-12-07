using System.Text.Json;
using Grpc.Core;
using InTask.Host.Grpc.Tasks.Contracts;
using Xunit;

namespace InTask.IntegrationTests.EndToEnd;

public class CreateTaskTests(TaskSystemFixture system) : IClassFixture<TaskSystemFixture>
{
    [Fact]
    public async Task CreateTask_ShouldPersistTaskAndDeliverEvent_WhenRequestIsValid()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        var requestId = Guid.NewGuid();
        var request = new CreateTaskRequest
        {
            RequestId = requestId.ToString(),
            Title = "Review",
            Description = "Review the changes"
        };

        // Act
        using var call = system.Client.CreateTaskAsync(request, deadline: DateTime.UtcNow.AddSeconds(15), cancellationToken: token);
        await call.ResponseAsync;

        // Assert
        Assert.Equal(StatusCode.OK, call.GetStatus().StatusCode);
        var saved = await system.WaitForPublishedTaskAsync(requestId, token);
        Assert.Equal(request.Title, saved.Title);
        Assert.Equal(request.Description, saved.Description);

        var message = await system.ReadTaskCreatedMessageAsync(token);
        Assert.NotNull(message);
        Assert.Equal(saved.EventId.ToString(), message.BasicProperties.MessageId);
        Assert.Equal("TaskCreated.v2", message.BasicProperties.Type);
        using var payload = JsonDocument.Parse(message.Body);
        Assert.Equal(saved.TaskId, payload.RootElement.GetProperty("id").GetGuid());
        Assert.Equal(request.Title, payload.RootElement.GetProperty("title").GetString());
        Assert.Equal(request.Description, payload.RootElement.GetProperty("description").GetString());
        Assert.Equal("pending", payload.RootElement.GetProperty("status").GetString());
        Assert.Equal(payload.RootElement.GetProperty("createdAt").GetDateTimeOffset(),
            payload.RootElement.GetProperty("updatedAt").GetDateTimeOffset());
    }
}
