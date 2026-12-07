using InTask.Domain.Entities;
using InTask.Domain.Exceptions;
using InTask.Domain.Repositories;
using InTask.Domain.Validation;

namespace InTask.Application.UseCases;

public sealed class UpdateTaskUseCase(ITaskItemRepository repository)
{
    public Task<TaskItem?> ExecuteAsync(string id, string title, string description, string status,
        CancellationToken cancellationToken = default)
    {
        if (!Guid.TryParseExact(id, "D", out var taskId) || taskId == Guid.Empty)
        {
            throw new TaskValidationException("Task ID must be a non-empty UUID.", nameof(id));
        }

        TaskFields.Validate(title, description);
        var isCompleted = TaskCompletionStatus.Parse(status);
        return repository.UpdateAsync(taskId, title, description, isCompleted, cancellationToken);
    }
}
