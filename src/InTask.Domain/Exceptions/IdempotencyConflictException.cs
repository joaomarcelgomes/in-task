namespace InTask.Domain.Exceptions;

public sealed class IdempotencyConflictException() : Exception("The request ID was already used with different task data.");
