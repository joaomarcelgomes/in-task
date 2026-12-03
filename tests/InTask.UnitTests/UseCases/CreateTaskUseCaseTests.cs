using InTask.Domain.Exceptions;
using InTask.Application.UseCases;
using InTask.Domain.Entities;
using InTask.Domain.Repositories;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace InTask.UnitTests.UseCases;

public class CreateTaskUseCaseTests
{
    [Fact]
    public async Task ExecuteAsync_ShouldPropagateExceptionWithoutLoggingSuccess_WhenSavingFails()
    {
        // Arrange
        var repository = new Mock<ITaskItemRepository>();
        var failure = new InvalidOperationException("Storage unavailable.");
        repository.Setup(repo => repo.AddAsync(It.IsAny<TaskItem>(), TestContext.Current.CancellationToken, null))
            .ThrowsAsync(failure);
        var logger = new Mock<ILogger<CreateTaskUseCase>>();
        var createTask = new CreateTaskUseCase(repository.Object, logger.Object);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            createTask.ExecuteAsync("Review", "Review the changes", TestContext.Current.CancellationToken));

        // Assert
        Assert.Same(failure, exception);
        logger.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExecuteAsync_ShouldSaveTask_WhenInputIsValid()
    {
        // Arrange
        var repository = new Mock<ITaskItemRepository>();
        var createTask = new CreateTaskUseCase(repository.Object);

        // Act
        await createTask.ExecuteAsync("Review", "Review the changes", TestContext.Current.CancellationToken);

        // Assert
        repository.Verify(repo => repo.AddAsync(
            It.Is<TaskItem>(task =>
                task.Title == "Review" &&
                task.Description == "Review the changes"),
            TestContext.Current.CancellationToken, null), Times.Once);
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("", "Description", "title")]
    [InlineData("A\0B", "Description", "title")]
    [InlineData("Title", "", "description")]
    [InlineData("Title", "A\0B", "description")]
    public async Task ExecuteAsync_ShouldThrowArgumentException_WhenTitleOrDescriptionIsInvalid(string? title, string? description, string parameter)
    {
        // Arrange
        var repository = new Mock<ITaskItemRepository>();
        var createTask = new CreateTaskUseCase(repository.Object);

        // Act
        var exception = await Assert.ThrowsAsync<TaskValidationException>(() =>
            createTask.ExecuteAsync(title!, description!, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(parameter, exception.ParamName);
        repository.Verify(repo => repo.AddAsync(It.IsAny<TaskItem>(), It.IsAny<CancellationToken>(), null), Times.Never);
    }
}
