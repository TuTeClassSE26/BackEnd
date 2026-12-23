using FluentValidation;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.EssayGrading.Validators;
using System.IO.Compression;
using System.Text.Json;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.EssayGrading.Models;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.EssayGrading;

public sealed partial class EssayGradingService
{
    public async Task<TeacherReferencePreview> GetTeacherReferencePreviewAsync(Guid attachmentId, CancellationToken ct = default)
    {
        if (attachmentId == Guid.Empty) throw new BadRequestException("AttachmentId is required.");
        var candidate = await assignmentRepository.FindTeacherReferenceQuestionAsync(attachmentId, ct)
            ?? throw new NotFoundException("Teacher reference attachment not found.");
        var question = await RequireReferenceQuestionAsync(candidate.AssignmentId, candidate.QuestionId, ct);
        var attachment = ReadReference(question.TeacherReferenceJson).Attachments.FirstOrDefault(a => a.AttachmentId == attachmentId)
            ?? throw new NotFoundException("Attachment is no longer part of the active reference.");
        var bucket = referenceStorageOptions?.Value.BucketName;
        if (string.IsNullOrWhiteSpace(bucket)) throw new ServiceUnavailableException("Reference storage bucket is not configured.");
        if (!await objectStorageService.ExistsAsync(bucket, attachment.Source.Key, ct))
            throw new NotFoundException("Reference file is missing from storage.");
        var expiry = TimeSpan.FromMinutes(15);
        var url = await objectStorageService.GetPresignedUrlAsync(bucket, attachment.Source.Key, expiry, ct);
        return new(attachment.AttachmentId, attachment.FileName, attachment.ContentType, url, DateTime.UtcNow.Add(expiry));
    }
    private static TeacherReferenceState EmptyReference => new(0, Guid.Empty, "", [], "empty");

    private static TeacherReferenceState ReadReference(string? json) => json is null ? EmptyReference
        : JsonSerializer.Deserialize<TeacherReferenceState>(json, JsonOptions)
          ?? throw new ServiceUnavailableException("Invalid stored teacher reference.");

    private async Task<AssignmentQuestion> RequireReferenceQuestionAsync(Guid assignmentId, Guid questionId, CancellationToken ct)
    {
        if (assignmentId == Guid.Empty || questionId == Guid.Empty) throw new BadRequestException("AssignmentId and QuestionId are required.");
        var assignment = await assignmentRepository.GetAssignmentByIdAsync(assignmentId, true, true, ct);
        if (assignment is null || assignment.IsDeleted) throw new NotFoundException("Assignment not found.");
        await RequireOwnedAssignmentAsync(assignment, ct);
        var question = assignment.Questions.FirstOrDefault(q => q.QuestionId == questionId && !q.IsDeleted)
            ?? throw new NotFoundException("Question not found in assignment.");
        if (!question.QuestionType.Equals("ESSAY", StringComparison.OrdinalIgnoreCase)) throw new BadRequestException("Teacher reference requires an essay question.");
        return question;
    }

    private async Task WriteReferenceAsync(AssignmentQuestion question, string? expected, TeacherReferenceState state, CancellationToken ct)
    {
        if (!await assignmentRepository.CompareExchangeTeacherReferenceAsync(question.QuestionId, expected, JsonSerializer.Serialize(state, JsonOptions), ct))
            throw new ConflictException("Teacher reference changed. Reload the current version.");
    }

    private static void RequireVersion(TeacherReferenceState state, int expected)
    {
        if (expected != state.ReferenceVersion) throw new ConflictException("Teacher reference changed. Reload the current version.");
    }

    public async Task<TeacherReferenceState> GetTeacherReferenceAsync(Guid assignmentId, Guid questionId, CancellationToken ct = default)
        => ReadReference((await RequireReferenceQuestionAsync(assignmentId, questionId, ct)).TeacherReferenceJson);

