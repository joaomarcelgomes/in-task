namespace InTask.Infra.Contracts.Outbox;

internal sealed record ClaimedOutboxMessage(Guid Id, string EventType, string Payload, int Attempts, int NackCount, DateTime OccurredAt, string? TraceParent, string? TraceState);
