using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using InTask.Application.UseCases;
using InTask.Domain.Entities;
using InTask.Host.Grpc.Tasks.Contracts;

namespace InTask.Host.Grpc.Tasks.Services;

public sealed class TaskService(CreateTaskUseCase createTask, ListTasksUseCase listTasks, UpdateTaskUseCase updateTask) : Contracts.TaskService.TaskServiceBase
{
    public override async Task ListTasks(ListTasksRequest request, IServerStreamWriter<TaskSummary> stream, ServerCallContext context)
    {
        var tasks = listTasks.ExecuteAsync(request.HasStatus ? request.Status : null, context.CancellationToken);
        await foreach (var task in tasks)
        {
            await stream.WriteAsync(ToSummary(task), context.CancellationToken);
        }
    }

    public override async Task<TaskSummary> UpdateTask(UpdateTaskRequest request, ServerCallContext context)
    {
        var task = await updateTask.ExecuteAsync(request.Id, request.Title, request.Description, request.Status, context.CancellationToken);
        return task is null
            ? throw new RpcException(new Status(StatusCode.NotFound, "Task not found."))
            : ToSummary(task);
    }

    private static TaskSummary ToSummary(TaskItem task) => new()
    {
        Id = task.Id.ToString(),
        Title = task.Title,
        Description = task.Description ?? string.Empty,
        Status = task.IsCompleted ? "completed" : "pending",
        CreatedAt = Timestamp.FromDateTimeOffset(task.CreatedAt),
        UpdatedAt = Timestamp.FromDateTimeOffset(task.UpdatedAt)
    };

    public override async Task<Empty> CreateTask(CreateTaskRequest request, ServerCallContext context)
    {
        Guid? requestId = null;
        if (request.HasRequestId)
        {
            if (!Guid.TryParseExact(request.RequestId, "D", out var parsed) || parsed == Guid.Empty)
            {
                throw new RpcException(new Status(StatusCode.InvalidArgument, "request_id must be a non-empty UUID."));
            }
            requestId = parsed;
        }

        await createTask.ExecuteAsync(request.Title, request.Description, context.CancellationToken, requestId);
        return new Empty();
    }
}
