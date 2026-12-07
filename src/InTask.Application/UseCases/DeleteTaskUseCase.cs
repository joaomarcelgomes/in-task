using InTask.Domain.Repositories;
using InTask.Domain.Validation;

namespace InTask.Application.UseCases;

public sealed class DeleteTaskUseCase(ITaskItemRepository repository)
{
    public Task<bool> ExecuteAsync(string id, CancellationToken cancellationToken = default)
    {
        return repository.DeleteAsync(TaskId.Parse(id), cancellationToken);
    }
}
