using Grpc.Core;
using InTask.Host.ApiGateway.Dtos;
using InTask.Host.ApiGateway.Errors;
using InTask.Host.Grpc.Tasks.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace InTask.Host.ApiGateway.Controllers;

[ApiController]
[Route("api/tasks")]
public sealed class TasksController(TaskService.TaskServiceClient tasks) : ControllerBase
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);

    [HttpGet]
    public async Task<IActionResult> ListTasks([FromQuery] string? status, CancellationToken cancellationToken)
    {
        var request = new ListTasksRequest();
        if (Request.Query.ContainsKey("status"))
        {
            request.Status = status ?? string.Empty;
        }
        try
        {
            using var call = tasks.ListTasks(request, cancellationToken: cancellationToken);
            var items = new List<TaskSummaryDto>();
            await foreach (var task in call.ResponseStream.ReadAllAsync(cancellationToken))
            {
                items.Add(ToDto(task));
            }
            return Ok(new { Items = items });
        }
        catch (RpcException exception)
        {
            return RpcErrorMapper.ToActionResult(exception);
        }
    }

    [HttpPost]
    public async Task<IActionResult> CreateTask(
        [FromBody] CreateTaskDto dto,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        var request = new CreateTaskRequest
        {
            Title = dto.Title ?? string.Empty,
            Description = dto.Description ?? string.Empty
        };
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            request.RequestId = idempotencyKey;
        }

        try
        {
            await tasks.CreateTaskAsync(request, deadline: DateTime.UtcNow.Add(CallTimeout), cancellationToken: cancellationToken);
            return Accepted();
        }
        catch (RpcException exception)
        {
            return RpcErrorMapper.ToActionResult(exception);
        }
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateTask(string id, [FromBody] UpdateTaskDto dto, CancellationToken cancellationToken)
    {
        var request = new UpdateTaskRequest
        {
            Id = id,
            Title = dto.Title ?? string.Empty,
            Description = dto.Description ?? string.Empty,
            Status = dto.Status ?? string.Empty
        };
        try
        {
            var task = await tasks.UpdateTaskAsync(request, deadline: DateTime.UtcNow.Add(CallTimeout), cancellationToken: cancellationToken);
            return Ok(ToDto(task));
        }
        catch (RpcException exception)
        {
            return RpcErrorMapper.ToActionResult(exception);
        }
    }

    private static TaskSummaryDto ToDto(TaskSummary task) => new(task.Id, task.Title, task.Description,
        task.Status, task.CreatedAt.ToDateTimeOffset(), task.UpdatedAt.ToDateTimeOffset());

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteTask(string id, CancellationToken cancellationToken)
    {
        try
        {
            await tasks.DeleteTaskAsync(new DeleteTaskRequest { Id = id }, deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);
            return NoContent();
        }
        catch (RpcException exception)
        {
            return RpcErrorMapper.ToActionResult(exception);
        }
    }
}
