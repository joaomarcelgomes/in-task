namespace InTask.Domain.Entities;

public sealed class TaskItem
{
    public required Guid Id { get; init; }
    public required string Title { get; set; }
    public string? Description { get; set; }
    public bool IsCompleted { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public required DateTimeOffset UpdatedAt { get; set; }
}
