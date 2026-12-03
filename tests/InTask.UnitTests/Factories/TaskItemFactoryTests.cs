using InTask.Domain.Exceptions;
using InTask.Domain.Factories;
using Xunit;

namespace InTask.UnitTests.Factories;

public class TaskItemFactoryTests
{
    [Fact]
    public void Create_ShouldInitializeNewTask_WhenInputIsValid()
    {
        // Arrange
        const string title = "Review";
        const string description = "Review the changes";

        // Act
        var task = TaskItemFactory.Create(title, description);

        // Assert
        Assert.Equal(title, task.Title);
        Assert.Equal(description, task.Description);
        Assert.Equal(7, task.Id.Version);
        Assert.NotEqual(default, task.UpdatedAt);
        Assert.False(task.IsCompleted);
        Assert.Null(task.CompletedAt);
    }

    [Theory]
    [InlineData(null, "Description", "title")]
    [InlineData("", "Description", "title")]
    [InlineData("  ", "Description", "title")]
    [InlineData("Title", null, "description")]
    [InlineData("Title", "", "description")]
    [InlineData("Title", "  ", "description")]
    public void Create_ShouldRejectBlankField_WhenTitleOrDescriptionIsBlank(string? title, string? description, string parameter)
    {
        // Arrange
        Action create = () => TaskItemFactory.Create(title!, description!);

        // Act
        var exception = Assert.Throws<TaskValidationException>(create);

        // Assert
        Assert.Equal(parameter, exception.ParamName);
    }
}
