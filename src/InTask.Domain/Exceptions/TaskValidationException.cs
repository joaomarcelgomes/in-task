namespace InTask.Domain.Exceptions;

public sealed class TaskValidationException(string message, string parameterName) : ArgumentException(message, parameterName);