    public async Task<TeacherReferenceState> UpdateTeacherReferenceAsync(Guid assignmentId, Guid questionId, UpdateTeacherReferenceInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (updateTeacherReferenceInputValidator ?? new UpdateTeacherReferenceValidator()).ValidateAndThrowAppAsync(input, ct);
        var question = await RequireReferenceQuestionAsync(assignmentId, questionId, ct);
        var old = ReadReference(question.TeacherReferenceJson);
        RequireVersion(old, input.ExpectedVersion);
        if (input.Text is null || input.AttachmentIds is null || input.AttachmentIds.Distinct().Count() != input.AttachmentIds.Count)
            throw new BadRequestException("Text and unique attachment IDs are required.");
        var attachments = input.AttachmentIds.Select((id, index) => (old.Attachments.FirstOrDefault(a => a.AttachmentId == id)
            ?? throw new BadRequestException("Attachment does not belong to the active question reference.")) with { OrderIndex = index }).ToList();
        var state = new TeacherReferenceState(checked(old.ReferenceVersion + 1), Guid.NewGuid(), input.Text, attachments, "draft");
        await WriteReferenceAsync(question, question.TeacherReferenceJson, state, ct);
        return state;
    }

    public async Task<TeacherReferenceState> UploadTeacherReferenceAsync(Guid assignmentId, Guid questionId, int expectedVersion,
        Stream content, string fileName, long length, CancellationToken ct = default)
    {
        var question = await RequireReferenceQuestionAsync(assignmentId, questionId, ct);
        var old = ReadReference(question.TeacherReferenceJson);
        RequireVersion(old, expectedVersion);
        const int limit = 5 * 1024 * 1024;
        if (length <= 0 || length > limit) throw new BadRequestException("Reference file must be between 1 byte and 5 MB.");
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        var (kind, contentType) = extension switch
        {
            ".png" => ("image", "image/png"),
            ".jpg" or ".jpeg" => ("image", "image/jpeg"),
            ".webp" => ("image", "image/webp"),
            ".pdf" => ("pdf", "application/pdf"),
            ".docx" => ("docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
            _ => throw new BadRequestException("Supported files: PNG, JPEG, WEBP, PDF, DOCX.")
        };
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int count;
        while ((count = await content.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + count > limit) throw new BadRequestException("Reference file exceeds 5 MB.");
            await buffer.WriteAsync(chunk.AsMemory(0, count), ct);
        }
        var bytes = buffer.ToArray();
        var valid = extension switch
        {
            ".png" => bytes.AsSpan().StartsWith(new byte[] {137, 80, 78, 71, 13, 10, 26, 10}),
            ".jpg" or ".jpeg" => bytes.AsSpan().StartsWith(new byte[] {255, 216, 255}),
            ".pdf" => bytes.AsSpan().StartsWith("%PDF-"u8),
            ".webp" => bytes.Length >= 12 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8) && bytes.AsSpan(8, 4).SequenceEqual("WEBP"u8),
            ".docx" => IsReferenceDocx(buffer),
            _ => false
        };
        if (!valid) throw new BadRequestException("File content does not match the reference file type.");
        var bucket = referenceStorageOptions?.Value.BucketName;
        if (string.IsNullOrWhiteSpace(bucket)) throw new ServiceUnavailableException("Reference storage bucket is not configured.");
        var version = checked(old.ReferenceVersion + 1);
        var id = Guid.NewGuid();
        var key = $"teacher-references/{assignmentId:D}/{questionId:D}/revision-{version}/{id:N}{extension}";
        buffer.Position = 0;
        await objectStorageService.UploadAsync(buffer, bucket, key, contentType, ct);
        var attachment = new ReferenceAttachment(id, old.Attachments.Count, kind, new(key), Path.GetFileName(fileName), contentType);
        var state = new TeacherReferenceState(version, Guid.NewGuid(), old.Text, old.Attachments.Append(attachment).ToArray(), "draft");
        // A failed CAS leaves an unreferenced immutable object; it never activates a stale revision.
        await WriteReferenceAsync(question, question.TeacherReferenceJson, state, ct);
        return state;
    }

    private static bool IsReferenceDocx(MemoryStream buffer)
    {
        try
        {
            buffer.Position = 0;
            using var archive = new ZipArchive(buffer, ZipArchiveMode.Read, leaveOpen: true);
            return archive.GetEntry("[Content_Types].xml") is not null && archive.GetEntry("word/document.xml") is not null;
        }
        catch (InvalidDataException) { return false; }
    }

