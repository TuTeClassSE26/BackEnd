namespace TuteClass.Application.Services.Assignments;

// Backend-only guard, retained in a published outbox audit record. Never sent to the worker.
public sealed record RubricGenerationSnapshot(Guid QuestionId, string Content, decimal Score, string? Rubric);

public sealed record ScopedRubricGenerationSnapshot(Guid? JobId, Guid? AssignmentId, IReadOnlyList<RubricGenerationSnapshot> Questions);
