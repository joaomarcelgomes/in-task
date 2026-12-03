using InTask.Domain.Factories;
using InTask.Domain.Repositories;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace InTask.Application.UseCases;

public sealed class CreateTaskUseCase(ITaskItemRepository repository, ILogger<CreateTaskUseCase>? logger = null)
{
    private readonly ILogger<CreateTaskUseCase> _logger = logger ?? NullLogger<CreateTaskUseCase>.Instance;

    public async Task ExecuteAsync(string title, string description, CancellationToken cancellationToken = default, Guid? requestId = null)
    {
        var taskItem = TaskItemFactory.Create(title, description);
        var taskId = await repository.AddAsync(taskItem, cancellationToken, requestId);

        _logger.LogInformation("Completed task creation request for {TaskId}.", taskId);
    }
}
