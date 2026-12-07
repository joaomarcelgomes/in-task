using InTask.Domain.Entities;
using InTask.Domain.Validation;
using InTask.Domain.Repositories;

namespace InTask.Application.UseCases;

public sealed class ListTasksUseCase(ITaskItemRepository repository)
{
    public IAsyncEnumerable<TaskItem> ExecuteAsync(string? status, CancellationToken cancellationToken = default)
    {
        bool? isCompleted = status is null ? null : TaskCompletionStatus.Parse(status);
        return repository.ListAsync(isCompleted, cancellationToken);
    }
}
