using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Assignments.Validators;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    public const long MaxExamImportFigureBytes = 5 * 1024 * 1024;

    private static readonly HashSet<string> AllowedFigureExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".webp",
        ".pdf",
        ".docx"
    };

    public async Task<ExamImportFigureUploadResultDto> UploadExamImportFigureAsync(
        Guid jobId,
        ExamImportFigureUploadInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.Content);
        await (examImportFigureUploadInputValidator ?? new ExamImportFigureUploadValidator()).ValidateAndThrowAppAsync(input, cancellationToken);

        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var job = await examImportJobRepository.GetByIdAsync(jobId, asNoTracking: true, cancellationToken);
        if (job is null || job.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy tiến trình nhập đề thi.");
        }

        if (job.TeacherId != teacher.TeacherId)
        {
            logger.LogWarning(
                "Teacher {TeacherId} attempted to upload a figure for job {JobId} owned by teacher {OwnerTeacherId}",
                teacher.TeacherId, jobId, job.TeacherId);
            throw new ForbiddenException("Bạn không có quyền chỉnh sửa đề thi này.");
        }

        if (job.Status != ExamImportStatus.ReviewRequired)
        {
            throw new BadRequestException(
                "Chỉ có thể thêm tệp khi đề thi ở trạng thái chờ duyệt (ReviewRequired).",
                "INVALID_JOB_STATUS");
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

        var contentType = ResolveFigureContentType(extension, providedType);
        var filename = $"{Guid.NewGuid():N}{extension}";
        var objectKey = ExamImportStorageKeyHelper.BuildFigureKey(jobId, filename);
        var bucket = job.ResultBucket ?? storageOptions.Value.BucketName;

        await objectStorageService.UploadAsync(
            input.Content,
            bucket,
            objectKey,
            contentType,
            cancellationToken);

        var imageUrl = await objectStorageService.GetPresignedUrlAsync(
            bucket,
            objectKey,
            TimeSpan.FromMinutes(15),
            cancellationToken);

        if (string.Equals(extension, ".docx", StringComparison.OrdinalIgnoreCase))
        {
            await EnqueueDocumentPreviewAsync(
                bucket,
                objectKey,
                jobId.ToString(),
                cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation(
            "Uploaded exam-import figure JobId={JobId}, Filename={Filename}, SizeBytes={SizeBytes}",
            jobId, filename, input.Length);

        return new ExamImportFigureUploadResultDto(filename, imageUrl);
    }

    private static string ResolveFigureContentType(string extension, string? contentType)
    {
        if (!string.IsNullOrWhiteSpace(contentType)
            && IsCompatibleFigureContentType(extension, contentType))
        {
            return contentType;
        }

        return extension switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".pdf" => "application/pdf",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            _ => "image/jpeg"
        };
    }

    private static bool IsCompatibleFigureContentType(string extension, string contentType)
    {
        return extension switch
        {
            ".png" => contentType.Equals("image/png", StringComparison.OrdinalIgnoreCase),
            ".jpg" or ".jpeg" => contentType.StartsWith("image/jpeg", StringComparison.OrdinalIgnoreCase)
                || contentType.Equals("image/jpg", StringComparison.OrdinalIgnoreCase),
            ".webp" => contentType.Equals("image/webp", StringComparison.OrdinalIgnoreCase),
            ".pdf" => contentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase),
            ".docx" => contentType.Contains("wordprocessingml", StringComparison.OrdinalIgnoreCase)
                || contentType.Equals("application/msword", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}
