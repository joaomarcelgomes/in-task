using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using InTask.Application.UseCases;
using InTask.Host.Grpc.Tasks.Contracts;

namespace InTask.Host.Grpc.Tasks.Services;

public sealed class TaskService(CreateTaskUseCase createTask, ListTasksUseCase listTasks) : Contracts.TaskService.TaskServiceBase
{
    public override async Task ListTasks(ListTasksRequest request, IServerStreamWriter<TaskSummary> stream, ServerCallContext context)
    {
        var tasks = listTasks.ExecuteAsync(request.HasStatus ? request.Status : null, context.CancellationToken);
        await foreach (var task in tasks)
        {
            await stream.WriteAsync(new TaskSummary
            {
                Id = task.Id.ToString(),
                Title = task.Title,
                Description = task.Description ?? string.Empty,
                Status = task.IsCompleted ? "completed" : "pending",
                CreatedAt = Timestamp.FromDateTimeOffset(task.CreatedAt),
                UpdatedAt = Timestamp.FromDateTimeOffset(task.UpdatedAt)
            }, context.CancellationToken);
        }
    }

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
