using Grpc.Core;
using Microsoft.AspNetCore.Mvc;

namespace InTask.Host.ApiGateway.Errors;

public static class RpcErrorMapper
{
    public static IActionResult ToActionResult(RpcException exception)
    {
        var status = exception.StatusCode switch
        {
            StatusCode.InvalidArgument => StatusCodes.Status400BadRequest,
            StatusCode.NotFound => StatusCodes.Status404NotFound,
            StatusCode.AlreadyExists => StatusCodes.Status409Conflict,
            StatusCode.Unimplemented => StatusCodes.Status501NotImplemented,
            StatusCode.Unavailable => StatusCodes.Status503ServiceUnavailable,
            StatusCode.DeadlineExceeded => StatusCodes.Status504GatewayTimeout,
            _ => StatusCodes.Status502BadGateway
        };

        return new ObjectResult(new { message = exception.Status.Detail }) { StatusCode = status };
    }
}
