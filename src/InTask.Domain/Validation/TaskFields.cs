using InTask.Domain.Exceptions;

namespace InTask.Domain.Validation;

public static class TaskFields
{
    public static void Validate(string title, string description)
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
    }
}
