using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    public async Task<TuteClass.Application.Services.EssayGrading.Models.OcrProcessResultDto> OcrEssayAnswerAttachmentAsync(
        Guid attemptId, Guid questionId, Guid attachmentId, CancellationToken cancellationToken = default)
    {
        var student = await RequireStudentAsync(cancellationToken);
        var attempt = await assignmentRepository.GetAttemptByIdAsync(attemptId, true, false, cancellationToken);
        if (attempt is null || attempt.IsDeleted) throw new NotFoundException("Không tìm thấy lượt làm bài thi.");
        if (attempt.StudentId != student.StudentId) throw new ForbiddenException("Bạn không có quyền truy cập bài làm này.");
        if (attempt.Status != AttemptStatuses.InProgress)
            throw new BadRequestException("Chỉ có thể OCR khi đang làm bài.", "INVALID_ATTEMPT_STATUS");
        if (DateTime.UtcNow > ResolveExpiresAt(attempt, attempt.Assignment))
            throw new BadRequestException("Thời gian làm bài đã kết thúc.", "ATTEMPT_EXPIRED");
        var question = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == questionId && !q.IsDeleted);
        if (question is null || !string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
            throw new BadRequestException("Câu hỏi không thuộc đề thi tự luận này.", "INVALID_QUESTION");
        var answer = await assignmentRepository.GetStudentAnswerAsync(attemptId, questionId, cancellationToken);
        var attachment = answer?.Attachments.FirstOrDefault(a => a.AttachmentId == attachmentId && !a.IsDeleted);
        if (attachment is null) throw new NotFoundException("Không tìm thấy ảnh bài làm đã lưu.");
        if (!attachment.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            throw new BadRequestException("OCR chỉ hỗ trợ ảnh bài làm.");
        var url = await objectStorageService.GetPresignedUrlAsync(storageOptions.Value.BucketName,
            attachment.ObjectKey, TimeSpan.FromMinutes(5), cancellationToken);
        var result = await essayGradingAiClient.OcrStudentAnswerAsync(new(ImageUrl: url), cancellationToken);
        if (result is null || string.IsNullOrWhiteSpace(result.RawText))
            throw new ServiceUnavailableException("OCR không nhận diện được nội dung bài làm.");
        return new(result.RawText, (result.StudentSteps ?? []).Select(s =>
            new TuteClass.Application.Services.EssayGrading.Models.StudentStepDto(s.StepIndex, s.RawText, s.LatexContent)).ToList(),
            result.Confidence ?? 0m);
    }

    public const int MaxEssayAnswerFiles = 10;

    public async Task<StudentAnswerAttachmentDto> UploadEssayAnswerFileAsync(
        Guid attemptId,
        Guid questionId,
        ExamImportFigureUploadInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.Content);

        var student = await RequireStudentAsync(cancellationToken);
        var attempt = await assignmentRepository.GetAttemptByIdAsync(
            attemptId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken);

        if (attempt is null || attempt.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy lượt làm bài thi.");
        }

        if (attempt.StudentId != student.StudentId)
        {
            logger.LogWarning(
                "IDOR blocked: Student {StudentId} attempted to upload a file on attempt {AttemptId} owned by {OwnerStudentId}",
                student.StudentId, attemptId, attempt.StudentId);
            throw new ForbiddenException("Bạn không có quyền nộp tệp cho lượt làm bài của học sinh khác.");
        }

        if (attempt.Status != AttemptStatuses.InProgress)
        {
            throw new BadRequestException("Chỉ có thể nộp tệp khi đang làm bài.", "INVALID_ATTEMPT_STATUS");
        }

        var expiresAt = ResolveExpiresAt(attempt, attempt.Assignment);
        if (DateTime.UtcNow > expiresAt)
        {
            await FinalizeTimedOutAttemptAsync(attempt, expiresAt, cancellationToken);
            throw new BadRequestException("Thời gian làm bài đã kết thúc.", "ATTEMPT_EXPIRED");
        }

        var question = attempt.Assignment.Questions.FirstOrDefault(item => item.QuestionId == questionId);
        if (question is null)
        {
            throw new BadRequestException("Câu hỏi không thuộc đề thi này.", "INVALID_QUESTION");
        }

        if (!string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
        {
            throw new BadRequestException("Chỉ được nộp tệp cho câu tự luận.", "ESSAY_FILE_NOT_ALLOWED");
        }

        if (input.Length <= 0)
        {
            throw new BadRequestException("Tệp đính kèm không được để trống.", "EMPTY_FIGURE_FILE");
        }

        if (input.Length > MaxExamImportFigureBytes)
        {
            throw new BadRequestException("Tệp đính kèm không được lớn hơn 5 MB.", "FIGURE_TOO_LARGE");
        }

        var extension = Path.GetExtension(input.FileName)?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension) || !AllowedFigureExtensions.Contains(extension))
        {
            throw new BadRequestException("Chỉ chấp nhận PNG, JPEG, WEBP, PDF hoặc DOCX.", "INVALID_FIGURE_TYPE");
        }

        var providedType = input.ContentType?.Trim();
        if (!string.IsNullOrWhiteSpace(providedType)
            && !providedType.Equals("application/octet-stream", StringComparison.OrdinalIgnoreCase)
            && !IsCompatibleFigureContentType(extension, providedType))
        {
            throw new BadRequestException("Chỉ chấp nhận PNG, JPEG, WEBP, PDF hoặc DOCX.", "INVALID_FIGURE_TYPE");
        }

        var answer = await assignmentRepository.GetStudentAnswerAsync(attemptId, questionId, cancellationToken);
        if (answer is null)
        {
            answer = new StudentAnswer
            {
                AttemptId = attemptId,
                QuestionId = questionId
            };
            await assignmentRepository.AddStudentAnswerAsync(answer, cancellationToken);
        }

        var existingCount = answer.Attachments.Count(item => !item.IsDeleted);
        if (existingCount >= MaxEssayAnswerFiles)
        {
            throw new BadRequestException(
                $"Mỗi câu tự luận chỉ được nộp tối đa {MaxEssayAnswerFiles} tệp.",
                "TOO_MANY_ANSWER_FILES");
        }

        var contentType = ResolveFigureContentType(extension, providedType);
        var filename = $"{Guid.NewGuid():N}{extension}";
        var objectKey = ExamImportStorageKeyHelper.BuildAttemptAnswerFileKey(attemptId, answer.AnswerId, filename);
        var bucket = storageOptions.Value.BucketName;
        ExamImportStorageKeyHelper.TryBuildSiblingPreviewKey(objectKey, out var previewKey);

        await objectStorageService.UploadAsync(
            input.Content,
            bucket,
            objectKey,
            contentType,
            cancellationToken);

        var attachment = new StudentAnswerAttachment
        {
            AnswerId = answer.AnswerId,
            FileName = filename,
            OriginalName = Path.GetFileName(input.FileName),
            ContentType = contentType,
            ObjectKey = objectKey,
            PreviewKey = string.IsNullOrWhiteSpace(previewKey) ? null : previewKey,
            SizeBytes = input.Length
        };
        await assignmentRepository.AddStudentAnswerAttachmentAsync(attachment, cancellationToken);

        if (string.Equals(extension, ".docx", StringComparison.OrdinalIgnoreCase))
        {
            await EnqueueDocumentPreviewAsync(bucket, objectKey, attemptId.ToString(), cancellationToken);
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException("Lượt làm bài vừa thay đổi. Vui lòng tải lại.", "ANSWER_STATE_CONFLICT");
        }

        var url = await objectStorageService.GetPresignedUrlAsync(
            bucket,
            objectKey,
            MaxPresignedUrlExpiry,
            cancellationToken);

        logger.LogInformation(
            "Uploaded essay answer file AttemptId={AttemptId} QuestionId={QuestionId} AttachmentId={AttachmentId} SizeBytes={SizeBytes}",
            attemptId,
            questionId,
            attachment.AttachmentId,
            input.Length);

        return new StudentAnswerAttachmentDto(
            AttachmentId: attachment.AttachmentId,
            FileName: attachment.FileName,
            OriginalName: attachment.OriginalName,
            ContentType: attachment.ContentType,
            SizeBytes: attachment.SizeBytes,
            Url: url,
            PreviewUrl: null);
    }

    public async Task DeleteEssayAnswerFileAsync(
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        var student = await RequireStudentAsync(cancellationToken);
        var attempt = await assignmentRepository.GetAttemptByIdAsync(
            attemptId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken);

        if (attempt is null || attempt.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy lượt làm bài thi.");
        }

        if (attempt.StudentId != student.StudentId)
        {
            logger.LogWarning(
                "IDOR blocked: Student {StudentId} attempted to delete a file on attempt {AttemptId} owned by {OwnerStudentId}",
                student.StudentId, attemptId, attempt.StudentId);
            throw new ForbiddenException("Bạn không có quyền xóa tệp của học sinh khác.");
        }

        if (attempt.Status != AttemptStatuses.InProgress)
        {
            throw new BadRequestException("Chỉ có thể xóa tệp khi đang làm bài.", "INVALID_ATTEMPT_STATUS");
        }

        var expiresAt = ResolveExpiresAt(attempt, attempt.Assignment);
        if (DateTime.UtcNow > expiresAt)
        {
            await FinalizeTimedOutAttemptAsync(attempt, expiresAt, cancellationToken);
            throw new BadRequestException("Thời gian làm bài đã kết thúc.", "ATTEMPT_EXPIRED");
        }

        var answer = await assignmentRepository.GetStudentAnswerAsync(attemptId, questionId, cancellationToken);
        var attachment = answer?.Attachments.FirstOrDefault(item =>
            item.AttachmentId == attachmentId && !item.IsDeleted);

        if (answer is null || attachment is null)
        {
            throw new NotFoundException("Không tìm thấy tệp đính kèm.");
        }

        attachment.IsDeleted = true;

        attachment.DeletedByUserId = student.UserId;


        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException("Lượt làm bài vừa thay đổi. Vui lòng tải lại.", "ANSWER_STATE_CONFLICT");
        }

        logger.LogInformation(
            "Deleted essay answer file AttemptId={AttemptId} QuestionId={QuestionId} AttachmentId={AttachmentId}",
            attemptId,
            questionId,
            attachmentId);
    }
}
