using System.Text.Json;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    public async Task<SingleQuestionAiEvaluationResultDto> EvaluateSingleQuestionWithAiAsync(
        Guid attemptId,
        Guid questionId,
        CancellationToken cancellationToken = default)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var attempt = await assignmentRepository.GetAttemptByIdAsync(
            attemptId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken);

        if (attempt is null || attempt.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy lượt làm bài của học sinh.");
        }

        // Verify teacher ownership of the class
        var classEntity = await classRepository.GetByIdAsync(attempt.Assignment.ClassId, cancellationToken);
        if (classEntity is null || classEntity.TeacherId != teacher.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền chấm bài thi của lớp học này.");
        }

        var question = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == questionId);
        if (question is null)
        {
            throw new NotFoundException("Không tìm thấy câu hỏi trong đề thi.");
        }

        if (!string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
        {
            throw new BadRequestException("Chức năng AI soi câu chỉ áp dụng cho câu hỏi tự luận (ESSAY).", "NOT_ESSAY_QUESTION");
        }

        var studentAnswer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == questionId);
        var answerText = studentAnswer?.AnswerText ?? string.Empty;

        var requestPayload = new SingleQuestionGradingRequest(
            SubmissionId: attempt.AttemptId.ToString(),
            QuestionId: question.QuestionId.ToString(),
            RawProblem: question.Content,
            MaxScore: question.Score,
            StudentAnswerText: answerText,
            StudentSteps: null,
            ReferenceMethod: null);

        var aiResponse = await essayGradingAiClient.EvaluateSingleQuestionAsync(requestPayload, cancellationToken);
        var result = aiResponse.Result;

        // Lưu tạm kết quả gợi ý của AI vào StudentAnswer
        var aiFeedbackJson = JsonSerializer.Serialize(result.StepEvaluations, JsonOptions);
        if (studentAnswer is null)
        {
            studentAnswer = new StudentAnswer
            {
                AnswerId = Guid.NewGuid(),
                AttemptId = attemptId,
                QuestionId = questionId,
                AnswerText = string.Empty,
                AiSuggestedScore = result.SuggestedScore,
                AiFeedbackJson = aiFeedbackJson,
                GradingStatus = GradingStatuses.AiSuggested,
                CreatedAt = DateTime.UtcNow
            };
            await assignmentRepository.AddStudentAnswerAsync(studentAnswer, cancellationToken);
        }
        else
        {
            studentAnswer.AiSuggestedScore = result.SuggestedScore;
            studentAnswer.AiFeedbackJson = aiFeedbackJson;
            studentAnswer.GradingStatus = GradingStatuses.AiSuggested;
            studentAnswer.UpdatedAt = DateTime.UtcNow;
            assignmentRepository.UpdateStudentAnswer(studentAnswer);
        }

        attempt.UpdatedAt = DateTime.UtcNow;
        assignmentRepository.UpdateAttempt(attempt);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "AI single question evaluated: AttemptId={AttemptId}, QuestionId={QuestionId}, SuggestedScore={SuggestedScore}/{MaxScore}",
            attemptId, questionId, result.SuggestedScore, result.MaxPossibleScore);

        return new SingleQuestionAiEvaluationResultDto(
            AttemptId: attemptId,
            QuestionId: questionId,
            SuggestedScore: result.SuggestedScore,
            MaxPossibleScore: result.MaxPossibleScore,
            ReviewStatus: result.ReviewStatus,
            DetectedMethodName: result.DetectedMethodName,
            StepEvaluations: result.StepEvaluations,
            TeacherReviewReasons: result.TeacherReviewReasons);
    }

    public async Task<SubmissionAiEvaluationResultDto> EvaluateSubmissionQuestionsWithAiAsync(
        Guid attemptId,
        CancellationToken cancellationToken = default)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var attempt = await assignmentRepository.GetAttemptByIdAsync(
            attemptId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken);

        if (attempt is null || attempt.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy lượt làm bài của học sinh.");
        }

        var classEntity = await classRepository.GetByIdAsync(attempt.Assignment.ClassId, cancellationToken);
        if (classEntity is null || classEntity.TeacherId != teacher.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền chấm bài thi của lớp học này.");
        }

        var essayQuestions = attempt.Assignment.Questions
            .Where(q => string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
            .OrderBy(q => q.OrderIndex)
            .ToList();

        if (essayQuestions.Count == 0)
        {
            return new SubmissionAiEvaluationResultDto(attemptId, 0, []);
        }

        var questionItems = essayQuestions.Select(q =>
        {
            var ans = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == q.QuestionId);
            return new SubmissionQuestionGradingItem(
                SubmissionId: attempt.AttemptId.ToString(),
                QuestionId: q.QuestionId.ToString(),
                RawProblem: q.Content,
                MaxScore: q.Score,
                StudentAnswerText: ans?.AnswerText ?? string.Empty);
        }).ToList();

        var requestPayload = new SubmissionQuestionsGradingRequest(
            SubmissionId: attempt.AttemptId.ToString(),
            Questions: questionItems);

        var aiResponse = await essayGradingAiClient.EvaluateSubmissionQuestionsAsync(requestPayload, cancellationToken);

        var resultDtos = new List<SingleQuestionAiEvaluationResultDto>();
        var now = DateTime.UtcNow;

        foreach (var qResult in aiResponse.Results)
        {
            if (!Guid.TryParse(qResult.Question_Id_Safe(qResult.QuestionId), out var qId))
            {
                continue;
            }

            var studentAnswer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == qId);
            var aiFeedbackJson = JsonSerializer.Serialize(qResult.StepEvaluations, JsonOptions);

            if (studentAnswer is null)
            {
                studentAnswer = new StudentAnswer
                {
                    AnswerId = Guid.NewGuid(),
                    AttemptId = attemptId,
                    QuestionId = qId,
                    AnswerText = string.Empty,
                    AiSuggestedScore = qResult.SuggestedScore,
                    AiFeedbackJson = aiFeedbackJson,
                    GradingStatus = GradingStatuses.AiSuggested,
                    CreatedAt = now
                };
                await assignmentRepository.AddStudentAnswerAsync(studentAnswer, cancellationToken);
            }
            else
            {
                studentAnswer.AiSuggestedScore = qResult.SuggestedScore;
                studentAnswer.AiFeedbackJson = aiFeedbackJson;
                studentAnswer.GradingStatus = GradingStatuses.AiSuggested;
                studentAnswer.UpdatedAt = now;
                assignmentRepository.UpdateStudentAnswer(studentAnswer);
            }

            resultDtos.Add(new SingleQuestionAiEvaluationResultDto(
                AttemptId: attemptId,
                QuestionId: qId,
                SuggestedScore: qResult.SuggestedScore,
                MaxPossibleScore: qResult.MaxPossibleScore,
                ReviewStatus: qResult.ReviewStatus,
                DetectedMethodName: null,
                StepEvaluations: qResult.StepEvaluations,
                TeacherReviewReasons: qResult.TeacherReviewReasons));
        }

        attempt.UpdatedAt = now;
        assignmentRepository.UpdateAttempt(attempt);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "AI full submission evaluated: AttemptId={AttemptId}, TotalQuestionsEvaluated={Count}",
            attemptId, resultDtos.Count);

        return new SubmissionAiEvaluationResultDto(attemptId, resultDtos.Count, resultDtos);
    }

    public async Task<BatchClassAiGradingResultDto> BatchGradeClassWithAiAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var assignment = await assignmentRepository.GetAssignmentByIdAsync(
            assignmentId,
            includeQuestions: true,
            asNoTracking: true,
            cancellationToken);

        if (assignment is null || assignment.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy bài thi.");
        }

        var classEntity = await classRepository.GetByIdAsync(assignment.ClassId, cancellationToken);
        if (classEntity is null || classEntity.TeacherId != teacher.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền chấm bài thi của lớp học này.");
        }

        var submittedAttempts = await assignmentRepository.GetAttemptsByAssignmentIdAsync(
            assignmentId,
            includeDetails: true,
            cancellationToken);

        // Filter attempts submitted/needs grading
        var targetAttempts = submittedAttempts
            .Where(at => at.Status is AttemptStatuses.Submitted or AttemptStatuses.InProgress)
            .ToList();

        var essayQuestions = assignment.Questions
            .Where(q => string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (targetAttempts.Count == 0 || essayQuestions.Count == 0)
        {
            return new BatchClassAiGradingResultDto(assignmentId, 0, 0);
        }

        var now = DateTime.UtcNow;
        var totalMessages = 0;

        foreach (var attempt in targetAttempts)
        {
            foreach (var essayQ in essayQuestions)
            {
                var studentAnswer = attempt.StudentAnswers?.FirstOrDefault(a => a.QuestionId == essayQ.QuestionId);
                var answerText = studentAnswer?.AnswerText ?? string.Empty;

                var queueMessage = new EssayGradingBatchQueueMessage(
                    SchemaVersion: 1,
                    MessageId: Guid.NewGuid(),
                    JobId: Guid.NewGuid(),
                    JobType: "ai.essay.grading",
                    SubmissionId: attempt.AttemptId.ToString(),
                    QuestionId: essayQ.QuestionId.ToString(),
                    Subject: assignment.Class?.Subject?.SubjectName ?? "Toán",
                    Grade: null,
                    MaxPossibleScore: essayQ.Score,
                    QuestionText: essayQ.Content,
                    StudentWork: new EssayGradingStudentWork(
                        SubmissionId: attempt.AttemptId.ToString(),
                        QuestionId: essayQ.QuestionId.ToString(),
                        OverallOcrConfidence: 1.0m,
                        Steps: [
                            new EssayGradingStudentWorkStep(
                                StepIndex: 1,
                                RawText: answerText,
                                LatexContent: answerText,
                                Confidence: 1.0m)
                        ]));

                var outboxMessage = new OutboxMessage
                {
                    Id = Guid.NewGuid(),
                    EventType = "EssayGradingRequested",
                    AggregateId = attempt.AttemptId.ToString(),
                    Payload = JsonSerializer.Serialize(queueMessage, JsonOptions),
                    Status = OutboxMessageStatus.Pending,
                    CreatedAt = now
                };

                await outboxRepository.AddAsync(outboxMessage, cancellationToken);
                totalMessages++;
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Batch class AI grading requested for AssignmentId={AssignmentId}, Submissions={SubmissionCount}, TotalEssayQueued={MessageCount}",
            assignmentId, targetAttempts.Count, totalMessages);

        return new BatchClassAiGradingResultDto(assignmentId, targetAttempts.Count, totalMessages);
    }

    public async Task<StudentSavedAnswerDto> ConfirmGradeAnswerAsync(
        Guid attemptId,
        Guid questionId,
        ConfirmGradeAnswerInput input,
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

        if (attempt is null || attempt.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy lượt làm bài của học sinh.");
        }

        var classEntity = await classRepository.GetByIdAsync(attempt.Assignment.ClassId, cancellationToken);
        if (classEntity is null || classEntity.TeacherId != teacher.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền chấm bài thi này.");
        }

        var question = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == questionId);
        if (question is null)
        {
            throw new NotFoundException("Câu hỏi không thuộc bài thi này.");
        }

        if (input.FinalScore < 0 || input.FinalScore > question.Score)
        {
            throw new BadRequestException($"Điểm không hợp lệ. Điểm phải từ 0 đến {question.Score}.", "INVALID_SCORE");
        }

        var answer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == questionId);
        var now = DateTime.UtcNow;

        if (answer is null)
        {
            answer = new StudentAnswer
            {
                AnswerId = Guid.NewGuid(),
                AttemptId = attemptId,
                QuestionId = questionId,
                AnswerText = string.Empty,
                Score = input.FinalScore,
                Feedback = input.FeedbackComment,
                GradingStatus = GradingStatuses.TeacherConfirmed,
                GradedBy = input.GradedBy ?? GradedByTypes.TeacherManual,
                CreatedAt = now
            };
            await assignmentRepository.AddStudentAnswerAsync(answer, cancellationToken);
        }
        else
        {
            answer.Score = input.FinalScore;
            answer.Feedback = input.FeedbackComment;
            answer.GradingStatus = GradingStatuses.TeacherConfirmed;
            answer.GradedBy = input.GradedBy ?? (answer.AiSuggestedScore == input.FinalScore ? GradedByTypes.AiAssistedApproved : GradedByTypes.AiOverridden);
            answer.UpdatedAt = now;
            assignmentRepository.UpdateStudentAnswer(answer);
        }

        attempt.UpdatedAt = now;
        assignmentRepository.UpdateAttempt(attempt);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Confirmed grade for AttemptId={AttemptId}, QuestionId={QuestionId}, FinalScore={Score}, GradedBy={GradedBy}",
            attemptId, questionId, input.FinalScore, answer.GradedBy);

        return new StudentSavedAnswerDto(
            QuestionId: questionId,
            SelectedOptionId: answer.SelectedOptionId,
            AnswerText: answer.AnswerText,
            Score: answer.Score,
            Feedback: answer.Feedback,
            AiSuggestedScore: answer.AiSuggestedScore,
            AiFeedbackJson: answer.AiFeedbackJson,
            GradingStatus: answer.GradingStatus,
            GradedBy: answer.GradedBy);
    }

    public async Task<StudentAttemptResultDto> FinalizeAttemptGradingAsync(
        Guid attemptId,
        CancellationToken cancellationToken = default)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser, userRepository, logger, cancellationToken);

        var attempt = await assignmentRepository.GetAttemptByIdAsync(
            attemptId,
            includeDetails: true,
            asNoTracking: false,
            cancellationToken);

        if (attempt is null || attempt.IsDeleted)
        {
            throw new NotFoundException("Không tìm thấy lượt làm bài của học sinh.");
        }

        var classEntity = await classRepository.GetByIdAsync(attempt.Assignment.ClassId, cancellationToken);
        if (classEntity is null || classEntity.TeacherId != teacher.TeacherId)
        {
            throw new ForbiddenException("Bạn không có quyền chấm bài thi này.");
        }

        var totalScore = attempt.StudentAnswers.Sum(a => a.Score ?? 0m);
        var now = DateTime.UtcNow;

        attempt.MarkAsGraded(totalScore, now);
        attempt.UpdatedAt = now;
        assignmentRepository.UpdateAttempt(attempt);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Teacher finalized attempt grading: AttemptId={AttemptId}, TotalScore={TotalScore}",
            attemptId, totalScore);

        return BuildResultDto(attempt);
    }
}

file static class Extensions
{
    public static string Question_Id_Safe(this SubmissionQuestionGradingResultItem _, string qId) => qId;
}
