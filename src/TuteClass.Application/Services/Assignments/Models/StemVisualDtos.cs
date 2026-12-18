using System.Text.Json;

namespace TuteClass.Application.Services.Assignments.Models;

public sealed record VisualSelectionInput(int QuestionVersion, string SnapshotHash, Guid VisualId, int VisualVersion,
    string? ExpectedOutputHash = null);
public sealed record VisualRegenerateInput(int QuestionVersion, string SnapshotHash, string IdempotencyKey,
    Guid? SourceVisualId = null, int? SourceVisualVersion = null);
public sealed record VisualConfirmQuestionInput(int QuestionVersion, string SnapshotHash);
public sealed record VisualReviewDto(Guid QuestionId, int QuestionVersion, string SnapshotHash,
    string VerificationStatus, IReadOnlyList<VisualCandidateDto> Candidates,
    JsonElement? Snapshot = null, JsonElement? RawQuestion = null, QuestionVisualDto? Visual = null,
    FigureEditDto? FigureEdit = null)
{
    public string QuestionSnapshotHash => SnapshotHash;
}
public sealed record VisualCandidateDto(Guid OperationId, Guid VisualId, int VisualVersion,
    int QuestionVersion, string SnapshotHash, string Status, string? Necessity, string? OutputUrl,
    Guid? ApprovedByUserId, DateTime? ApprovedAt,
    Guid? RemovedByUserId = null, DateTime? RemovedAt = null, JsonElement? TerminalOutcome = null,
    Guid QuestionId = default, string? OutputHash = null, string? MimeType = null, DateTime? UrlExpiresAt = null,
    string ApprovalStatus = "pending", IReadOnlyList<VisualIssueDto>? VerificationSummary = null)
{
    public string QuestionSnapshotHash => SnapshotHash;
    public string? ArtifactUrl => OutputUrl;
}
public sealed record VisualIssueDto(string Code, string Message);
/// <summary>
/// The figure shown was drawn for an earlier version of the question (the teacher edited it since):
/// "wording" = the edit does not touch the figure, "figure" = the figure no longer matches (see Reasons).
/// </summary>
public sealed record FigureEditDto(string Level, IReadOnlyList<string> Reasons, int DrawnForQuestionVersion);
public sealed record QuestionVisualDto(string? Necessity, string GenerationStatus, Guid? ActiveOperationId,
    VisualCandidateDto? SelectedCandidate, VisualCandidateDto? ApprovedCandidate,
    bool CanApprove, bool CanRegenerate, bool CanRemove, IReadOnlyList<VisualIssueDto> Issues,
    bool CanConfirmQuestion = false, string? CannotRegenerateReason = null);
public sealed record VisualReservationDto(Guid OperationId, Guid VisualId, int VisualVersion);
public sealed record VisualPublishBinding(Guid QuestionId, int QuestionVersion, string QuestionSnapshotHash,
    Guid? VisualId = null, int? VisualVersion = null, string? OutputHash = null);
public sealed record PublishedVisualDto(Guid VisualId, int VisualVersion, string Url, string MimeType,
    string Placement = "afterStemBeforeChoices", Guid QuestionId = default, int? QuestionVersion = null,
    string? QuestionSnapshotHash = null, string? OutputHash = null, DateTime? UrlExpiresAt = null);

