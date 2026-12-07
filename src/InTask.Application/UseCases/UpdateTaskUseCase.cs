using InTask.Domain.Entities;
using InTask.Domain.Repositories;
using InTask.Domain.Validation;

namespace InTask.Application.UseCases;

public sealed class UpdateTaskUseCase(ITaskItemRepository repository)
{
    public Task<TaskItem?> ExecuteAsync(string id, string title, string description, string status,
        CancellationToken cancellationToken = default)
    {
        var taskId = TaskId.Parse(id);
        TaskFields.Validate(title, description);
        var isCompleted = TaskCompletionStatus.Parse(status);
        return repository.UpdateAsync(taskId, title, description, isCompleted, cancellationToken);
    }
}
