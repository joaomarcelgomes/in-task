using InTask.Domain.Exceptions;
using InTask.Domain.Entities;

namespace InTask.Domain.Factories;

public static class TaskItemFactory
{
    public static TaskItem Create(string title, string description)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new TaskValidationException("A title is required.", nameof(title));
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            throw new TaskValidationException("A description is required.", nameof(description));
        }

        if (title.Contains('\0'))
        {
            throw new TaskValidationException("A title cannot contain a null character.", nameof(title));
        }

        if (description.Contains('\0'))
        {
            throw new TaskValidationException("A description cannot contain a null character.", nameof(description));
        }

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
