using InTask.Domain.Validation;
using InTask.Domain.Entities;

namespace InTask.Domain.Factories;

public static class TaskItemFactory
{
    public static TaskItem Create(string title, string description)
    {
        TaskFields.Validate(title, description);

        var now = DateTimeOffset.UtcNow;
        return new TaskItem
        {
            Id = Guid.CreateVersion7(now),
            Title = title,
            Description = description,
            IsCompleted = false,
            CreatedAt = now,
            UpdatedAt = now
        };
    }
}
