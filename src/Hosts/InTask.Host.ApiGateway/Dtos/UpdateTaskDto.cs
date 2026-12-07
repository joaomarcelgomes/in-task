namespace InTask.Host.ApiGateway.Dtos;

public sealed record UpdateTaskDto(string? Title, string? Description, string? Status);
