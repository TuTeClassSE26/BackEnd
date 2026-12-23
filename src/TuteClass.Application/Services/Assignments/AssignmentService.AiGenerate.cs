using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.AiCredits;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    public async Task<StartAssignmentAiGenerateResultDto> StartAssignmentAiGenerateAsync(
        StartAssignmentAiGenerateInput input,
        CancellationToken cancellationToken = default)
    {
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
                throw new ForbiddenException("Chỉ giáo viên mới có quyền tạo đề bằng AI.");
            }

            throw new ForbiddenException("Không tìm thấy hồ sơ giáo viên.");
        }

        await subscriptionService.RequireAiAsync(teacherProfile.TeacherId, cancellationToken);

        if (string.IsNullOrWhiteSpace(input.ExamName))
        {
            throw new BadRequestException("Tên đề thi không được để trống.", "INVALID_EXAM_NAME");
        }

        var normalizedExamName = input.ExamName.Trim();
        if (normalizedExamName.Length > MaxMetadataLength)
        {
            throw new BadRequestException(
                $"Tên đề thi không được vượt quá {MaxMetadataLength} ký tự.",
                "INVALID_EXAM_NAME");
        }

        if (input.SubjectId == Guid.Empty)
        {
            throw new BadRequestException("Mã môn học không hợp lệ.", "INVALID_SUBJECT");
        }

        if (string.IsNullOrWhiteSpace(input.GradeId))
        {
            throw new BadRequestException("Khối lớp không được để trống.", "INVALID_GRADE");
        }

        if (!ClassGradeLevels.TryParse(input.GradeId, out var gradeLevel))
        {
            throw new BadRequestException("Khối lớp không hợp lệ.", "INVALID_GRADE");
        }

        if (gradeLevel is < ClassGradeLevel.Grade1 or > ClassGradeLevel.Grade12)
        {
            throw new BadRequestException(
                "Tạo đề bằng AI hiện chỉ hỗ trợ khối lớp từ 1 đến 12.",
                "UNSUPPORTED_GRADE_FOR_AI");
        }

        if (input.SessionId == Guid.Empty)
        {
            throw new BadRequestException("Mã buổi học không hợp lệ.", "INVALID_SESSION");
        }

        var activeRows = AssignmentMatrixPlanner.ActiveRows(input.Matrix);

        if (input.TextbookSeriesId == Guid.Empty)
        {
            throw new BadRequestException("Bộ sách không hợp lệ.", "INVALID_TEXTBOOK_SERIES");
        }

        if (input.TotalScore <= 0)
        {
            throw new BadRequestException("Tổng điểm phải lớn hơn 0.", "INVALID_TOTAL_SCORE");
        }

        var subject = await subjectRepository.GetByIdAsync(input.SubjectId, cancellationToken);
        if (subject is null || subject.IsDeleted ||
            !string.Equals(subject.Status, SubjectStatus.Active.ToString(), StringComparison.Ordinal))
        {
            throw new BadRequestException("Môn học không tồn tại hoặc đã bị xóa.", "INVALID_SUBJECT");
        }

        var session = await scheduleRepository.GetSessionWithDetailsAsync(input.SessionId, asNoTracking: true, cancellationToken);
        if (session is null || session.IsDeleted)
        {
            throw new BadRequestException("Buổi học không tồn tại hoặc đã bị xóa.", "INVALID_SESSION");
        }

        if (session.Class is null || session.Class.TeacherId != teacherProfile.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền tạo đề cho buổi học của lớp này.");
        }

        if (session.Class.SubjectId != input.SubjectId)
        {
            throw new BadRequestException("Môn học không khớp với buổi học đã chọn.", "INVALID_SUBJECT");
        }

        var inputGradeStorage = gradeLevel.ToStorageValue();
        if (!string.Equals(session.Class.GradeLevel, input.GradeId, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(session.Class.GradeLevel, inputGradeStorage, StringComparison.OrdinalIgnoreCase))
        {
            throw new BadRequestException("Khối lớp không khớp với buổi học đã chọn.", "INVALID_GRADE");
        }

        if (curriculumCatalog is null)
        {
            throw new InvalidOperationException("Curriculum catalog is not configured.");
        }

        var selection = await curriculumCatalog.ResolveKnowledgeAsync(
            input.SubjectId,
            inputGradeStorage,
            input.TextbookSeriesId,
            activeRows.Select(row => row.KnowledgeNodeId).ToList(),
            cancellationToken);
        var plan = AssignmentMatrixPlanner.Build(
            activeRows,
            selection.Items.ToDictionary(item => item.NodeId, item => item.Text),
            selection.Items.ToDictionary(
                item => item.NodeId,
                item => new AssignmentKnowledgePlace(item.Chapter, item.Lesson)));
        var chapter = selection.Chapter;

        var bucket = storageOptions.Value.BucketName;
        if (string.IsNullOrWhiteSpace(bucket))
        {
            throw new ServiceUnavailableException("Hệ thống lưu trữ tệp chưa được cấu hình.");
        }

        var outboxId = Guid.NewGuid();
        await using var creditHold = await HoldAiCreditsAsync(
            teacherProfile.TeacherId, AiFeatures.AssignmentGenerate, plan.QuestionCount, outboxId, cancellationToken);

        var jobId = Guid.NewGuid();
        var job = new ExamImportJob
        {
            JobId = jobId,
            DocumentId = Guid.NewGuid(),
            TeacherId = teacherProfile.TeacherId,
            ExamName = normalizedExamName,
            SubjectId = input.SubjectId,
            GradeId = inputGradeStorage,
            SessionId = input.SessionId,
            TextbookSeriesId = input.TextbookSeriesId,
            OriginalFileName = "ai-generated",
            Source = ExamImportSource.AiGenerate,
            OriginalBucket = null,
            OriginalKey = null,
            PreviewBucket = null,
            PreviewKey = null,
            ResultBucket = null,
            ResultKey = null,
            ErrorCode = null,
            ErrorMessage = null,
            CompletedAt = null,
            CreatedByUserId = userId,
            Progress = 10,
            CurrentStage = "queued",
            QuestionPlanJson = QuestionTagPlan.Serialize(plan.QuestionPlan
                .Select((slot, index) => new QuestionTagSlot(index + 1, slot.KnowledgeNodeId, slot.CognitiveLevel))
                .ToList())
        };

        await examImportJobRepository.AddAsync(job, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var aiCommand = new AssignmentGenerateAiCommand(
            SchemaVersion: AssignmentGenerateAiContract.SchemaVersion,
            MessageId: outboxId,
            JobId: job.JobId,
            JobType: AssignmentGenerateAiContract.JobType,
            CorrelationId: job.JobId.ToString("D"),
            RequestedAt: DateTime.UtcNow,
            Request: new AssignmentGenerateTeacherRequest(
                Subject: subject.SubjectName,
                Grade: (int)gradeLevel,
                Topics: plan.QuestionPlan.Select(slot => slot.Topic).Distinct().ToList(),
                QuestionCount: plan.QuestionCount,
                QuestionDistribution: new AssignmentGenerateQuestionDistribution(
                    Mcq: plan.McqCount,
                    TrueFalse: plan.TrueFalseCount,
                    Essay: plan.EssayCount),
                DifficultyDistribution: new AssignmentGenerateDifficultyDistribution(
                    Easy: plan.Easy,
                    Medium: plan.Medium,
                    Hard: plan.Hard),
                TotalScore: input.TotalScore,
                Chapter: string.IsNullOrWhiteSpace(chapter) ? null : chapter,
                QuestionPlan: plan.QuestionPlan
                    .Select(slot => new AssignmentGenerateQuestionPlanItem(
                        slot.Topic,
                        slot.QuestionType,
                        slot.Difficulty,
                        slot.Chapter,
                        slot.Lesson))
                    .ToList()));

        var outboxMessage = new OutboxMessage
        {
            Id = outboxId,
            EventType = AssignmentGenerateAiContract.EventType,
            AggregateId = job.JobId.ToString(),
            Payload = AssignmentGenerateAiContract.Serialize(aiCommand),
            Status = OutboxMessageStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await CommitReadyJobAndOutboxAsync(job, outboxMessage, cancellationToken);
        creditHold.Keep();

        logger.LogInformation(
            "AI assignment generation job queued: JobId={JobId}, OutboxId={OutboxId}, Mcq={Mcq}, Essay={Essay}",
            job.JobId,
            outboxMessage.Id,
            plan.McqCount,
            plan.EssayCount);

        return new StartAssignmentAiGenerateResultDto(
            JobId: job.JobId,
            ExamName: job.ExamName,
            SubjectId: job.SubjectId,
            GradeId: job.GradeId,
            SessionId: job.SessionId,
            Status: job.Status.ToApiValue(),
            Progress: job.Progress,
            Message: "Yêu cầu tạo đề bằng AI đã được xếp hàng xử lý.");
    }
}
