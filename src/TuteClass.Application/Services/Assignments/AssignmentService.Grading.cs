using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    public async Task<TeacherAssignmentGradingDto> GetTeacherGradingAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var assignment = await assignmentRepository.GetAssignmentForTeacherGradingAsync(
            assignmentId,
            cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy bài tập.");

        if (assignment.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy bài tập.");
        }

        await EnsureTeacherOwnsAssignmentClassAsync(teacher.TeacherId, assignment, cancellationToken);

        var importJob = await examImportJobRepository.GetByAssignmentIdAsync(assignment.AssignmentId, cancellationToken);
        var questions = assignment.Questions.OrderBy(question => question.OrderIndex).ToList();
        var questionDtos = questions.Select(MapTeacherGradingQuestion).ToList();
        var expiry = TimeSpan.FromMinutes(30);
        var bucket = importJob?.ResultBucket ?? storageOptions.Value.BucketName;

        var figureQuestions = questions.Select(question => new ExamImportReviewQuestionDto(
            QuestionId: question.QuestionId,
            OrderIndex: question.OrderIndex,
            QuestionType: question.QuestionType,
            Content: question.Content,
            Score: question.Score,
            Explanation: null,
            Choices: question.Options
                .OrderBy(option => option.OrderIndex)
                .Select(option => new ExamImportReviewChoiceDto(
                    OptionId: option.OptionId,
                    Content: option.Content,
                    IsCorrect: option.IsCorrect,
                    OrderIndex: option.OrderIndex ?? 0))
                .ToList(),
            ReviewIssues: [])).ToList();

        IReadOnlyDictionary<string, string> figureUrls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var previewUrls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (importJob is not null && !string.IsNullOrWhiteSpace(bucket))
        {
            figureUrls = await ExamImportResultLoader.PresignFigureUrlsAsync(
                importJob.JobId,
                bucket,
                objectStorageService,
                figureQuestions,
                expiry,
                logger,
                cancellationToken);

            foreach (var filename in figureUrls.Keys)
            {
                if (!ExamImportStorageKeyHelper.TryBuildSiblingPreviewKey(filename, out var previewName))
                {
                    continue;
                }

                var previewKey = ExamImportStorageKeyHelper.BuildFigureKey(importJob.JobId, previewName);
                var previewUrl = await PresignIfExistsAsync(bucket, previewKey, expiry, cancellationToken);
                if (!string.IsNullOrWhiteSpace(previewUrl))
                {
                    previewUrls[filename] = previewUrl;
                }
            }
        }

        var students = new List<TeacherGradingStudentDto>();
        foreach (var attempt in assignment.Attempts
                     .Where(item =>
                         item.Status is AttemptStatuses.Submitted or AttemptStatuses.Graded or AttemptStatuses.Expired)
                     .OrderBy(item => item.SubmittedAt ?? item.StartedAt))
        {
            var attachmentsByQuestion = await PresignStudentAnswerAttachmentsAsync(
                attempt.StudentAnswers,
                expiry,
                cancellationToken);
            students.Add(MapTeacherGradingStudent(
                attempt,
                questions,
                attachmentsByQuestion,
                gradingService.SummarizeAttempt(attempt)));
        }

        return new TeacherAssignmentGradingDto(
            AssignmentId: assignment.AssignmentId,
            ClassId: assignment.ClassId,
            Title: assignment.Title,
            ClassName: assignment.Class?.ClassName ?? string.Empty,
            Deadline: assignment.Deadline,
            TotalScore: ResolveTotalScore(assignment),
            ImportJobId: importJob?.JobId,
            Questions: questionDtos,
            Students: students,
            FigureUrls: figureUrls.Count == 0 ? null : figureUrls,
            FigurePreviewUrls: previewUrls.Count == 0 ? null : previewUrls);
    }

    public async Task<TeacherAttemptGradeResultDto> SaveTeacherAttemptGradesAsync(
        Guid assignmentId,
        Guid attemptId,
        SaveTeacherAttemptGradesInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var attempt = await assignmentRepository.GetAttemptByIdAsync(
            attemptId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken);

        if (attempt is null || attempt.IsDeleted || attempt.AssignmentId != assignmentId)
        {
            throw new NotFoundException("Không tìm thấy bài nộp.");
        }

        await EnsureTeacherOwnsAssignmentClassAsync(teacher.TeacherId, attempt.Assignment, cancellationToken);

        if (attempt.Status is not (AttemptStatuses.Submitted or AttemptStatuses.Graded or AttemptStatuses.Expired))
        {
            throw new BadRequestException(
                "Chỉ có thể chấm bài đã nộp.",
                "INVALID_ATTEMPT_STATUS");
        }

        if (input.ExpectedVersion is { } expectedVersion && expectedVersion != attempt.ConcurrencyToken)
        {
            throw new ConflictException("Bài nộp vừa thay đổi. Vui lòng tải lại rồi chấm lại.", "GRADE_CONFLICT");
        }

        var questions = attempt.Assignment.Questions.ToList();
        var questionIds = questions.Select(question => question.QuestionId).ToHashSet();
        var essayIds = questions
            .Where(AssignmentQuestionTypes.IsEssay)
            .Select(question => question.QuestionId)
            .ToHashSet();

        var grades = input.QuestionGrades ?? [];
        if (grades.GroupBy(item => item.QuestionId).Any(group => group.Count() > 1))
        {
            throw new BadRequestException("Danh sách điểm câu hỏi bị trùng.", "INVALID_GRADE_BATCH");
        }

        if (grades.Any(grade => !questionIds.Contains(grade.QuestionId)))
        {
            throw new BadRequestException("Câu hỏi không thuộc đề này.", "INVALID_QUESTION");
        }

        foreach (var grade in grades)
        {
            if (!essayIds.Contains(grade.QuestionId))
            {
                continue;
            }

            var question = questions.First(item => item.QuestionId == grade.QuestionId);
            var roundedScore = grade.Score is { } score ? Math.Round(score, 2) : (decimal?)null;
            if (roundedScore is { } scored && (scored < 0 || scored > question.Score))
            {
                throw new BadRequestException(
                    $"Điểm câu hỏi phải từ 0 đến {question.Score}.",
                    "INVALID_QUESTION_SCORE");
            }

            var answer = attempt.StudentAnswers.FirstOrDefault(item => item.QuestionId == grade.QuestionId && !item.IsDeleted);
            if (answer is null)
            {
                answer = new StudentAnswer
                {
                    AttemptId = attempt.AttemptId,
                    QuestionId = grade.QuestionId,
                    CreatedAt = DateTime.UtcNow
                };
                await assignmentRepository.AddStudentAnswerAsync(answer, cancellationToken);
                attempt.StudentAnswers.Add(answer);
            }

            answer.Score = roundedScore;
            if (grade.Comment is not null)
            {
                answer.Feedback = string.IsNullOrWhiteSpace(grade.Comment) ? null : grade.Comment.Trim();
            }

            answer.UpdatedAt = DateTime.UtcNow;
            assignmentRepository.UpdateStudentAnswer(answer);
        }

        if (input.GeneralComment is not null)
        {
            attempt.TeacherFeedback = string.IsNullOrWhiteSpace(input.GeneralComment)
                ? null
                : input.GeneralComment.Trim();
        }

        attempt.UpdatedAt = DateTime.UtcNow;

        var summary = gradingService.SummarizeAttempt(attempt);
        if (summary.PendingEssayCount > 0)
        {
            attempt.ReopenGrading();
        }
        else
        {
            attempt.CompleteGrading(summary.FinalScore ?? 0m);
        }

        assignmentRepository.UpdateAttempt(attempt);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (TransactionConflictException)
        {
            throw new ConflictException("Bài nộp vừa thay đổi. Vui lòng tải lại rồi chấm lại.", "GRADE_CONFLICT");
        }

        logger.LogInformation(
            "Teacher {TeacherId} saved grades for Attempt {AttemptId} Assignment {AssignmentId} Status={Status} Score={Score}",
            teacher.TeacherId,
            attempt.AttemptId,
            assignmentId,
            attempt.Status,
            attempt.Score);

        var attachmentsByQuestion = await PresignStudentAnswerAttachmentsAsync(
            attempt.StudentAnswers,
            TimeSpan.FromMinutes(30),
            cancellationToken);
        var studentSnapshot = MapTeacherGradingStudent(attempt, questions, attachmentsByQuestion, summary);

        return new TeacherAttemptGradeResultDto(
            AttemptId: attempt.AttemptId,
            Status: attempt.Status,
            Score: attempt.Score,
            TotalScore: summary.TotalScore,
            Subtotal: summary.Subtotal,
            PendingEssayCount: summary.PendingEssayCount,
            Version: attempt.ConcurrencyToken,
            GeneralComment: attempt.TeacherFeedback,
            Answers: studentSnapshot.Answers);
    }

    private async Task EnsureTeacherOwnsAssignmentClassAsync(
        Guid teacherId,
        Assignment assignment,
        CancellationToken cancellationToken)
    {
        var classEntity = assignment.Class ?? await classRepository.GetByIdAsync(assignment.ClassId, cancellationToken);
        if (classEntity is null)
        {
            throw new NotFoundException("Không tìm thấy lớp học.");
        }

        if (classEntity.TeacherId != teacherId)
        {
            logger.LogWarning(
                "Teacher {TeacherId} attempted to grade assignment {AssignmentId} in class {ClassId} owned by {OwnerTeacherId}",
                teacherId,
                assignment.AssignmentId,
                assignment.ClassId,
                classEntity.TeacherId);
            throw new ForbiddenException("Bạn không có quyền chấm bài của lớp này.");
        }
    }

    private static TeacherGradingQuestionDto MapTeacherGradingQuestion(AssignmentQuestion question)
    {
        var options = question.Options
            .OrderBy(option => option.OrderIndex)
            .Select((option, index) => new TeacherGradingOptionDto(
                OptionId: option.OptionId,
                Label: OptionLabel(index),
                Content: option.Content,
                IsCorrect: option.IsCorrect,
                OrderIndex: option.OrderIndex ?? index + 1))
            .ToList();

        return new TeacherGradingQuestionDto(
            QuestionId: question.QuestionId,
            QuestionType: question.QuestionType,
            Content: question.Content,
            Score: question.Score,
            Options: options,
            CorrectOptionLabel: options.FirstOrDefault(option => option.IsCorrect)?.Label);
    }

    private static TeacherGradingStudentDto MapTeacherGradingStudent(
        AssignmentAttempt attempt,
        IReadOnlyList<AssignmentQuestion> questions,
        IReadOnlyDictionary<Guid, IReadOnlyList<StudentAnswerAttachmentDto>> attachmentsByQuestion,
        GradingResult summary)
    {
        var answersByQuestion = attempt.StudentAnswers
            .Where(answer => !answer.IsDeleted)
            .GroupBy(answer => answer.QuestionId)
            .ToDictionary(group => group.Key, group => group.First());
        var name = attempt.Student?.User?.FullName?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "Học sinh";
        }

        return new TeacherGradingStudentDto(
            StudentId: attempt.StudentId,
            AttemptId: attempt.AttemptId,
            Name: name,
            Status: attempt.Status,
            SubmittedAt: attempt.SubmittedAt,
            GeneralComment: attempt.TeacherFeedback,
            Answers: questions.Select(question =>
            {
                answersByQuestion.TryGetValue(question.QuestionId, out var answer);
                var options = question.Options.OrderBy(option => option.OrderIndex).ToList();
                string? selectedLabel = null;
                if (answer?.SelectedOptionId is { } selectedId)
                {
                    var selectedIndex = options.FindIndex(option => option.OptionId == selectedId);
                    if (selectedIndex >= 0)
                    {
                        selectedLabel = OptionLabel(selectedIndex);
                    }
                }

                attachmentsByQuestion.TryGetValue(question.QuestionId, out var files);
                return new TeacherGradingAnswerDto(
                    QuestionId: question.QuestionId,
                    SelectedOptionId: answer?.SelectedOptionId,
                    SelectedOptionLabel: selectedLabel,
                    AnswerText: answer?.AnswerText,
                    Score: answer?.Score,
                    Comment: answer?.Feedback,
                    Attachments: MapTeacherGradingAttachments(files));
            }).ToList(),
            FinalScore: summary.FinalScore,
            Subtotal: summary.Subtotal,
            McqEarned: summary.McqEarned,
            McqMax: summary.McqMax,
            EssayEarned: summary.EssayEarned,
            EssayMax: summary.EssayMax,
            PendingEssayCount: summary.PendingEssayCount,
            Version: attempt.ConcurrencyToken);
    }

    private static IReadOnlyList<TeacherGradingAttachmentDto> MapTeacherGradingAttachments(
        IReadOnlyList<StudentAnswerAttachmentDto>? files)
    {
        if (files is null || files.Count == 0)
        {
            return [];
        }

        return files.Select(file =>
        {
            var isImage = file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
            var isDocx = file.ContentType.Contains("wordprocessingml", StringComparison.OrdinalIgnoreCase)
                || file.OriginalName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase)
                || file.FileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase);
            var hasPdfPreview = !string.IsNullOrWhiteSpace(file.PreviewUrl);
            // Prefer PDF preview for DOCX when ready so teachers can annotate like PDF.
            var kind = isImage
                ? "images"
                : isDocx && !hasPdfPreview
                    ? "docx_preview"
                    : "pdf";
            var url = isImage ? file.Url : (file.PreviewUrl ?? file.Url);
            return new TeacherGradingAttachmentDto(
                AttachmentId: file.AttachmentId,
                FileName: file.FileName,
                OriginalName: file.OriginalName,
                ContentType: file.ContentType,
                Kind: kind,
                Url: url,
                PreviewUrl: file.PreviewUrl,
                // Viewer đọc số trang thật từ file; 1 chỉ là fallback khi API chưa biết.
                PageCount: 1);
        }).ToList();
    }

    private static string OptionLabel(int index)
        => index >= 0 && index < 26 ? ((char)('A' + index)).ToString() : (index + 1).ToString();
}
