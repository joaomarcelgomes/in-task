using InTask.Domain.Exceptions;

namespace InTask.Domain.Validation;

public static class TaskId
{
    public static Guid Parse(string id)
    {
        if (!Guid.TryParseExact(id, "D", out var taskId) || taskId == Guid.Empty)
        {
            throw new TaskValidationException("Task ID must be a non-empty UUID.", nameof(id));
        }

        return taskId;
    }
}
