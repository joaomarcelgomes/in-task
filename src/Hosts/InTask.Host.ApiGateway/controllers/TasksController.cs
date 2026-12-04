using Tasks;
using Microsoft.AspNetCore.Mvc;
using Grpc.Core;
using GrpcStatusCode = Grpc.Core.StatusCode;

namespace InTask.Host.ApiGateway.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TasksController : ControllerBase
{
    private readonly TasksService.TasksServiceClient _taskClient;

    public TasksController(TasksService.TasksServiceClient taskClient)
    {
        _taskClient = taskClient;
    }

    [HttpGet]
    public async Task<IActionResult> ListTasks([FromQuery] string? status)
    {
        try
        {
            var request = new ListTasksRequest
            {
                Status = status ?? string.Empty
            };

            var response = await _taskClient.ListTasksAsync(request);
            return Ok(response.Tasks);
        }
        catch (RpcException ex) when (ex.StatusCode == GrpcStatusCode.NotFound)
        {
            return NotFound();
        }
    }

    [HttpPost]
public async Task<IActionResult> CreateTask([FromBody] CreateTaskDto dto)
{
    try
    {
        var request = new CreateTaskRequest
        {
            Title = dto.Title ?? string.Empty,
            Description = dto.Description ?? string.Empty,
            Priority = string.IsNullOrWhiteSpace(dto.Priority) ? "MEDIUM" : dto.Priority
        };

        var response = await _taskClient.CreateTaskAsync(request);

        return CreatedAtAction(nameof(ListTasks), new { id = response.Id }, new
        {
            id = response.Id,
            title = response.Title,
            description = response.Description,
            status = response.Status,
            createdAt = response.CreatedAt,
            updatedAt = response.UpdatedAt
        });
    }
    catch (RpcException ex)
    {
        var httpStatusCode = ex.StatusCode switch
        {
            GrpcStatusCode.NotFound => StatusCodes.Status404NotFound,
            GrpcStatusCode.InvalidArgument => StatusCodes.Status400BadRequest,
            GrpcStatusCode.Unimplemented => StatusCodes.Status501NotImplemented,
            GrpcStatusCode.AlreadyExists => StatusCodes.Status409Conflict,
            GrpcStatusCode.PermissionDenied => StatusCodes.Status403Forbidden,
            GrpcStatusCode.Unauthenticated => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status500InternalServerError
        };

        return StatusCode(httpStatusCode, new { message = ex.Status.Detail });
    }
}

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateTask(string id, [FromBody] UpdateTaskDto dto)
    {
        try
        {
            var request = new UpdateTaskRequest
            {
                Id = id,
                Title = dto.Title ?? string.Empty,
                Description = dto.Description ?? string.Empty,
                Status = dto.Status ?? string.Empty
            };

            var response = await _taskClient.UpdateTaskAsync(request);
            return Ok(response);
        }
        catch (RpcException ex) when (ex.StatusCode == GrpcStatusCode.NotFound)
        {
            return NotFound();
        }
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteTask(string id)
    {
        try
        {
            var request = new DeleteTaskRequest { Id = id };
            var response = await _taskClient.DeleteTaskAsync(request);
            
            if (response.Success)
            {
                return NoContent();
            }

            return BadRequest("Não foi possível excluir a tarefa.");
        }
        catch (RpcException ex) when (ex.StatusCode == GrpcStatusCode.NotFound)
        {
            return NotFound();
        }
    }
}