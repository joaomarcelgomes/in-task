using InTask.Domain.Exceptions;

namespace InTask.Domain.Validation;

public static class TaskCompletionStatus
{
    public static bool Parse(string status) => status switch
    {
        "pending" => false,
        "completed" => true,
        _ => throw new TaskValidationException("Status must be pending or completed.", nameof(status))
    };
}
