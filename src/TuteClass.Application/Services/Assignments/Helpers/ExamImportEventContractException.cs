namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Signals a permanent, non-retryable AI event contract violation.
/// The RabbitMQ adapter dead-letters these messages instead of requeueing forever.
/// </summary>
public sealed class ExamImportEventContractException(string message) : Exception(message);
