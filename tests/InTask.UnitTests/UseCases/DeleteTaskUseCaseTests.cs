using InTask.Application.UseCases;
using InTask.Domain.Exceptions;
using InTask.Domain.Repositories;
using Moq;
using Xunit;

namespace InTask.UnitTests.UseCases;

public class DeleteTaskUseCaseTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExecuteAsync_ShouldReturnRepositoryResult_WhenIdIsValid(bool exists)
    {
        // Arrange
        var id = Guid.NewGuid();
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<ITaskItemRepository>(MockBehavior.Strict);
        repository.Setup(repo => repo.DeleteAsync(id, token)).ReturnsAsync(exists);

        // Act
        var deleted = await new DeleteTaskUseCase(repository.Object).ExecuteAsync(id.ToString(), token);

        // Assert
        Assert.Equal(exists, deleted);
        repository.Verify(repo => repo.DeleteAsync(id, token), Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task ExecuteAsync_ShouldRejectWithoutWriting_WhenIdIsInvalid(string id)
    {
        // Arrange
        var repository = new Mock<ITaskItemRepository>();
        var delete = new DeleteTaskUseCase(repository.Object);

        // Act
        var failure = await Assert.ThrowsAsync<TaskValidationException>(() => delete.ExecuteAsync(id, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal("id", failure.ParamName);
        repository.VerifyNoOtherCalls();
    }
}
