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
    public IActionResult ListTasks([FromQuery] string? status) => NotImplementedByTaskService("ListTasks");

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
    public IActionResult UpdateTask(string id, [FromBody] UpdateTaskDto dto) => NotImplementedByTaskService("UpdateTask");

    [HttpDelete("{id}")]
    public IActionResult DeleteTask(string id) => NotImplementedByTaskService("DeleteTask");

    private ObjectResult NotImplementedByTaskService(string rpc) =>
        StatusCode(StatusCodes.Status501NotImplemented, new { message = $"Task Service does not expose {rpc} yet." });
}
