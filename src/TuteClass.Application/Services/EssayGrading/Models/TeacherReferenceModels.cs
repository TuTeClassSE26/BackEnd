using System.Text.Json;

namespace TuteClass.Application.Services.EssayGrading.Models;

public sealed record ReferenceSource(string Key);
public sealed record TeacherReferencePreview(Guid AttachmentId, string FileName, string ContentType, string Url, DateTime ExpiresAt);
public sealed record ReferenceAttachment(Guid AttachmentId, int OrderIndex, string Kind, ReferenceSource Source, string FileName, string ContentType);
public sealed record TeacherReferenceContent(string Text, IReadOnlyList<ReferenceAttachment> Attachments);
public sealed record ExtractTeacherReferenceRequest(Guid JobId, Guid AssignmentId, Guid QuestionId, int ReferenceVersion, TeacherReferenceContent TeacherReference);
public sealed record ExtractTeacherReferenceResponse(int SchemaVersion, Guid JobId, Guid AssignmentId, Guid QuestionId, int ReferenceVersion,
    string Status, JsonElement TeacherReference, string? RawSolution, JsonElement Processed);
public sealed record TeacherReferenceState(int ReferenceVersion, Guid JobId, string Text, IReadOnlyList<ReferenceAttachment> Attachments,
    string Status, string? ApprovedSolution = null, ExtractTeacherReferenceResponse? Extraction = null, DateTime? ExtractionStartedAt = null);
public sealed record UpdateTeacherReferenceInput(int ExpectedVersion, string Text, IReadOnlyList<Guid> AttachmentIds);
public sealed record ApproveTeacherReferenceInput(int ExpectedVersion, Guid JobId, string RawSolution);
public sealed record ReferenceVersionInput(int ExpectedVersion);
