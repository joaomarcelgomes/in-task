namespace InTask.Host.ApiGateway.Dtos;

public sealed record TaskSummaryDto(string Id, string Title, string Description, string Status,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
