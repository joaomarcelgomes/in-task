namespace InTask.Host.ApiGateway.Controllers;

public record CreateTaskDto(
    string Title,
    string Description,
    string? Priority = "MEDIUM"
);

public record UpdateTaskDto(
    string Title,
    string Description,
    string Status
);

public record TaskResponseDto(
    string Id,
    string Title,
    string Description,
    string Status,
    string CreatedAt,
    string UpdatedAt
);