using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.API.Contracts.Assignments;

public sealed record VisualConfirmQuestionRequest(int QuestionVersion, string SnapshotHash)
{
    public VisualConfirmQuestionInput ToInput() => new(QuestionVersion, SnapshotHash);
}

public sealed record VisualConfirmAndRegenerateRequest(int QuestionVersion, string SnapshotHash, string IdempotencyKey)
{
    public VisualConfirmQuestionInput ToInput() => new(QuestionVersion, SnapshotHash);
}

public sealed record VisualRegenerateRequest(int QuestionVersion, string SnapshotHash, string IdempotencyKey,
    Guid? SourceVisualId = null, int? SourceVisualVersion = null)
{
    public VisualRegenerateInput ToInput() => new(QuestionVersion, SnapshotHash, IdempotencyKey, SourceVisualId, SourceVisualVersion);
}

public sealed record VisualSelectionRequest(int QuestionVersion, string SnapshotHash, Guid VisualId, int VisualVersion,
    string? ExpectedOutputHash = null)
{
    public VisualSelectionInput ToInput() => new(QuestionVersion, SnapshotHash, VisualId, VisualVersion, ExpectedOutputHash);
}

public sealed record VisualPublishBindingRequest(Guid QuestionId, int QuestionVersion, string QuestionSnapshotHash,
    Guid? VisualId = null, int? VisualVersion = null, string? OutputHash = null)
{
    public VisualPublishBinding ToInput() => new(QuestionId, QuestionVersion, QuestionSnapshotHash, VisualId, VisualVersion, OutputHash);
}
