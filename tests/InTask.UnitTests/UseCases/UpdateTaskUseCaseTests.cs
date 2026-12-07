using InTask.Application.UseCases;
using InTask.Domain.Exceptions;
using InTask.Domain.Factories;
using InTask.Domain.Repositories;
using Moq;
using Xunit;

namespace InTask.UnitTests.UseCases;

public class UpdateTaskUseCaseTests
{
    private const string ValidId = "de049474-8700-469e-a232-666d451ddb0e";

    [Theory]
    [InlineData("pending", false)]
    [InlineData("completed", true)]
    public async Task ExecuteAsync_ShouldReturnSavedTask_WhenInputIsValid(string status, bool isCompleted)
    {
        // Arrange
        var repository = new Mock<ITaskItemRepository>(MockBehavior.Strict);
        var task = TaskItemFactory.Create("Review", "Review changes");
        var token = TestContext.Current.CancellationToken;
        repository.Setup(repo => repo.UpdateAsync(task.Id, task.Title, task.Description!, isCompleted, token)).ReturnsAsync(task);

        // Act
        var saved = await new UpdateTaskUseCase(repository.Object).ExecuteAsync(
            task.Id.ToString(), task.Title, task.Description!, status, token);

        // Assert
        Assert.Same(task, saved);
        repository.VerifyAll();
    }

    [Theory]
    [InlineData("invalid", "Task", "Text", "pending", "id")]
    [InlineData("00000000-0000-0000-0000-000000000000", "Task", "Text", "pending", "id")]
    [InlineData(ValidId, " ", "Text", "pending", "title")]
    [InlineData(ValidId, "A\0B", "Text", "pending", "title")]
    [InlineData(ValidId, "Task", "", "pending", "description")]
    [InlineData(ValidId, "Task", "A\0B", "pending", "description")]
    [InlineData(ValidId, "Task", "Text", "", "status")]
    [InlineData(ValidId, "Task", "Text", "unknown", "status")]
    public async Task ExecuteAsync_ShouldRejectWithoutWriting_WhenInputIsInvalid(
        string id, string title, string description, string status, string parameter)
    {
        // Arrange
        var repository = new Mock<ITaskItemRepository>();
        var update = new UpdateTaskUseCase(repository.Object);

        // Act
        var exception = await Assert.ThrowsAsync<TaskValidationException>(() =>
            update.ExecuteAsync(id, title, description, status, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(parameter, exception.ParamName);
        repository.VerifyNoOtherCalls();
    }
}
