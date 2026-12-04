using Microsoft.AspNetCore.Mvc;
using Grpc.Core;
using History;

namespace InTask.Host.ApiGateway.Controllers;

[ApiController]
[Route("api/[controller]")]
public class HistoryController : ControllerBase
{
    private readonly HistoryService.HistoryServiceClient _historyClient;

    public HistoryController(HistoryService.HistoryServiceClient historyClient)
    {
        _historyClient = historyClient;
    }

    // GET /api/history
    [HttpGet]
    public async Task<IActionResult> GetHistory()
    {
        try
        {
            var response = await _historyClient.ListHistoryAsync(new ListHistoryRequest());
            
            var activities = response.Activities.Select(a => new
            {
                id = a.Id,
                taskId = a.TaskId,
                action = a.Action,
                timestamp = a.Timestamp,
                details = a.Details
            });

            return Ok(new { items = activities });
        }
        catch (RpcException ex)
        {
            return StatusCode(500, new { message = "Erro ao consultar o histórico.", details = ex.Status.Detail });
        }
    }
}