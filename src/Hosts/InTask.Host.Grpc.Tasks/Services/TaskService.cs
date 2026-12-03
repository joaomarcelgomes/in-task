using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using InTask.Application.UseCases;
using InTask.Host.Grpc.Tasks.Contracts;

namespace InTask.Host.Grpc.Tasks.Services;

public sealed class TaskService(CreateTaskUseCase createTask) : Contracts.TaskService.TaskServiceBase
{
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
