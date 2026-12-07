using InTask.Application.UseCases;
using InTask.Domain.Entities;
using InTask.Domain.Exceptions;
using InTask.Domain.Repositories;
using Moq;
using Xunit;

namespace InTask.UnitTests.UseCases;

public class ListTasksUseCaseTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("pending", false)]
    [InlineData("completed", true)]
    public void ExecuteAsync_ShouldReturnMatchingTasks_WhenStatusIsSupported(string? status, bool? isCompleted)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<ITaskItemRepository>();
        var items = AsyncEnumerable.Empty<TaskItem>();
        repository.Setup(repo => repo.ListAsync(isCompleted, token)).Returns(items);
        var useCase = new ListTasksUseCase(repository.Object);

        // Act
        var result = useCase.ExecuteAsync(status, token);

        // Assert
        Assert.Same(items, result);
        repository.Verify(repo => repo.ListAsync(isCompleted, token), Times.Once);
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    public void ExecuteAsync_ShouldRejectFilter_WhenStatusIsInvalid(string status)
    {
        // Arrange
        var repository = new Mock<ITaskItemRepository>();
        var useCase = new ListTasksUseCase(repository.Object);

        // Act
        var exception = Assert.Throws<TaskValidationException>(() =>
            useCase.ExecuteAsync(status, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal("status", exception.ParamName);
        repository.VerifyNoOtherCalls();
    }
}
