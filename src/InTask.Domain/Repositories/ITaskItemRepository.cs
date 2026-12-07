using InTask.Domain.Entities;

namespace InTask.Domain.Repositories;

public interface ITaskItemRepository
{
    IAsyncEnumerable<TaskItem> ListAsync(bool? isCompleted, CancellationToken cancellationToken = default);
    Task<Guid> AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default, Guid? requestId = null);
}
