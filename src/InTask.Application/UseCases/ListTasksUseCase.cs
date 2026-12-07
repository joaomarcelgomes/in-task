using InTask.Domain.Entities;
using InTask.Domain.Exceptions;
using InTask.Domain.Repositories;

namespace InTask.Application.UseCases;

public sealed class ListTasksUseCase(ITaskItemRepository repository)
{
    public IAsyncEnumerable<TaskItem> ExecuteAsync(string? status, CancellationToken cancellationToken = default)
    {
        bool? isCompleted = status switch
        {
            null => null,
            "pending" => false,
            "completed" => true,
            _ => throw new TaskValidationException("Status must be pending or completed.", nameof(status))
        };
        return repository.ListAsync(isCompleted, cancellationToken);
    }
}
