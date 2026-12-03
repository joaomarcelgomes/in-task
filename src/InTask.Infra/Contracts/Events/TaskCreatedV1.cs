namespace InTask.Infra.Contracts.Events;

internal sealed record TaskCreatedV1(Guid TaskId, string Title, string? Description, DateTimeOffset CreatedAt)
{
    public const string EventType = "TaskCreated.v1";
}
