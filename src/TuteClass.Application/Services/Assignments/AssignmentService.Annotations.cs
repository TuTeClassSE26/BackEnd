using FluentValidation;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Application.Services.Assignments.Models;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    public async Task<AttemptAnnotationSnapshotDto> GetAttemptAnnotationsAsync(
        Guid assignmentId,
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        var attempt = await RequireTeacherGradingAttachmentAsync(
            assignmentId, attemptId, questionId, attachmentId, cancellationToken);
        var stored = await assignmentRepository.GetAttemptAnswerAnnotationAsync(
            attempt.AttemptId, questionId, attachmentId, cancellationToken);
        return MapAnnotationSnapshot(attemptId, questionId, attachmentId, stored);
    }

    public async Task<AttemptAnnotationSnapshotDto> SaveAttemptAnnotationsAsync(
        Guid assignmentId,
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        SaveAttemptAnnotationsInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (saveAttemptAnnotationsInputValidator ?? new SaveAttemptAnnotationsValidator()).ValidateAndThrowAppAsync(input, cancellationToken);
        var attempt = await RequireTeacherGradingAttachmentAsync(
            assignmentId, attemptId, questionId, attachmentId, cancellationToken);

        var stored = await assignmentRepository.GetAttemptAnswerAnnotationAsync(
            attempt.AttemptId, questionId, attachmentId, cancellationToken);
        var currentRevision = stored?.Revision ?? 0;
        if (input.ExpectedRevision != currentRevision)
        {
            throw new ConflictException("Layer chấm vừa thay đổi. Giữ bản nháp rồi tải lại.", "ANNOTATION_CONFLICT");
        }

        var payload = JsonSerializer.Serialize(new
        {
            layers = (input.Layers ?? []).Select(layer => new
            {
                layerKey = layer.LayerKey,
                pageIndex = layer.PageIndex,
                annotations = layer.Annotations
            })
        });

        if (stored is null)
        {
            stored = new AttemptAnswerAnnotation
            {
                AttemptId = attempt.AttemptId,
                QuestionId = questionId,
                AttachmentId = attachmentId,
                PayloadJson = payload,
                Revision = 1,
            };
            await assignmentRepository.AddAttemptAnswerAnnotationAsync(stored, cancellationToken);
        }
        else
        {
            stored.PayloadJson = payload;
            stored.Revision += 1;

            assignmentRepository.UpdateAttemptAnswerAnnotation(stored);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException("Layer chấm vừa thay đổi. Giữ bản nháp rồi tải lại.", "ANNOTATION_CONFLICT");
        }

        logger.LogInformation(
            "Saved annotations AttemptId={AttemptId} AttachmentId={AttachmentId} Revision={Revision}",
            attemptId,
            attachmentId,
            stored.Revision);

        return MapAnnotationSnapshot(attemptId, questionId, attachmentId, stored);
    }

    public async Task<DocxStructuredPreviewDto> GetAttemptDocxPreviewAsync(
        Guid assignmentId,
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        var attempt = await RequireTeacherGradingAttachmentAsync(
            assignmentId, attemptId, questionId, attachmentId, cancellationToken);
        return await ReadDocxPreviewAsync(attempt, attachmentId, cancellationToken);
    }

    public Task<DocxStructuredPreviewDto> GetStudentAttemptDocxPreviewAsync(
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
        => ReadStudentReviewFileAsync(attemptId, questionId, attachmentId, ReadDocxPreviewAsync, cancellationToken);

    public Task<TeacherAttachmentFileDto> GetStudentAttemptAttachmentFileAsync(
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
        => ReadStudentReviewFileAsync(attemptId, questionId, attachmentId, ReadAttachmentFileAsync, cancellationToken);

    private async Task<DocxStructuredPreviewDto> ReadDocxPreviewAsync(
        AssignmentAttempt attempt,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var attachment = attempt.StudentAnswers
            .SelectMany(answer => answer.Attachments)
            .First(item => item.AttachmentId == attachmentId && !item.IsDeleted);

        var isDocx = attachment.ContentType.Contains("wordprocessingml", StringComparison.OrdinalIgnoreCase)
            || attachment.OriginalName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)
            || attachment.FileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase);
        if (!isDocx)
        {
            throw new BadRequestException("Tệp này không phải DOCX.", "INVALID_ATTACHMENT_TYPE");
        }

        var bucket = storageOptions.Value.BucketName;
        await using var stream = await objectStorageService.DownloadAsync(bucket, attachment.ObjectKey, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy tệp trên storage.");
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory, cancellationToken);
        memory.Position = 0;
        return DocxStructuredPreviewReader.Read(memory, attachment.OriginalName);
    }

    public async Task<TeacherAttachmentFileDto> GetAttemptAttachmentFileAsync(
        Guid assignmentId,
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        var attempt = await RequireTeacherGradingAttachmentAsync(
            assignmentId, attemptId, questionId, attachmentId, cancellationToken);
        return await ReadAttachmentFileAsync(attempt, attachmentId, cancellationToken);
    }

    private async Task<TeacherAttachmentFileDto> ReadAttachmentFileAsync(
        AssignmentAttempt attempt,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var attachment = attempt.StudentAnswers
            .SelectMany(answer => answer.Attachments)
            .First(item => item.AttachmentId == attachmentId && !item.IsDeleted);

        var bucket = storageOptions.Value.BucketName;
        var usedPreview = !string.IsNullOrWhiteSpace(attachment.PreviewKey);
        var objectKey = usedPreview ? attachment.PreviewKey! : attachment.ObjectKey;
        var stream = await objectStorageService.DownloadAsync(bucket, objectKey, cancellationToken);
        if (stream is null && usedPreview)
        {
            usedPreview = false;
            stream = await objectStorageService.DownloadAsync(bucket, attachment.ObjectKey, cancellationToken);
        }

        if (stream is null)
        {
            throw new NotFoundException("Không tìm thấy tệp trên storage.");
        }

        var memory = new MemoryStream();
        await using (stream)
        {
            await stream.CopyToAsync(memory, cancellationToken);
        }

        memory.Position = 0;
        var contentType = usedPreview
            ? "application/pdf"
            : string.IsNullOrWhiteSpace(attachment.ContentType)
                ? "application/octet-stream"
                : attachment.ContentType;
        var fileName = string.IsNullOrWhiteSpace(attachment.OriginalName)
            ? attachment.FileName
            : attachment.OriginalName;
        return new TeacherAttachmentFileDto(memory, contentType, fileName);
    }

    private async Task<T> ReadStudentReviewFileAsync<T>(
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        Func<AssignmentAttempt, Guid, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken)
    {
        var student = await RequireStudentAsync(cancellationToken);
        var attempt = await assignmentRepository.GetAttemptByIdAsync(
            attemptId, includeDetails: true, asNoTracking: true, cancellationToken);
        if (attempt is null || attempt.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy lượt làm bài thi.");
        }

        if (attempt.StudentId != student.StudentId)
        {
            throw new ForbiddenException("Bạn không có quyền xem bài làm của học sinh khác.");
        }

        if (attempt.Status is not (AttemptStatuses.Submitted or AttemptStatuses.Graded or AttemptStatuses.Expired))
        {
            throw new BadRequestException("Bài thi chưa được nộp.", "ATTEMPT_NOT_SUBMITTED");
        }

        var allSubmitted = await assignmentRepository.HaveAllStudentsSubmittedAsync(
            attempt.Assignment.AssignmentId, attempt.Assignment.ClassId, cancellationToken);
        var canView = allSubmitted || attempt.Assignment.Deadline is { } deadline && deadline <= DateTime.UtcNow;
        if (!canView)
        {
            throw new ForbiddenException("Bài làm chưa được mở để xem.");
        }

        var answer = attempt.StudentAnswers.FirstOrDefault(item => item.QuestionId == questionId && !item.IsDeleted)
            ?? throw new NotFoundException("Không tìm thấy câu trả lời.");
        if (!answer.Attachments.Any(item => item.AttachmentId == attachmentId && !item.IsDeleted))
        {
            throw new NotFoundException("Không tìm thấy tệp bài làm.");
        }

        return await read(attempt, attachmentId, cancellationToken);
    }

    private async Task<AssignmentAttempt> RequireTeacherGradingAttachmentAsync(
        Guid assignmentId,
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);
        var attempt = await assignmentRepository.GetAttemptByIdAsync(
            attemptId,
            includeDetails: true,
            asNoTracking: true,
            cancellationToken);
        if (attempt is null || attempt.IsDeleted || attempt.AssignmentId != assignmentId)
        {
            throw new NotFoundException("Không tìm thấy bài nộp.");
        }

        await EnsureTeacherOwnsAssignmentClassAsync(teacher.TeacherId, attempt.Assignment, cancellationToken);

        var answer = attempt.StudentAnswers.FirstOrDefault(item => item.QuestionId == questionId && !item.IsDeleted)
            ?? throw new NotFoundException("Không tìm thấy câu trả lời.");
        if (!answer.Attachments.Any(item => item.AttachmentId == attachmentId && !item.IsDeleted))
        {
            throw new NotFoundException("Không tìm thấy tệp bài làm.");
        }

        return attempt;
    }

    private static AttemptAnnotationSnapshotDto MapAnnotationSnapshot(
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        AttemptAnswerAnnotation? stored)
    {
        if (stored is null)
        {
            return new AttemptAnnotationSnapshotDto(attemptId, questionId, attachmentId, 0, []);
        }

        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(stored.PayloadJson) ? "{}" : stored.PayloadJson);
        var layers = new List<AttemptAnnotationLayerDto>();
        if (document.RootElement.TryGetProperty("layers", out var layersElement)
            && layersElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var layer in layersElement.EnumerateArray())
            {
                var layerKey = layer.TryGetProperty("layerKey", out var key) ? key.GetString() ?? "0" : "0";
                var pageIndex = layer.TryGetProperty("pageIndex", out var page) && page.TryGetInt32(out var parsed)
                    ? parsed
                    : 0;
                var annotations = layer.TryGetProperty("annotations", out var items) && items.ValueKind is JsonValueKind.Array
                    ? items.Clone()
                    : JsonSerializer.SerializeToElement(Array.Empty<object>());
                layers.Add(new AttemptAnnotationLayerDto(layerKey, pageIndex, annotations));
            }
        }

        return new AttemptAnnotationSnapshotDto(attemptId, questionId, attachmentId, stored.Revision, layers);
    }
}
