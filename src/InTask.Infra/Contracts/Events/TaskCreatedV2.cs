namespace InTask.Infra.Contracts.Events;

internal sealed record TaskCreatedV2(
    Guid Id,
    string Title,
    string Description,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public const string EventType = "TaskCreated.v2";
    public const string Pending = "pending";
    public const string Completed = "completed";
}
