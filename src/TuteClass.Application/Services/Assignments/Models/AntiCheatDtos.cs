namespace TuteClass.Application.Services.Assignments.Models;

public sealed record ReportViolationInput(string Type, Guid IncidentId, Guid IdempotencyKey,
    DateTimeOffset? ClientOccurredAt = null);

public sealed record ViolationResultDto(int ViolationCount, int? Limit, string Action,
    string SessionStatus, string? SubmitReason, bool Counted = false, Guid? CountedViolationId = null);