    public Task<TeacherReferenceState> ExtractTeacherReferenceAsync(Guid assignmentId, Guid questionId, ReferenceVersionInput input, CancellationToken ct = default)
        => RunChargedAsync(TuteClass.Application.Services.AiCredits.AiFeatures.TeacherReferenceExtract, 0,
            token => ExtractTeacherReferenceCoreAsync(assignmentId, questionId, input, token), ct);

    private async Task<TeacherReferenceState> ExtractTeacherReferenceCoreAsync(Guid assignmentId, Guid questionId, ReferenceVersionInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (referenceVersionInputValidator ?? new ReferenceVersionValidator()).ValidateAndThrowAppAsync(input, ct);
        var question = await RequireReferenceQuestionAsync(assignmentId, questionId, ct);
        var old = ReadReference(question.TeacherReferenceJson);
        RequireVersion(old, input.ExpectedVersion);
        if (old.Status == "extracting" && old.ExtractionStartedAt > DateTime.UtcNow.AddMinutes(-15))
            throw new ConflictException("Reference extraction is already in progress.");
        if (old.ReferenceVersion < 1 || (string.IsNullOrWhiteSpace(old.Text) && old.Attachments.Count == 0))
            throw new BadRequestException("Teacher reference requires text or attachments.");
        var pending = old with { Status = "extracting", ApprovedSolution = null, Extraction = null, ExtractionStartedAt = DateTime.UtcNow };
        await WriteReferenceAsync(question, question.TeacherReferenceJson, pending, ct);
        var expected = JsonSerializer.Serialize(pending, JsonOptions);
        try
        {
            var response = await essayGradingAiClient.ExtractTeacherReferenceAsync(new(old.JobId, assignmentId, questionId,
                old.ReferenceVersion, new(old.Text, old.Attachments)), ct);
            if (response.SchemaVersion != 1 || response.JobId != old.JobId || response.AssignmentId != assignmentId
                || response.QuestionId != questionId || response.ReferenceVersion != old.ReferenceVersion
                || response.Status is not ("ready" or "reviewRequired")
                || (response.Status == "ready" && string.IsNullOrWhiteSpace(response.RawSolution))
                || (response.Status == "reviewRequired" && response.RawSolution is not null))
                throw new ServiceUnavailableException("Invalid teacher-reference extraction response.");
            var state = pending with { Status = response.Status, Extraction = response };
            await WriteReferenceAsync(question, expected, state, ct);
            return state;
        }
        catch
        {
            // Compare-and-swap also protects error handling from replacing a newer source revision.
            await assignmentRepository.CompareExchangeTeacherReferenceAsync(questionId, expected,
                JsonSerializer.Serialize(pending with { Status = "extractionFailed" }, JsonOptions), CancellationToken.None);
            throw;
        }
    }

    public async Task<TeacherReferenceState> ApproveTeacherReferenceAsync(Guid assignmentId, Guid questionId, ApproveTeacherReferenceInput input, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (approveTeacherReferenceInputValidator ?? new ApproveTeacherReferenceValidator()).ValidateAndThrowAppAsync(input, ct);
        var question = await RequireReferenceQuestionAsync(assignmentId, questionId, ct);
        var old = ReadReference(question.TeacherReferenceJson);
        RequireVersion(old, input.ExpectedVersion);
        if (input.JobId != old.JobId || old.Extraction is null || old.Status is not ("ready" or "reviewRequired" or "approved"))
            throw new ConflictException("Review the current extraction before approving the solution.");
        if (string.IsNullOrWhiteSpace(input.RawSolution)) throw new BadRequestException("Approved solution cannot be empty.");
        var state = old with { Status = "approved", ApprovedSolution = input.RawSolution.Trim() };
        await WriteReferenceAsync(question, question.TeacherReferenceJson, state, ct);
        return state;
    }

    private static string? ApprovedReferenceSolution(string? json)
    {
        if (json is null) return null;
        var reference = ReadReference(json);
        if (reference.Attachments.Count == 0 && string.IsNullOrWhiteSpace(reference.Text)) return null;
        if (reference.Status != "approved" || string.IsNullOrWhiteSpace(reference.ApprovedSolution))
            throw new BadRequestException("Approve the current teacher reference before generating a rubric.");
        return reference.ApprovedSolution;
    }
}
