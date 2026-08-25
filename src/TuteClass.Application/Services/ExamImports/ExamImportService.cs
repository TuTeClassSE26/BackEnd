using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.ExamImports.Mappers;
using TuteClass.Application.Services.ExamImports.Models;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.ExamImports;

public sealed class ExamImportService(
    ICurrentUser currentUser,
    IUserRepository userRepository,
    ISubjectRepository subjectRepository,
    IScheduleRepository scheduleRepository,
    IExamImportJobRepository examImportJobRepository,
    IOutboxRepository outboxRepository,
    IUnitOfWork unitOfWork,
    IExamImportFileValidator fileValidator,
    IObjectStorageService objectStorageService,
    IOptions<ObjectStorageOptions> storageOptions,
    ILogger<ExamImportService> logger) : IExamImportService
{
    public async Task<ExamImportUploadResultDto> UploadExamImportAsync(
        UploadExamImportInput input,
        CancellationToken cancellationToken = default)
    {
        // 1. Authorization: Only authenticated teachers can import exams
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var teacherProfile = await userRepository.GetTeacherProfileByUserIdAsync(userId, cancellationToken);
        if (teacherProfile is null)
        {
            var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken);
            if (user is null || user.Role?.RoleName != RoleNames.Teacher)
            {
                throw new ForbiddenException("Chỉ giáo viên mới có quyền thực hiện chức năng nhập đề thi.");
            }

            throw new ForbiddenException("Không tìm thấy hồ sơ giáo viên.");
        }

        // 2. Validate metadata fields
        if (string.IsNullOrWhiteSpace(input.ExamName))
        {
            throw new BadRequestException("Tên đề thi không được để trống.", "INVALID_EXAM_NAME");
        }

        if (input.SubjectId == Guid.Empty)
        {
            throw new BadRequestException("Mã môn học không hợp lệ.", "INVALID_SUBJECT");
        }

        if (string.IsNullOrWhiteSpace(input.GradeId))
        {
            throw new BadRequestException("Khối lớp không được để trống.", "INVALID_GRADE");
        }

        var isGradeValid = ClassGradeLevels.IsValid(input.GradeId) || ClassGradeLevels.TryParse(input.GradeId, out _);
        if (!isGradeValid)
        {
            throw new BadRequestException("Khối lớp không hợp lệ.", "INVALID_GRADE");
        }

        if (input.SessionId == Guid.Empty)
        {
            throw new BadRequestException("Mã buổi học không hợp lệ.", "INVALID_SESSION");
        }

        // 3. Validate existence of entities in database
        var subject = await subjectRepository.GetByIdAsync(input.SubjectId, cancellationToken);
        if (subject is null || subject.IsDeleted)
        {
            throw new BadRequestException("Môn học không tồn tại hoặc đã bị xóa.", "INVALID_SUBJECT");
        }

        var session = await scheduleRepository.GetSessionWithDetailsAsync(input.SessionId, asNoTracking: true, cancellationToken);
        if (session is null || session.IsDeleted)
        {
            throw new BadRequestException("Buổi học không tồn tại hoặc đã bị xóa.", "INVALID_SESSION");
        }

        // 4. Domain permissions & consistency check
        if (session.Class is null || session.Class.TeacherId != teacherProfile.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền nhập đề thi cho buổi học của lớp này.");
        }

        if (session.Class.SubjectId != input.SubjectId)
        {
            throw new BadRequestException("Môn học không khớp với buổi học đã chọn.", "INVALID_SUBJECT");
        }

        ClassGradeLevels.TryParse(input.GradeId, out var parsedLevel);
        var inputGradeStorage = parsedLevel != default ? parsedLevel.ToStorageValue() : input.GradeId;
        if (!string.Equals(session.Class.GradeLevel, input.GradeId, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(session.Class.GradeLevel, inputGradeStorage, StringComparison.OrdinalIgnoreCase))
        {
            throw new BadRequestException("Khối lớp không khớp với buổi học đã chọn.", "INVALID_GRADE");
        }

        // 5. Validate file boundary, signature, and OOXML structure
        fileValidator.Validate(input.Content, input.FileName, input.ContentType, input.Length);

        // 6. Create ImportJob with initial status UPLOADING and persist in DB
        var job = new ExamImportJob
        {
            JobId = Guid.NewGuid(),
            TeacherId = teacherProfile.TeacherId,
            ExamName = input.ExamName.Trim(),
            SubjectId = input.SubjectId,
            GradeId = input.GradeId,
            SessionId = input.SessionId,
            OriginalFileName = input.FileName,
            Status = ExamImportStatus.Uploading,
            Progress = 5,
            CurrentStage = "Uploading",
            OriginalBucket = null,
            OriginalKey = null,
            PreviewBucket = null,
            PreviewKey = null,
            ResultBucket = null,
            ResultKey = null,
            ErrorCode = null,
            ErrorMessage = null,
            CompletedAt = null,
            CreatedByUserId = userId
        };

        await examImportJobRepository.AddAsync(job, cancellationToken);

        // 7. Upload to Object Storage with deterministic key and standard Content-Type
        var bucket = !string.IsNullOrWhiteSpace(storageOptions.Value?.BucketName)
            ? storageOptions.Value.BucketName
            : "tuteclass-exam-imports";

        var objectKey = ExamImportStorageKeyHelper.BuildOriginalKey(job.JobId, input.FileName);
        var standardContentType = ResolveStandardContentType(input.FileName, input.ContentType);

        try
        {
            await objectStorageService.UploadAsync(
                input.Content,
                bucket,
                objectKey,
                standardContentType,
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Failed to upload original exam file to object storage: JobId={JobId}, Bucket={Bucket}, Key={Key}",
                job.JobId,
                bucket,
                objectKey);

            job.MarkAsFailed("STORAGE_UPLOAD_FAILED", $"Tải tệp lên lưu trữ thất bại: {ex.Message}");
            await examImportJobRepository.UpdateAsync(job, cancellationToken);
            throw;
        }

        // 8. Transactional Outbox: Update Job + Insert OutboxMessage in a single atomic transaction
        job.OriginalBucket = bucket;
        job.OriginalKey = objectKey;
        job.Status = ExamImportStatus.Queued;
        job.CurrentStage = "Queued";
        job.Progress = 10;

        var aiCommand = ExamImportCommandMapper.ToAiCommand(job, standardContentType);
        var outboxMessage = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            EventType = "ExamImport.ProcessRequested",
            AggregateId = job.JobId.ToString(),
            Payload = JsonSerializer.Serialize(aiCommand),
            Status = OutboxMessageStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            await examImportJobRepository.UpdateAsync(job, cancellationToken);
            await outboxRepository.AddAsync(outboxMessage, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogError(ex, "Transaction failed while committing Job update and OutboxMessage for JobId={JobId}", job.JobId);
            throw;
        }

        logger.LogInformation(
            "Exam import job created, uploaded to S3, and queued in Outbox successfully: JobId={JobId}, Bucket={Bucket}, Key={Key}, OutboxId={OutboxId}",
            job.JobId,
            bucket,
            objectKey,
            outboxMessage.Id);

        return new ExamImportUploadResultDto(
            JobId: job.JobId,
            ExamName: job.ExamName,
            SubjectId: job.SubjectId,
            GradeId: job.GradeId,
            SessionId: job.SessionId,
            FileName: job.OriginalFileName,
            FileSizeBytes: input.Length,
            ContentType: standardContentType,
            Status: job.Status.ToString().ToUpperInvariant(),
            Progress: job.Progress,
            OriginalBucket: job.OriginalBucket,
            OriginalKey: job.OriginalKey,
            Message: "Tệp đề thi đã được tải lên lưu trữ và tạo tiến trình xử lý thành công.");
    }

    public async Task<ExamImportJobStatusDto> GetJobStatusAsync(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        // 1. Authorization
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var teacherProfile = await userRepository.GetTeacherProfileByUserIdAsync(userId, cancellationToken);
        if (teacherProfile is null)
        {
            var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken);
            if (user is null || user.Role?.RoleName != RoleNames.Teacher)
            {
                throw new ForbiddenException("Chỉ giáo viên mới có quyền xem trạng thái tiến trình nhập đề thi.");
            }

            throw new ForbiddenException("Không tìm thấy hồ sơ giáo viên.");
        }

        // 2. Fetch Job
        var job = await examImportJobRepository.GetByIdAsync(jobId, asNoTracking: true, cancellationToken);
        if (job is null || job.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy tiến trình nhập đề thi.");
        }

        // 3. Ensure teacher owns the job
        if (job.TeacherId != teacherProfile.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền xem trạng thái của tiến trình này.");
        }

        // 4. Sanitize and build status DTO
        ExamImportJobErrorDto? errorDto = null;
        if (job.Status == ExamImportStatus.Failed && !string.IsNullOrWhiteSpace(job.ErrorCode))
        {
            errorDto = new ExamImportJobErrorDto(
                job.ErrorCode,
                job.ErrorMessage ?? "Đã xảy ra lỗi khi xử lý đề thi.");
        }

        var previewAvailable = !string.IsNullOrWhiteSpace(job.PreviewKey);

        return new ExamImportJobStatusDto(
            JobId: job.JobId,
            Status: job.Status.ToString().ToUpperInvariant(),
            Progress: job.Progress,
            CurrentStage: job.CurrentStage,
            PreviewAvailable: previewAvailable,
            CompletedAt: job.CompletedAt,
            Error: errorDto);
    }

    private static string ResolveStandardContentType(string fileName, string? providedContentType)
    {
        var ext = Path.GetExtension(fileName);
        if (string.Equals(ext, ".docx", StringComparison.OrdinalIgnoreCase))
        {
            return "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
        }

        return "application/pdf";
    }
}
