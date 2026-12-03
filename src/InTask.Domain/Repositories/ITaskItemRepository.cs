using InTask.Domain.Entities;

namespace InTask.Domain.Repositories;

public interface ITaskItemRepository
{
    Task<Guid> AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default, Guid? requestId = null);
}
