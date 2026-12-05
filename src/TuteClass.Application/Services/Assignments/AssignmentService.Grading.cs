using FluentValidation;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Application.Services.Assignments.Models;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;
using TuteClass.Application.Services.AiCredits;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    private const string NoRubricWarning =
        "Câu hỏi này chưa có barem nên AI không chấm tự động. Vui lòng chấm thủ công.";

    private static string NoRubricBatchWarning(int count) =>
        $"{count} câu tự luận chưa có barem nên AI không chấm. Vui lòng chấm thủ công các câu này.";

    private static SingleQuestionAiEvaluationResultDto NoRubricResult(Guid attemptId, AssignmentQuestion question) =>
        new(
            AttemptId: attemptId,
            QuestionId: question.QuestionId,
            SuggestedScore: 0,
            MaxPossibleScore: question.Score,
            ReviewStatus: "NEEDS_TEACHER_REVIEW",
            DetectedMethodName: null,
            StepEvaluations: [],
            TeacherReviewReasons: [NoRubricWarning],
            WarningMessage: NoRubricWarning);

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

        var rubricPayload = BuildRubricOrEmpty(question, attempt.AssignmentId);
        if (rubricPayload.ReferenceMethod is null)
        {
            // No rubric: not an error. Skip AI (no credits used) and ask the teacher to grade manually.
            return NoRubricResult(attemptId, question);
        }

        var studentAnswer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == questionId);
        var answerText = await ResolveEssayGradingTextChargedAsync(studentAnswer, teacher.TeacherId, cancellationToken);

        var requestPayload = new SingleQuestionGradingRequest(
            SubmissionId: attempt.AttemptId.ToString(),
            QuestionId: question.QuestionId.ToString(),
            RawProblem: question.Content,
            MaxScore: question.Score,
            StudentAnswerText: answerText,
            StudentSteps: string.IsNullOrWhiteSpace(answerText) ? null : [answerText],
            ReferenceMethod: rubricPayload.ReferenceMethod);

        var aiResponse = await RunWithAiCreditsAsync(
            teacher.TeacherId, AiFeatures.EssayQuestionGrading, 1,
            ct => essayGradingAiClient.EvaluateSingleQuestionAsync(requestPayload, ct), cancellationToken);
        var result = aiResponse.Result;

        // Chuẩn hoá điểm gợi ý nếu AI trả về theo thang 10 hoặc vượt quá thang điểm thực tế của câu hỏi
        var suggestedScore = EssayStepMapping.Score(question.Score, result.SuggestedScore, result.StepEvaluations);

        // Lưu tạm kết quả gợi ý của AI vào StudentAnswer
        var aiFeedbackJson = JsonSerializer.Serialize(result with { SuggestedScore = suggestedScore }, JsonOptions);
        if (studentAnswer is null)
        {
            studentAnswer = new StudentAnswer
            {
                AnswerId = Guid.NewGuid(),
                AttemptId = attemptId,
                QuestionId = questionId,
                AnswerText = answerText,
                AiSuggestedScore = suggestedScore,
                AiFeedbackJson = aiFeedbackJson,
                GradingStatus = GradingStatuses.AiSuggested
            };
            await assignmentRepository.AddStudentAnswerAsync(studentAnswer, cancellationToken);
        }
        else
        {
            studentAnswer.AiSuggestedScore = suggestedScore;
            studentAnswer.AiFeedbackJson = aiFeedbackJson;
            if (EssayAnswerGuards.CanMarkAiSuggested(studentAnswer))
                studentAnswer.GradingStatus = GradingStatuses.AiSuggested;

            assignmentRepository.UpdateStudentAnswer(studentAnswer);
        }

        assignmentRepository.UpdateAttempt(attempt);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "AI single question evaluated: AttemptId={AttemptId}, QuestionId={QuestionId}, SuggestedScore={SuggestedScore}/{MaxScore}",
            attemptId, questionId, suggestedScore, question.Score);

        return new SingleQuestionAiEvaluationResultDto(
            AttemptId: attemptId,
            QuestionId: questionId,
            SuggestedScore: suggestedScore,
            MaxPossibleScore: question.Score,
            ReviewStatus: result.ReviewStatus,
            DetectedMethodName: result.DetectedMethodName,
            StepEvaluations: result.StepEvaluations,
            TeacherReviewReasons: result.TeacherReviewReasons,
            DetectedAlternativeMethod: result.DetectedAlternativeMethod,
            DetectedMethodId: result.DetectedMethodId,
            ReferenceId: result.ReferenceId,
            ReferenceVersion: result.ReferenceVersion,
            OverallFeedback: result.OverallFeedback,
            IsAutoGeneratedRubric: result.IsAutoGeneratedRubric,
            WarningMessage: result.WarningMessage);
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

        var questionItems = new List<SubmissionQuestionGradingItem>();
        var noRubricResults = new List<SingleQuestionAiEvaluationResultDto>();
        foreach (var q in essayQuestions)
        {
            var qRubric = BuildRubricOrEmpty(q, attempt.AssignmentId);
            if (qRubric.ReferenceMethod is null)
            {
                noRubricResults.Add(NoRubricResult(attemptId, q));
                continue;
            }

            var ans = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == q.QuestionId);
            var text = await ResolveEssayGradingTextChargedAsync(ans, teacher.TeacherId, cancellationToken);
            questionItems.Add(new SubmissionQuestionGradingItem(
                SubmissionId: attempt.AttemptId.ToString(),
                QuestionId: q.QuestionId.ToString(),
                RawProblem: q.Content,
                MaxScore: q.Score,
                StudentAnswerText: text,
                StudentSteps: string.IsNullOrWhiteSpace(text) ? null : [text],
                ReferenceMethod: qRubric.ReferenceMethod));
        }

        if (questionItems.Count == 0)
        {
            return new SubmissionAiEvaluationResultDto(attemptId, noRubricResults.Count, noRubricResults);
        }

        var requestPayload = new SubmissionQuestionsGradingRequest(
            SubmissionId: attempt.AttemptId.ToString(),
            Questions: questionItems);

        var aiResponse = await RunWithAiCreditsAsync(
            teacher.TeacherId, AiFeatures.EssayQuestionGrading, questionItems.Count,
            ct => essayGradingAiClient.EvaluateSubmissionQuestionsAsync(requestPayload, ct), cancellationToken);

        var resultDtos = new List<SingleQuestionAiEvaluationResultDto>(noRubricResults);
        var now = DateTime.UtcNow;

        foreach (var qResult in aiResponse.Results)
        {
            if (!Guid.TryParse(qResult.Question_Id_Safe(qResult.QuestionId), out var qId))
            {
                continue;
            }

            var question = essayQuestions.FirstOrDefault(q => q.QuestionId == qId);
            var maxScore = question?.Score ?? qResult.MaxPossibleScore;
            var suggestedScore = EssayStepMapping.Score(maxScore, qResult.SuggestedScore, qResult.StepEvaluations);

            var studentAnswer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == qId);
            var aiFeedbackJson = JsonSerializer.Serialize(qResult with { SuggestedScore = suggestedScore }, JsonOptions);

            if (studentAnswer is null)
            {
                studentAnswer = new StudentAnswer
                {
                    AnswerId = Guid.NewGuid(),
                    AttemptId = attemptId,
                    QuestionId = qId,
                    AnswerText = string.Empty,
                    AiSuggestedScore = suggestedScore,
                    AiFeedbackJson = aiFeedbackJson,
                    GradingStatus = GradingStatuses.AiSuggested
                };
                await assignmentRepository.AddStudentAnswerAsync(studentAnswer, cancellationToken);
            }
            else
            {
                studentAnswer.AiSuggestedScore = suggestedScore;
                studentAnswer.AiFeedbackJson = aiFeedbackJson;
                if (EssayAnswerGuards.CanMarkAiSuggested(studentAnswer))
                    studentAnswer.GradingStatus = GradingStatuses.AiSuggested;

                assignmentRepository.UpdateStudentAnswer(studentAnswer);
            }

            resultDtos.Add(new SingleQuestionAiEvaluationResultDto(
                AttemptId: attemptId,
                QuestionId: qId,
                SuggestedScore: suggestedScore,
                MaxPossibleScore: maxScore,
                ReviewStatus: qResult.ReviewStatus,
                DetectedMethodName: qResult.DetectedMethodName,
                StepEvaluations: qResult.StepEvaluations,
                TeacherReviewReasons: qResult.TeacherReviewReasons,
            DetectedAlternativeMethod: qResult.DetectedAlternativeMethod,
            DetectedMethodId: qResult.DetectedMethodId,
            ReferenceId: qResult.ReferenceId,
            ReferenceVersion: qResult.ReferenceVersion,
            OverallFeedback: qResult.OverallFeedback,
            IsAutoGeneratedRubric: qResult.IsAutoGeneratedRubric,
            WarningMessage: qResult.WarningMessage));
        }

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

        // Only submitted work is eligible, including previously graded attempts.
        var targetAttempts = submittedAttempts
            .Where(at => at.Status is AttemptStatuses.Submitted 
                or AttemptStatuses.Graded)
            .ToList();

        var essayQuestions = assignment.Questions
            .Where(q => !q.IsDeleted && string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Questions without a rubric are not an error: skip them and warn the teacher to grade manually.
        // A malformed rubric on one question must not break grading of the others: treat it as "no rubric".
        var rubricInputs = new Dictionary<Guid, EssayRubricInput.Payload>();
        foreach (var q in essayQuestions)
        {
            rubricInputs[q.QuestionId] = BuildRubricOrEmpty(q, assignmentId);
        }
        var skippedNoRubric = essayQuestions.Where(q => rubricInputs[q.QuestionId].ReferenceMethod is null).ToList();
        essayQuestions = essayQuestions.Except(skippedNoRubric).ToList();
        var skipWarning = skippedNoRubric.Count == 0 ? null : NoRubricBatchWarning(skippedNoRubric.Count);

        var trackingJobId = Guid.NewGuid();
        if (targetAttempts.Count == 0 || essayQuestions.Count == 0)
        {
            EssayBatchJobTracker.Register(trackingJobId, assignmentId, []);
            return new BatchClassAiGradingResultDto(assignmentId, 0, 0)
            {
                TrackingJobId = trackingJobId,
                SkippedQuestionCount = skippedNoRubric.Count,
                WarningMessage = skipWarning
            };
        }

        // Resolve every answer first (OCR for images). An empty or unreadable answer is that student's own
        // problem: skip just that question, keep grading everyone else, and report it afterwards.
        var resolvedAnswers = new Dictionary<(Guid AttemptId, Guid QuestionId), string>();
        var skippedUnreadable = new List<SkippedUnreadableAnswerDto>();
        using var ocrUsage = AiUsageScope.Begin();
        foreach (var attempt in targetAttempts)
        {
            foreach (var essayQ in essayQuestions)
            {
                var studentAnswer = attempt.StudentAnswers?.FirstOrDefault(a => a.QuestionId == essayQ.QuestionId);
                try
                {
                    resolvedAnswers[(attempt.AttemptId, essayQ.QuestionId)] =
                        await ResolveEssayGradingTextAsync(studentAnswer, cancellationToken);
                }
                catch (Exception ex) when (ex is BadRequestException or ServiceUnavailableException)
                {
                    logger.LogWarning(
                        "[BatchGrade] Skipping unreadable answer: AttemptId={AttemptId}, QuestionId={QuestionId}, Reason={Reason}",
                        attempt.AttemptId, essayQ.QuestionId, ex.Message);
                    skippedUnreadable.Add(new SkippedUnreadableAnswerDto(attempt.AttemptId, essayQ.QuestionId));
                }
            }
        }
        ocrUsage.Dispose();

        var gradableAttempts = targetAttempts
            .Where(at => essayQuestions.Any(q => resolvedAnswers.ContainsKey((at.AttemptId, q.QuestionId))))
            .ToList();
        var unreadableWarning = skippedUnreadable.Count == 0
            ? null
            : $"Bỏ qua {skippedUnreadable.Count} câu có bài làm trống hoặc chưa nhận diện được nội dung; cần chấm thủ công.";
        var combinedWarning = string.Join(" ", new[] { skipWarning, unreadableWarning }.Where(w => !string.IsNullOrEmpty(w)));
        if (combinedWarning.Length == 0) combinedWarning = null!;

        // Hold credits for every submission job up front: holds commit immediately, so they must not
        // interleave with the outbox rows added below. Each job settles from its own terminal event.
        await using var creditHolds = new AiCreditHoldGroup();
        var outboxIds = new Dictionary<Guid, Guid>();
        foreach (var attempt in gradableAttempts)
        {
            var outboxId = Guid.NewGuid();
            outboxIds[attempt.AttemptId] = outboxId;
            var gradableCount = essayQuestions.Count(q => resolvedAnswers.ContainsKey((attempt.AttemptId, q.QuestionId)));
            creditHolds.Add(await HoldAiCreditsAsync(
                teacher.TeacherId, AiFeatures.EssayGrading, gradableCount, outboxId, cancellationToken));
        }

        var now = DateTime.UtcNow;
        var totalMessages = 0;
        var totalEssayQuestionsQueued = 0;

        var expected = new Dictionary<Guid, HashSet<Guid>>();
        var childJobs = new Dictionary<Guid, Guid>();
        foreach (var attempt in gradableAttempts)
        {
            var questionItems = new List<SubmissionEssayGradingQuestionItem>();

            foreach (var essayQ in essayQuestions)
            {
                if (!resolvedAnswers.TryGetValue((attempt.AttemptId, essayQ.QuestionId), out var answerText)) continue;
                var steps = new List<EssayGradingStudentWorkStep>
                {
                    new(1, answerText, answerText, 1.0m)
                };

                var rubricInput = rubricInputs[essayQ.QuestionId];

                questionItems.Add(new SubmissionEssayGradingQuestionItem(
                    QuestionId: essayQ.QuestionId.ToString(),
                    MaxPossibleScore: essayQ.Score,
                    QuestionText: essayQ.Content,
                    StudentWork: new EssayGradingStudentWork(
                        SubmissionId: attempt.AttemptId.ToString(),
                        QuestionId: essayQ.QuestionId.ToString(),
                        OverallOcrConfidence: 1.0m,
                        Steps: steps),
                    Rubric: rubricInput.Rubric,
                    ReferenceMethod: rubricInput.ReferenceMethod));
            }

            if (questionItems.Count == 0)
            {
                continue;
            }

            var queueMessage = new SubmissionEssayGradingQueueMessage(
                SchemaVersion: 1,
                MessageId: Guid.NewGuid(),
                JobId: Guid.NewGuid(),
                JobType: EssayGradingAiContract.JobType,
                AssignmentId: assignmentId,
                SubmissionId: attempt.AttemptId.ToString(),
                Subject: assignment.Class?.Subject?.SubjectName ?? "Toán",
                Grade: null,
                Questions: questionItems);

            var outboxMessage = new OutboxMessage
            {
                Id = outboxIds[attempt.AttemptId],
                EventType = "EssayGradingRequested",
                AggregateId = attempt.AttemptId.ToString(),
                Payload = EssayGradingAiContract.Serialize(queueMessage),
                Status = OutboxMessageStatus.Pending,
                CreatedAt = now
            };

            logger.LogInformation("[BatchGrade] Dispatching submission QueueMessage: {Payload}", outboxMessage.Payload);

            await outboxRepository.AddAsync(outboxMessage, cancellationToken);
            childJobs[queueMessage.JobId] = attempt.AttemptId;
            expected[attempt.AttemptId] = questionItems.Select(q => Guid.Parse(q.QuestionId)).ToHashSet();
            totalMessages++;
            totalEssayQuestionsQueued += questionItems.Count;
        }

        EssayBatchJobTracker.Register(trackingJobId, assignmentId, expected, childJobs);
        try { await unitOfWork.SaveChangesAsync(cancellationToken); }
        catch
        {
            foreach (var attemptId in expected.Keys) EssayBatchJobTracker.Record(trackingJobId, attemptId, [], failed: true);
            throw;
        }

        creditHolds.KeepAll();
        await ChargeCapturedAiUsageAsync(teacher.TeacherId, AiFeatures.EssayOcr, ocrUsage);

        logger.LogInformation(
            "Batch class AI grading requested for AssignmentId={AssignmentId}, Submissions={SubmissionCount}, Messages={MessageCount}, TotalEssayQueued={EssayQuestionCount}",
            assignmentId, targetAttempts.Count, totalMessages, totalEssayQuestionsQueued);

        return new BatchClassAiGradingResultDto(assignmentId, totalMessages, totalEssayQuestionsQueued)
        {
            TrackingJobId = trackingJobId,
            SkippedQuestionCount = skippedNoRubric.Count,
            SkippedUnreadableAnswers = skippedUnreadable,
            WarningMessage = combinedWarning
        };
    }

    /// <summary>A malformed rubric on one question must not abort grading of the others: treat it as "no rubric".</summary>
    private EssayRubricInput.Payload BuildRubricOrEmpty(AssignmentQuestion question, Guid assignmentId)
    {
        try { return EssayRubricInput.Build(question.Rubric, assignmentId, question.QuestionId); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Rubric of question {QuestionId} is unusable; treating it as missing", question.QuestionId);
            return EssayRubricInput.Build(null, assignmentId, question.QuestionId);
        }
    }

    public async Task<StudentSavedAnswerDto> ConfirmGradeAnswerAsync(
        Guid attemptId,
        Guid questionId,
        ConfirmGradeAnswerInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (confirmGradeAnswerInputValidator ?? new ConfirmGradeAnswerValidator()).ValidateAndThrowAppAsync(input, cancellationToken);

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

        var question = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == questionId && !q.IsDeleted);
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
                GradedBy = input.GradedBy ?? GradedByTypes.TeacherManual
            };
            if (McqErrorCauseWriter.IsMcq(question))
                answer.AiFeedbackJson = McqErrorCauseWriter.EnsureWrongAnswerUnknownCause(question, answer);
            await assignmentRepository.AddStudentAnswerAsync(answer, cancellationToken);
        }
        else
        {
            answer.Score = input.FinalScore;
            answer.Feedback = input.FeedbackComment;
            answer.GradingStatus = GradingStatuses.TeacherConfirmed;
            // No AI score on record means the teacher graded by hand; only compare when AI actually scored.
            answer.GradedBy = input.GradedBy ?? (answer.AiSuggestedScore is null
                ? GradedByTypes.TeacherManual
                : answer.AiSuggestedScore == input.FinalScore ? GradedByTypes.AiAssistedApproved : GradedByTypes.AiOverridden);

            if (McqErrorCauseWriter.IsMcq(question))
            {
                answer.AiFeedbackJson = McqErrorCauseWriter.EnsureWrongAnswerUnknownCause(question, answer);
            }
            else
            {
                var merged = EssayErrorClassificationMerge.Merge(answer.AiFeedbackJson, input.AiFeedbackJson);
                answer.AiFeedbackJson = EssayErrorClassificationStamp.StampIfRequested(
                    merged,
                    input.ConfirmErrorClassifications);
                answer.AiFeedbackJson = EssayErrorClassificationMerge.RefreshLegacyTeacherVerifiedFlags(
                    answer.AiFeedbackJson);
            }

            assignmentRepository.UpdateStudentAnswer(answer);
        }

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

        if (attempt.Assignment.Questions.Where(q => !q.IsDeleted && q.QuestionType == "ESSAY")
            .Any(q => !attempt.StudentAnswers.Any(a => a.QuestionId == q.QuestionId && a.Score.HasValue
                && a.GradingStatus == GradingStatuses.TeacherConfirmed)))
            throw new BadRequestException("Confirm all essay grades before finalizing.");

        foreach (var question in attempt.Assignment.Questions.Where(q => !q.IsDeleted && McqErrorCauseWriter.IsMcq(q)))
        {
            var mcqAnswer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == question.QuestionId);
            if (mcqAnswer is null)
                continue;
            var written = McqErrorCauseWriter.EnsureWrongAnswerUnknownCause(question, mcqAnswer);
            if (!string.Equals(written, mcqAnswer.AiFeedbackJson, StringComparison.Ordinal))
            {
                mcqAnswer.AiFeedbackJson = written;
                assignmentRepository.UpdateStudentAnswer(mcqAnswer);
            }
        }

        var liveQuestionIds = attempt.Assignment.Questions.Where(q => !q.IsDeleted).Select(q => q.QuestionId).ToHashSet();
        var totalScore = attempt.StudentAnswers.Where(a => !a.IsDeleted && liveQuestionIds.Contains(a.QuestionId)).Sum(a => a.Score ?? 0m);
        var now = DateTime.UtcNow;

        attempt.CompleteGrading(totalScore);

        assignmentRepository.UpdateAttempt(attempt);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Teacher finalized attempt grading: AttemptId={AttemptId}, TotalScore={TotalScore}",
            attemptId, totalScore);

        await NotifyGradingCompletedSafelyAsync(attempt.AssignmentId, cancellationToken);
        return BuildResultDto(attempt);
    }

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

        var importJob = await examImportJobRepository.GetByAssignmentIdAsync(FigureSourceId(assignment), cancellationToken);
        var questions = assignment.Questions.OrderBy(question => question.OrderIndex).ToList();
        var questionDtos = questions.Select(MapTeacherGradingQuestion).ToList();
        if (stemVisualService is not null)
        {
            for (var index = 0; index < questions.Count; index++)
            {
                try
                {
                    questionDtos[index] = questionDtos[index] with
                    {
                        Visual = await stemVisualService.GetPublishedAsync(questions[index], cancellationToken)
                    };
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogWarning(exception,
                        "Could not load published stem visual for grading. QuestionId={QuestionId}", questions[index].QuestionId);
                }
            }
        }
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
        await (saveTeacherAttemptGradesInputValidator ?? new SaveTeacherAttemptGradesValidator()).ValidateAndThrowAppAsync(input, cancellationToken);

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
                    QuestionId = grade.QuestionId
                };
                await assignmentRepository.AddStudentAnswerAsync(answer, cancellationToken);
                attempt.StudentAnswers.Add(answer);
            }

            answer.Score = roundedScore;
            if (grade.Comment is not null)
            {
                answer.Feedback = string.IsNullOrWhiteSpace(grade.Comment) ? null : grade.Comment.Trim();
            }

            if (grade.AiSuggestedScore.HasValue) answer.AiSuggestedScore = grade.AiSuggestedScore.Value;
            if (!string.IsNullOrWhiteSpace(grade.AiFeedbackJson)) answer.AiFeedbackJson = grade.AiFeedbackJson;
            if (!string.IsNullOrWhiteSpace(grade.GradingStatus)) answer.GradingStatus = grade.GradingStatus;
            if (!string.IsNullOrWhiteSpace(grade.GradedBy)) answer.GradedBy = grade.GradedBy;

            assignmentRepository.UpdateStudentAnswer(answer);
        }

        if (input.GeneralComment is not null)
        {
            attempt.TeacherFeedback = string.IsNullOrWhiteSpace(input.GeneralComment)
                ? null
                : input.GeneralComment.Trim();
        }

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

        if (attempt.Status == AttemptStatuses.Graded)
        {
            await NotifyGradingCompletedSafelyAsync(attempt.AssignmentId, cancellationToken);
        }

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
            CorrectOptionLabel: options.FirstOrDefault(option => option.IsCorrect)?.Label,
            HasRubric: HasUsableRubric(question));
    }

    private static bool HasUsableRubric(AssignmentQuestion question)
    {
        try { return EssayRubricInput.Build(question.Rubric, question.AssignmentId, question.QuestionId).ReferenceMethod is not null; }
        catch (ServiceUnavailableException) { return false; }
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
                    Attachments: MapTeacherGradingAttachments(files),
                    AiSuggestedScore: answer?.AiSuggestedScore,
                    AiFeedbackJson: answer?.AiFeedbackJson,
                    GradingStatus: answer?.GradingStatus,
                    GradedBy: answer?.GradedBy);
            }).ToList(),
            FinalScore: summary.FinalScore,
            Subtotal: summary.Subtotal,
            McqEarned: summary.McqEarned,
            McqMax: summary.McqMax,
            EssayEarned: summary.EssayEarned,
            EssayMax: summary.EssayMax,
            PendingEssayCount: summary.PendingEssayCount,
            Version: attempt.ConcurrencyToken,
            GradesPublishedAt: attempt.GradesPublishedAt,
            ViolationCount: attempt.ViolationCount);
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

    private static decimal NormalizeAiScore(decimal aiSuggestedScore, decimal aiMaxScore, decimal questionScore)
    {
        if (questionScore <= 0) return 0m;

        // Nếu AI trả về điểm lớn hơn thang điểm của câu hỏi (thường do AI trả theo thang 10 hoặc thang mặc định khác)
        if (aiSuggestedScore > questionScore)
        {
            var baseMax = aiMaxScore > 0 ? aiMaxScore : 10.0m;
            var ratio = Math.Clamp(aiSuggestedScore / baseMax, 0m, 1.0m);
            return Math.Round(ratio * questionScore, 2);
        }

        return Math.Clamp(Math.Round(aiSuggestedScore, 2), 0m, questionScore);
    }

    private Task<string> ResolveEssayGradingTextAsync(StudentAnswer? answer, CancellationToken cancellationToken) =>
        EssayAnswerInput.ResolveAsync(answer, essayGradingAiClient, objectStorageService,
            storageOptions.Value.BucketName, cancellationToken);
}

file static class Extensions
{
    public static string Question_Id_Safe(this SubmissionQuestionGradingResultItem _, string qId) => qId;
}
