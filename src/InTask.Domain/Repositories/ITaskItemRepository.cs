using InTask.Domain.Entities;

namespace InTask.Domain.Repositories;

public interface ITaskItemRepository
{
    IAsyncEnumerable<TaskItem> ListAsync(bool? isCompleted, CancellationToken cancellationToken = default);
    Task<TaskItem?> UpdateAsync(Guid id, string title, string description, bool isCompleted, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Guid> AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default, Guid? requestId = null);
}
