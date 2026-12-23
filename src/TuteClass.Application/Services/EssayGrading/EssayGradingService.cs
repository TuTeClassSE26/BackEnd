using FluentValidation;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.EssayGrading.Validators;
using TuteClass.Application.Services.Assignments;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.Services.EssayGrading.Models;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;
using TuteClass.Application.Services.AiCredits;

namespace TuteClass.Application.Services.EssayGrading;

public sealed partial class EssayGradingService(
    IAssignmentRepository assignmentRepository,
    IExamImportJobRepository examImportJobRepository,
    IOutboxRepository outboxRepository,
    IUnitOfWork unitOfWork,
    IEssayGradingAiClient essayGradingAiClient,
    IObjectStorageService objectStorageService,
    ILogger<EssayGradingService> logger,
    ICurrentUser currentUser,
    IUserRepository userRepository,
    IAssignmentService assignmentService,
    IClassRepository classRepository,
    Microsoft.Extensions.Options.IOptions<TuteClass.Application.Services.Assignments.Models.ObjectStorageOptions>? referenceStorageOptions = null,
    IValidator<GenerateRubricInput>? generateRubricInputValidator = null,
    IValidator<SaveRubricInput>? saveRubricInputValidator = null,
    IValidator<ConfirmRubricInput>? confirmRubricInputValidator = null,
    IValidator<EvaluateSingleQuestionInput>? evaluateSingleQuestionInputValidator = null,
    IValidator<GradeSubmissionInput>? gradeSubmissionInputValidator = null,
    IValidator<StartBatchGradeJobInput>? startBatchGradeJobInputValidator = null,
    IValidator<StudentSubmissionInput>? studentSubmissionInputValidator = null,
    IValidator<OcrProcessInput>? ocrProcessInputValidator = null,
    IValidator<PublishGradesInput>? publishGradesInputValidator = null,
    IValidator<BatchRubricGenerateInput>? batchRubricGenerateInputValidator = null,
    IValidator<UpdateTeacherReferenceInput>? updateTeacherReferenceInputValidator = null,
    IValidator<ApproveTeacherReferenceInput>? approveTeacherReferenceInputValidator = null,
    IValidator<ReferenceVersionInput>? referenceVersionInputValidator = null,
    TuteClass.Application.Services.AiCredits.IAiCreditService? aiCredits = null,
    IProcessedEventRepository? processedEventRepository = null) : IEssayGradingService
{

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public Task<RubricDto> GenerateRubricAsync(GenerateRubricInput input, CancellationToken cancellationToken = default)
        => RunChargedAsync(AiFeatures.RubricGenerate, 0, ct => GenerateRubricCoreAsync(input, ct), cancellationToken);

    private async Task<RubricDto> GenerateRubricCoreAsync(GenerateRubricInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (generateRubricInputValidator ?? new GenerateRubricValidator()).ValidateAndThrowAppAsync(input, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        string? storedSolution = null;
        Assignment? referenceAssignment = null;
        AssignmentQuestion? referenceQuestion = null;
        if (input.AssignmentId.HasValue && input.AssignmentId != Guid.Empty)
        {
            referenceAssignment = await assignmentRepository.GetAssignmentByIdAsync(input.AssignmentId.Value, true, true, cancellationToken)
                ?? throw new NotFoundException("Assignment not found.");
            await RequireOwnedAssignmentAsync(referenceAssignment, cancellationToken);
            var activeQuestions = referenceAssignment.Questions.Where(q => !q.IsDeleted).ToList();
            if (input.QuestionId.HasValue || activeQuestions.Count == 1)
            {
                var question = input.QuestionId.HasValue ? activeQuestions.FirstOrDefault(q => q.QuestionId == input.QuestionId)
                    : activeQuestions[0];
                referenceQuestion = question
                    ?? throw new BadRequestException("QuestionId must belong to the assignment.");
                storedSolution = ApprovedReferenceSolution(referenceQuestion.TeacherReferenceJson);
            }
            else if (activeQuestions.Any(q => q.TeacherReferenceJson is not null))
                throw new BadRequestException("QuestionId is required to use the approved teacher reference.");
        }
        logger.LogInformation(
            "[GenerateRubric] START — QuestionContent(len={ContentLen}), MaxScore={MaxScore}, " +
            "GradeLevel={Grade}, Chapter={Chapter}, Lesson={Lesson}",
            input.QuestionContent?.Length ?? 0, input.MaxScore,
            input.SessionInfo?.GradeLevel ?? "N/A",
            input.SessionInfo?.ChapterTitle ?? "N/A",
            input.SessionInfo?.LessonTitle ?? "N/A");

        var maxScore = input.MaxScore > 0 ? input.MaxScore : 10.0m;
        IReadOnlyList<RubricStepDto> steps;
        IReadOnlyList<RubricMethodDto>? methods = null;
        IReadOnlyList<string>? reviewWarnings = null;
        string? coreConcept = null;
        string? finalAnswer = null;
        IReadOnlyList<string>? strategySteps = null;
        IReadOnlyList<string>? commonPitfalls = null;

        try
        {
            // Sanitize SessionInfo for the AI service: non-null subject; gradeLevel stays null when the class names no school grade.
            var resolvedSubject = ResolveBatchSubject(
                input.SessionInfo?.Subject,
                referenceAssignment?.Class?.Subject?.SubjectName);
            var parsedGrade = ResolveBatchGrade(
                input.SessionInfo?.GradeLevel,
                referenceAssignment?.Class?.GradeLevel);

            var safeSessionInfo = new
            {
                subject = resolvedSubject,
                gradeLevel = parsedGrade,
                grade_level = parsedGrade,
                className = input.SessionInfo?.ClassName ?? referenceAssignment?.Class?.ClassName ?? (parsedGrade is int g ? $"Lớp {g}" : null),
                chapterTitle = input.SessionInfo?.ChapterTitle ?? referenceAssignment?.Title ?? resolvedSubject,
                lessonTitle = input.SessionInfo?.LessonTitle ?? "Bài tập tự luận",
                learningObjectives = input.SessionInfo?.LearningObjectives ?? ""
            };

            // Call AI Service (FastAPI / RAG) directly
            var ownerTeacherId = await RagOwnerTeacherIdAsync(cancellationToken);
            var aiRequest = new GenerateRubricAiRequest(
                QuestionContent: input.QuestionContent ?? string.Empty,
                MaxScore: maxScore,
                SessionInfo: safeSessionInfo,
                TeacherFeedback: input.TeacherFeedback,
                CurrentRubric: input.CurrentRubric,
                RawSolution: referenceQuestion?.TeacherReferenceJson is not null ? storedSolution : input.RawSolution,
                ExistingSolutionKey: referenceQuestion?.TeacherReferenceJson is not null ? null : input.ExistingSolutionKey,
                QuestionId: (input.QuestionId ?? referenceQuestion?.QuestionId)?.ToString(),
                OwnerTeacherId: ownerTeacherId,
                TotalScore: AssignmentTotalScore(referenceAssignment?.Questions.Where(q => !q.IsDeleted).Select(q => q.Score)));

            var aiResponse = await essayGradingAiClient.GenerateRubricAsync(aiRequest, cancellationToken);
            
            // Extract methods (prefer non-empty methods list if provided, fallback to single solutionMethod)
            var rawMethods = aiResponse.Methods is { Count: > 0 }
                ? aiResponse.Methods
                : (aiResponse.SolutionMethod != null ? [aiResponse.SolutionMethod] : Array.Empty<SolutionMethodAiDto>());
            var mappedMethods = new List<RubricMethodDto>();

            foreach (var m in rawMethods)
            {
                if (m.Checkpoints != null && m.Checkpoints.Count > 0)
                {
                    var methodSteps = RubricCheckpointMapper.ToSteps(m.Checkpoints, maxScore);
                    mappedMethods.Add(new RubricMethodDto(
                        MethodId: m.MethodId ?? $"M{mappedMethods.Count + 1:D2}",
                        MethodName: m.MethodName ?? (m.IsPrimary ? "Cách 1: Phương pháp chuẩn" : $"Cách {mappedMethods.Count + 1}"),
                        IsPrimary: m.IsPrimary,
                        Steps: methodSteps));
                }
            }

            var primaryMethod = mappedMethods.FirstOrDefault(m => m.IsPrimary) ?? mappedMethods.FirstOrDefault();

            if (primaryMethod != null && primaryMethod.Steps.Count > 0)
            {
                steps = primaryMethod.Steps;
                methods = mappedMethods;
                coreConcept = aiResponse.CoreConcept;
                finalAnswer = aiResponse.FinalAnswer;
                strategySteps = aiResponse.StrategySteps;
                commonPitfalls = CommonPitfallRules.Clean(aiResponse.CommonPitfalls);
                reviewWarnings = CommonPitfallRules.CleanReviewWarnings(aiResponse.ReviewWarnings);

                logger.LogInformation("[GenerateRubric] Successfully generated {Count} steps ({MethodCount} methods) with Last-step Correction, TotalScore={Total}",
                    steps.Count, mappedMethods.Count, steps.Sum(s => s.MaxScore));
            }
            else
            {
                logger.LogWarning("[GenerateRubric] AI service returned empty checkpoints");
                throw new ServiceUnavailableException("AI Service không trả về dữ liệu Barem cho câu hỏi này.");
            }
        }
        catch (Exception ex) when (ex is not ServiceUnavailableException and not BadRequestException and not OperationCanceledException)
        {
            logger.LogError(ex, "[GenerateRubric] Failed to call AI service for rubric generation");
            throw new ServiceUnavailableException("Không thể kết nối đến AI Service để sinh Barem tự động.");
        }

        logger.LogDebug("[GenerateRubric] Final rubric produced {StepCount} steps. " +
            "Step scores: [{StepScores}]",
            steps.Count,
            string.Join(", ", steps.Select(s => $"Step{s.StepNumber}={s.MaxScore}")));

        if (referenceQuestion is not null)
        {
            var latest = await RequireReferenceQuestionAsync(input.AssignmentId!.Value, referenceQuestion.QuestionId, cancellationToken);
            if (latest.TeacherReferenceJson != referenceQuestion.TeacherReferenceJson)
                throw new ConflictException("Teacher reference changed during rubric generation. Generate again with the current version.");
        }
        var targetAssignmentId = input.AssignmentId ?? Guid.Empty;
        var rubricId = Guid.NewGuid();
        var rubric = new RubricDto(
            RubricId: rubricId,
            AssignmentId: targetAssignmentId,
            QuestionId: input.QuestionId ?? referenceQuestion?.QuestionId,
            IsOfficial: false, // Default: AI-suggested draft
            SessionInfo: input.SessionInfo,
            Steps: steps,
            TotalScore: steps.Sum(s => s.MaxScore),
            UpdatedAt: DateTime.UtcNow,
            CoreConcept: coreConcept,
            FinalAnswer: finalAnswer,
            StrategySteps: strategySteps,
            CommonPitfalls: commonPitfalls,
            Methods: methods,
            ReviewWarnings: reviewWarnings);

        logger.LogInformation(
            "[GenerateRubric] DONE — RubricId={RubricId}, StepCount={StepCount}, TotalScore={TotalScore}, IsOfficial={IsOfficial}",
            rubricId, steps.Count, rubric.TotalScore, rubric.IsOfficial);

        return rubric;
    }

    public async Task<RubricDto> SaveRubricAsync(SaveRubricInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (saveRubricInputValidator ?? new SaveRubricValidator()).ValidateAndThrowAppAsync(input, cancellationToken);

        logger.LogInformation(
            "[SaveRubric] START — AssignmentId={AssignmentId}, RubricId={RubricId}, " +
            "IsOfficial={IsOfficial}, StepCount={StepCount}",
            input.AssignmentId, input.RubricId, input.IsOfficial, input.Steps.Count);

        var assignment = await assignmentRepository.GetAssignmentByIdAsync(
            input.AssignmentId,
            includeQuestions: true,
            asNoTracking: false,
            cancellationToken);

        if (assignment is null)
        {
            logger.LogWarning("[SaveRubric] FAIL — Assignment {AssignmentId} NOT FOUND", input.AssignmentId);
            throw new NotFoundException($"Bài tập với ID '{input.AssignmentId}' không tồn tại trong hệ thống.");
        }

        await RequireOwnedAssignmentAsync(assignment, cancellationToken);
        var activeQuestions = assignment.Questions.Where(q => !q.IsDeleted).ToList();
        var question = input.QuestionId.HasValue
            ? activeQuestions.FirstOrDefault(q => q.QuestionId == input.QuestionId)
            : activeQuestions.Count == 1 ? activeQuestions[0] : null;
        if (question is null)
            throw new BadRequestException("QuestionId phải thuộc bài tập và được chỉ định khi có nhiều câu hỏi.");
        if (!string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
            throw new BadRequestException("Rubric chỉ áp dụng cho câu hỏi tự luận.");
        ValidateSteps(input.Steps, question.Score);
        foreach (var method in input.Methods ?? []) ValidateSteps(method.Steps, question.Score);
        var existing = string.IsNullOrWhiteSpace(question.Rubric) ? null : ParseRubric(question.Rubric);
        // A stored rubric whose id is empty (blank skeleton, or one written before ids were enforced)
        // has no identity to update, so it is replaced and given a real id instead of conflicting.
        var existingHasId = existing is not null && existing.RubricId != Guid.Empty;
        var inputHasId = input.RubricId.HasValue && input.RubricId.Value != Guid.Empty;
        if (inputHasId && (!existingHasId || existing!.RubricId != input.RubricId))
            throw new NotFoundException("Rubric cập nhật không tồn tại trên câu hỏi này.");
        if (!inputHasId && existingHasId)
            throw new ConflictException("Câu hỏi đã có rubric. Hãy cập nhật rubric hiện có.");
        var rubricId = existingHasId ? existing!.RubricId : Guid.NewGuid();

        var methods = NormalizeMethods(input.Methods);
        var finalAnswerSource = string.Equals(input.FinalAnswerSource, "TEACHER", StringComparison.OrdinalIgnoreCase) ? "TEACHER"
            : string.Equals(input.FinalAnswerSource, "AI", StringComparison.OrdinalIgnoreCase) ? "AI"
            : null;
        var totalScore = input.Steps.Sum(s => s.MaxScore);
        var commonPitfalls = CommonPitfallRules.Clean(input.CommonPitfalls);
        // Saving an official rubric unchanged (repeated save, re-sending it to get an id) keeps it official.
        // A real change makes it a draft again: it must be confirmed (and re-ingested) to become official.
        var keepOfficial = existing is { IsOfficial: true }
            && SameRubricContent(existing, input.Steps, methods, input.CoreConcept, input.FinalAnswer,
                input.StrategySteps, commonPitfalls, finalAnswerSource, input.SolutionMethodName);
        if (existing is { IsOfficial: true } && !keepOfficial)
            logger.LogWarning("[SaveRubric] Official rubric {RubricId} edited; it is a draft until confirmed again", rubricId);
        var rubric = new RubricDto(
            RubricId: rubricId,
            AssignmentId: input.AssignmentId,
            QuestionId: question.QuestionId,
            IsOfficial: keepOfficial,
            SessionInfo: input.SessionInfo,
            Steps: input.Steps,
            TotalScore: totalScore,
            UpdatedAt: DateTime.UtcNow,
            CoreConcept: input.CoreConcept,
            FinalAnswer: input.FinalAnswer,
            StrategySteps: input.StrategySteps,
            CommonPitfalls: commonPitfalls,
            Methods: methods,
            FinalAnswerSource: finalAnswerSource,
            SolutionMethodName: input.SolutionMethodName,
            // The AI's doubts about a draft stay until the teacher confirms the rubric; a save that
            // does not send them (older clients) keeps the stored ones.
            ReviewWarnings: input.ReviewWarnings is not null
                ? CommonPitfallRules.CleanReviewWarnings(input.ReviewWarnings)
                : existing?.ReviewWarnings);

        question.Rubric = JsonSerializer.Serialize(rubric, JsonOptions);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "[SaveRubric] DONE — RubricId={RubricId}, AssignmentId={AssignmentId}, " +
            "IsOfficial={IsOfficial}, TotalScore={TotalScore}",
            rubricId, input.AssignmentId, input.IsOfficial, totalScore);

        return rubric;
    }

    /// <summary>Whether a save carries exactly the stored rubric's grading content.</summary>
    private static bool SameRubricContent(RubricDto existing, IReadOnlyList<RubricStepDto> steps,
        IReadOnlyList<RubricMethodDto>? methods, string? coreConcept, string? finalAnswer,
        IReadOnlyList<string>? strategySteps, IReadOnlyList<string>? commonPitfalls,
        string? finalAnswerSource, string? solutionMethodName)
    {
        static string Canonical(object value) => JsonSerializer.Serialize(value, JsonOptions);
        return Canonical(existing.Steps) == Canonical(steps)
            && Canonical(existing.Methods ?? []) == Canonical(methods ?? [])
            && (existing.CoreConcept ?? "") == (coreConcept ?? "")
            && (existing.FinalAnswer ?? "") == (finalAnswer ?? "")
            && Canonical(existing.StrategySteps ?? []) == Canonical(strategySteps ?? [])
            && Canonical(existing.CommonPitfalls ?? []) == Canonical(commonPitfalls ?? [])
            && (existing.FinalAnswerSource ?? "") == (finalAnswerSource ?? "")
            && (existing.SolutionMethodName ?? "") == (solutionMethodName ?? "");
    }

    public async Task<RubricDto?> GetRubricAsync(Guid assignmentId, Guid? questionId = null, CancellationToken cancellationToken = default)
    {
        logger.LogDebug("[GetRubric] START — AssignmentId={AssignmentId}, QuestionId={QuestionId}",
            assignmentId, questionId);

        var assignment = await assignmentRepository.GetAssignmentByIdAsync(
            assignmentId,
            includeQuestions: true,
            asNoTracking: true,
            cancellationToken);

        if (assignment is null)
        {
            return null;
        }

        await RequireOwnedAssignmentAsync(assignment, cancellationToken);
        string? rawRubricJson = null;
        if (questionId.HasValue && questionId.Value != Guid.Empty && assignment.Questions != null)
        {
            var question = assignment.Questions.FirstOrDefault(q => q.QuestionId == questionId.Value && !q.IsDeleted);
            if (question != null && !string.IsNullOrWhiteSpace(question.Rubric))
            {
                rawRubricJson = question.Rubric;
            }
        }
        else if (assignment.Questions != null)
        {
            var active = assignment.Questions.Where(q => !q.IsDeleted).ToList();
            if (active.Count == 1) rawRubricJson = active[0].Rubric;
        }

        if (string.IsNullOrWhiteSpace(rawRubricJson))
        {
            logger.LogDebug("[GetRubric] No rubric found for AssignmentId={AssignmentId}, QuestionId={QuestionId}",
                assignmentId, questionId);
            return null;
        }

        return ParseRubric(rawRubricJson);
    }

    public Task<ConfirmRubricResultDto> ConfirmAndRegradeAsync(ConfirmRubricInput input, CancellationToken cancellationToken = default)
        => RunChargedAsync(AiFeatures.OfficialRubricIngest, 0, ct => ConfirmAndRegradeCoreAsync(input, ct), cancellationToken);

    private async Task<ConfirmRubricResultDto> ConfirmAndRegradeCoreAsync(ConfirmRubricInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (confirmRubricInputValidator ?? new ConfirmRubricValidator()).ValidateAndThrowAppAsync(input, cancellationToken);

        // Find assignment containing this rubric or match directly
        var assignment = await FindAssignmentByRubricIdAsync(input.RubricId, cancellationToken);
        if (assignment is null)
        {
            throw new NotFoundException($"Rubric with ID '{input.RubricId}' was not found in any assignment.");
        }

        await RequireOwnedAssignmentAsync(assignment, cancellationToken);
        AssignmentQuestion? targetQuestion = null;
        RubricDto? existingRubric = null;

        if (assignment.Questions != null)
        {
            // A deleted question keeps its rubric JSON: it must never be confirmed (nor sent to RAG).
            foreach (var q in assignment.Questions.Where(q => !q.IsDeleted))
            {
                if (!string.IsNullOrWhiteSpace(q.Rubric))
                {
                    try
                    {
                        var r = JsonSerializer.Deserialize<RubricDto>(q.Rubric, JsonOptions);
                        if (r != null && r.RubricId == input.RubricId)
                        {
                            existingRubric = r;
                            targetQuestion = q;
                            break;
                        }
                    }
                    catch
                    {
                        // ignore unparseable rubric
                    }
                }
            }
        }

        if (existingRubric is null || targetQuestion is null)
        {
            throw new InvalidOperationException("Assignment question does not have a valid rubric.");
        }

        var updatedRubric = existingRubric with
        {
            IsOfficial = true,
            ReviewWarnings = null, // confirmed by the teacher: the AI's draft doubts are settled
            UpdatedAt = DateTime.UtcNow
        };

        // RAG retrieval filters on exact Subject + Grade, so index the official rubric under the
        // same subject/grade that rubric generation resolves for this class (see GenerateRubricAsync).
        var ingestSubject = ResolveBatchSubject(
            updatedRubric.SessionInfo?.Subject,
            assignment.Class?.Subject?.SubjectName);
        var ingestGrade = ResolveBatchGrade(
            updatedRubric.SessionInfo?.GradeLevel,
            assignment.Class?.GradeLevel);
        var chapterTitle = updatedRubric.SessionInfo?.ChapterTitle?.Trim();
        var lessonTitle = updatedRubric.SessionInfo?.LessonTitle?.Trim();

        var ingested = await essayGradingAiClient.IngestOfficialRubricAsync(
            new IngestOfficialRubricAiRequest(
                QuestionId: targetQuestion.QuestionId.ToString(),
                RawProblem: targetQuestion.Content,
                IsOfficial: true,
                // The AI service rejects null for these; mirror what publishing sends.
                OfficialSolution: updatedRubric.FinalAnswer ?? string.Empty,
                Subject: ingestSubject,
                Grade: ingestGrade,
                // "Tổng hợp" lets the AI service infer the real chapter instead of indexing the subject name as topic.
                Topic: string.IsNullOrWhiteSpace(chapterTitle) ? "Tổng hợp" : chapterTitle,
                SubTopic: string.IsNullOrWhiteSpace(lessonTitle) ? null : lessonTitle,
                Rubric: updatedRubric,
                OwnerTeacherId: await RagOwnerTeacherIdAsync(cancellationToken)), cancellationToken);
        if (!ingested) throw new ServiceUnavailableException("Không thể đồng bộ rubric chính thức với AI.");
        targetQuestion.Rubric = JsonSerializer.Serialize(updatedRubric, JsonOptions);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // RAG already holds the official copy; confirming again re-ingests the same question idempotently.
            logger.LogError(ex, "Rubric {RubricId} was ingested as official but could not be saved; the teacher must confirm again",
                input.RubricId);
            throw;
        }

        // The rubric is official from here on. Starting the regrade is a separate step: its failure (a batch
        // already running, no credits, OCR down) must not report the confirmation itself as failed.
        Guid? batchJobId = null;
        string? regradeError = null;
        if (input.ApplyRegrade)
        {
            try
            {
                var job = await StartBatchGradeJobAsync(new StartBatchGradeJobInput(assignment.AssignmentId, IsRegrade: true), cancellationToken);
                batchJobId = job.JobId;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Rubric {RubricId} confirmed but regrade could not start", input.RubricId);
                regradeError = ex is ConflictException or BadRequestException or ForbiddenException or ServiceUnavailableException
                    && !string.IsNullOrWhiteSpace(ex.Message)
                    ? ex.Message.TrimEnd('.') + "."
                    : "Dịch vụ chấm bài tạm thời không sẵn sàng.";
            }
        }

        logger.LogInformation("Locked Rubric {RubricId} as official. ApplyRegrade={ApplyRegrade}, JobId={JobId}",
            input.RubricId, input.ApplyRegrade, batchJobId);

        var regradeStarted = input.ApplyRegrade && regradeError is null;
        return new ConfirmRubricResultDto(
            RubricId: input.RubricId,
            IsOfficial: true,
            RegradeTriggered: regradeStarted,
            BatchJobId: batchJobId,
            Message: regradeStarted
                ? "Barem đã được chốt chính thức. Hệ thống đang tiến hành chấm lại bài nộp của cả lớp dưới nền."
                : regradeError is not null
                    ? $"Barem đã được chốt chính thức, nhưng chưa thể chấm lại: {regradeError} Hãy chấm lại cả lớp sau."
                    : "Barem đã được chốt chính thức thành công.");
    }

    public Task<OcrProcessResultDto> ProcessOcrAsync(OcrProcessInput input, CancellationToken cancellationToken = default)
        => RunChargedAsync(AiFeatures.EssayOcr, 0, ct => ProcessOcrCoreAsync(input, ct), cancellationToken);

    private async Task<OcrProcessResultDto> ProcessOcrCoreAsync(OcrProcessInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (ocrProcessInputValidator ?? new OcrProcessValidator()).ValidateAndThrowAppAsync(input, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        logger.LogInformation(
            "[ProcessOcr] START — ImageUrl={ImageUrl}, FileName={FileName}, HasBase64={HasBase64}",
            input.ImageUrl ?? "(none)", input.FileName ?? "(none)", !string.IsNullOrWhiteSpace(input.Base64Data));

        try
        {
            var ocrRequest = new StudentOcrAiRequest(
                ImageUrl: input.ImageUrl,
                ImageBase64: input.Base64Data);

            var ocrResponse = await essayGradingAiClient.OcrStudentAnswerAsync(ocrRequest, cancellationToken);

            if (ocrResponse != null)
            {
                var steps = (ocrResponse.StudentSteps ?? Array.Empty<StudentOcrAiStepDto>())
                    .Select(s => new StudentStepDto(
                        StepNumber: s.StepIndex,
                        Text: s.RawText,
                        FormulaLatex: s.LatexContent))
                    .ToList();

                var fullText = !string.IsNullOrWhiteSpace(ocrResponse.RawText)
                    ? ocrResponse.RawText
                    : string.Join("\n", steps.Select(s => !string.IsNullOrWhiteSpace(s.FormulaLatex) ? $"{s.Text} ({s.FormulaLatex})" : s.Text));

                var confidence = ocrResponse.Confidence ?? 0.95m;

                if (steps.Count > 0 || !string.IsNullOrWhiteSpace(fullText))
                {
                    logger.LogInformation(
                        "[ProcessOcr] SUCCESS from AI Service — ExtractedSteps={StepCount}, Confidence={Confidence}, TextLen={TextLen}",
                        steps.Count, confidence, fullText.Length);

                    return new OcrProcessResultDto(
                        ExtractedText: fullText,
                        StudentSteps: steps,
                        Confidence: confidence);
                }
            }
        }
        catch (Exception ex) when (ex is not ServiceUnavailableException and not BadRequestException and not OperationCanceledException)
        {
            logger.LogError(ex, "[ProcessOcr] Failed to process OCR via AI Service for image {ImageUrl}", input.ImageUrl);
            throw new ServiceUnavailableException("Không thể nhận diện chữ viết tay/OCR từ hình ảnh bài làm của học sinh.");
        }

        throw new ServiceUnavailableException("OCR không nhận diện được nội dung bài làm.");
    }

    public async Task<StudentSubmissionResultDto> SubmitStudentAnswerAsync(StudentSubmissionInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (studentSubmissionInputValidator ?? new StudentSubmissionValidator()).ValidateAndThrowAppAsync(input, cancellationToken);

        logger.LogInformation(
            "[SubmitAnswer] START — StudentId={StudentId}, AssignmentId={AssignmentId}, " +
            "QuestionId={QuestionId}, HasText={HasText}, HasImage={HasImage}",
            input.StudentId, input.AssignmentId, input.QuestionId,
            !string.IsNullOrWhiteSpace(input.AnswerText),
            !string.IsNullOrWhiteSpace(input.ImageUrl));

        var assignment = await assignmentRepository.GetAssignmentByIdAsync(input.AssignmentId, false, true, cancellationToken);
        if (assignment is null)
        {
            logger.LogWarning("[SubmitAnswer] FAIL — Assignment {AssignmentId} NOT FOUND", input.AssignmentId);
            throw new KeyNotFoundException($"Assignment '{input.AssignmentId}' not found.");
        }

        await RequireOwnedAssignmentAsync(assignment, cancellationToken);

        // 1. Process OCR if image submitted
        var extractedText = input.AnswerText;
        IReadOnlyList<StudentStepDto> extractedSteps = [];

        if (!string.IsNullOrWhiteSpace(input.ImageUrl))
        {
            logger.LogDebug("[SubmitAnswer] Image detected, running OCR pipeline...");
            var ocr = await ProcessOcrAsync(new OcrProcessInput(ImageUrl: input.ImageUrl, FileName: input.FileName), cancellationToken);
            extractedSteps = ocr.StudentSteps;
            extractedText = string.IsNullOrWhiteSpace(extractedText)
                ? ocr.ExtractedText
                : $"{extractedText}\n[Bản nhận diện chữ viết tay/OCR]:\n{ocr.ExtractedText}";
            logger.LogDebug("[SubmitAnswer] OCR completed — {StepCount} steps extracted, text length={Len}",
                extractedSteps.Count, extractedText?.Length ?? 0);
        }

        // 2. Save or update AssignmentSubmission entity
        var existingSubmission = await assignmentRepository.GetSubmissionByAssignmentAndStudentAsync(
            input.AssignmentId,
            input.StudentId,
            cancellationToken);

        var submissionId = existingSubmission?.SubmissionId ?? Guid.NewGuid();
        if (existingSubmission is not null)
        {
            logger.LogDebug("[SubmitAnswer] Updating existing submission {SubmissionId}", existingSubmission.SubmissionId);
            existingSubmission.Content = extractedText;
            existingSubmission.FileUrl = input.ImageUrl ?? existingSubmission.FileUrl;
            existingSubmission.FileName = input.FileName ?? existingSubmission.FileName;
            existingSubmission.Status = "Submitted";
            existingSubmission.SubmittedAt = DateTime.UtcNow;
            assignmentRepository.UpdateSubmission(existingSubmission);
        }
        else
        {
            logger.LogDebug("[SubmitAnswer] Creating new submission {SubmissionId}", submissionId);
            var newSubmission = new AssignmentSubmission
            {
                SubmissionId = submissionId,
                AssignmentId = input.AssignmentId,
                StudentId = input.StudentId,
                Content = extractedText,
                FileUrl = input.ImageUrl,
                FileName = input.FileName,
                Status = "Submitted",
                SubmittedAt = DateTime.UtcNow
            };
            await assignmentRepository.AddSubmissionAsync(newSubmission, cancellationToken);
        }

        // 3. Keep AssignmentAttempt & StudentAnswer in sync if attempt exists
        var activeAttempt = await assignmentRepository.GetActiveAttemptAsync(input.AssignmentId, input.StudentId, cancellationToken);
        if (activeAttempt is not null && input.QuestionId.HasValue)
        {
            logger.LogDebug("[SubmitAnswer] Syncing with active attempt {AttemptId}", activeAttempt.AttemptId);
            var studentAnswer = await assignmentRepository.GetStudentAnswerAsync(activeAttempt.AttemptId, input.QuestionId.Value, cancellationToken);
            if (studentAnswer is not null)
            {
                studentAnswer.AnswerText = extractedText;
                assignmentRepository.UpdateStudentAnswer(studentAnswer);
            }
            else
            {
                await assignmentRepository.AddStudentAnswerAsync(new StudentAnswer
                {
                    AttemptId = activeAttempt.AttemptId,
                    QuestionId = input.QuestionId.Value,
                    AnswerText = extractedText
                }, cancellationToken);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "[SubmitAnswer] DONE — SubmissionId={SubmissionId}, StudentId={StudentId}, " +
            "AssignmentId={AssignmentId}, Status=Submitted, OCR steps={StepCount}",
            submissionId, input.StudentId, input.AssignmentId, extractedSteps.Count);

        return new StudentSubmissionResultDto(
            SubmissionId: submissionId,
            StudentId: input.StudentId,
            AssignmentId: input.AssignmentId,
            Status: "Submitted",
            ImageUrl: input.ImageUrl,
            ExtractedText: extractedText,
            ExtractedSteps: extractedSteps,
            SubmittedAt: DateTime.UtcNow);
    }

    public Task<SingleQuestionEvaluationResultDto> EvaluateSingleQuestionAsync(
        EvaluateSingleQuestionInput input,
        CancellationToken cancellationToken = default)
        => RunChargedAsync(AiFeatures.EssayQuestionGrading, 1, ct => EvaluateSingleQuestionCoreAsync(input, ct), cancellationToken);

    private async Task<SingleQuestionEvaluationResultDto> EvaluateSingleQuestionCoreAsync(
        EvaluateSingleQuestionInput input,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (evaluateSingleQuestionInputValidator ?? new EvaluateSingleQuestionValidator()).ValidateAndThrowAppAsync(input, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        logger.LogInformation(
            "[EvaluateSingle] START — AssignmentId={AssignmentId}, QuestionId={QuestionId}, " +
            "AnswerLen={AnswerLen}, HasRubricInput={HasRubric}, HasStudentSteps={HasSteps}",
            input.AssignmentId, input.QuestionId,
            input.StudentAnswerText?.Length ?? 0,
            input.Rubric is not null,
            input.StudentSteps?.Count ?? 0);

        // 0. OCR Processing Step if image is attached or StudentAnswerText is an image URL/base64
        string studentAnswerText = input.StudentAnswerText ?? string.Empty;
        IReadOnlyList<string>? studentSteps = input.StudentSteps;
        string? imageUrl = input.ImageUrl;
        string? imageBase64 = input.ImageBase64;

        if (string.IsNullOrWhiteSpace(imageUrl) && IsImageUrlOrBase64(studentAnswerText))
        {
            if (studentAnswerText.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
            {
                imageBase64 = studentAnswerText;
            }
            else
            {
                imageUrl = studentAnswerText;
            }
            studentAnswerText = string.Empty;
        }

        if (!string.IsNullOrWhiteSpace(imageUrl) || !string.IsNullOrWhiteSpace(imageBase64))
        {
            logger.LogInformation("[EvaluateSingle] Image detected in evaluation request. Processing OCR first...");
            try
            {
                var ocrResult = await ProcessOcrAsync(new OcrProcessInput(ImageUrl: imageUrl, Base64Data: imageBase64), cancellationToken);
                if (ocrResult != null && !string.IsNullOrWhiteSpace(ocrResult.ExtractedText))
                {
                    logger.LogInformation("[EvaluateSingle] OCR successful. Extracted {StepCount} steps, Text length={Len}",
                        ocrResult.StudentSteps?.Count ?? 0, ocrResult.ExtractedText.Length);

                    if (string.IsNullOrWhiteSpace(studentAnswerText))
                    {
                        studentAnswerText = ocrResult.ExtractedText;
                    }
                    else
                    {
                        studentAnswerText = $"{studentAnswerText}\n[Bản nhận diện chữ viết tay/OCR]:\n{ocrResult.ExtractedText}";
                    }

                    if ((studentSteps == null || studentSteps.Count == 0) && ocrResult.StudentSteps != null && ocrResult.StudentSteps.Count > 0)
                    {
                        studentSteps = ocrResult.StudentSteps.Select(s => !string.IsNullOrWhiteSpace(s.FormulaLatex) ? $"{s.Text} ({s.FormulaLatex})" : s.Text).ToList();
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "[EvaluateSingle] OCR processing failed for image");
                throw;
            }
        }

        // 2. Determine Rubric
        RubricDto? rubric = input.Rubric;
        if (rubric is null && input.AssignmentId.HasValue)
        {
            logger.LogDebug("[EvaluateSingle] No inline rubric — loading from DB for AssignmentId={AssignmentId}",
                input.AssignmentId);
            rubric = await GetRubricAsync(input.AssignmentId.Value, input.QuestionId, cancellationToken);
        }

        // 1. Resolve Target MaxScore for this question. The question's own score is authoritative: a rubric
        // written before the score was changed must be rescaled to it, not grade on its old total.
        AssignmentQuestion? storedQuestion = null;
        if (input.AssignmentId.HasValue && input.QuestionId.HasValue)
        {
            var assignment = await assignmentRepository.GetAssignmentByIdAsync(input.AssignmentId.Value, includeQuestions: true, false, cancellationToken);
            storedQuestion = assignment?.Questions?.FirstOrDefault(q => q.QuestionId == input.QuestionId.Value && !q.IsDeleted);
            if (assignment is not null && storedQuestion is not null) await RequireOwnedAssignmentAsync(assignment, cancellationToken);
        }
        decimal targetMaxScore = 10.0m;
        if (input.MaxScore.HasValue && input.MaxScore.Value > 0)
        {
            targetMaxScore = input.MaxScore.Value;
        }
        else if (storedQuestion is { Score: > 0 })
        {
            targetMaxScore = storedQuestion.Score;
        }
        else if (rubric is not null && rubric.TotalScore > 0)
        {
            targetMaxScore = rubric.TotalScore;
        }

        bool hasOfficialRubric = rubric is { IsOfficial: true };
        string? warning = null;

        if (rubric is null)
        {
            // Reuse standard Rubric Generation pipeline (AI RAG -> Draft Rubric)
            var lessonName = input.SessionInfo?.LessonTitle
                ?? input.SessionInfo?.ChapterTitle
                ?? "Chương trình chuẩn SGK";

            logger.LogWarning(
                "[EvaluateSingle] No rubric found — REUSING GenerateRubricAsync for lesson={Lesson} with MaxScore={MaxScore}",
                lessonName, targetMaxScore);

            rubric = await GenerateRubricAsync(new GenerateRubricInput(
                QuestionContent: input.QuestionContent,
                MaxScore: targetMaxScore,
                SessionInfo: input.SessionInfo), cancellationToken);

            rubric = rubric with {
                AssignmentId = input.AssignmentId ?? Guid.Empty,
                QuestionId = input.QuestionId
            };

            // A real essay question without a rubric keeps this draft: otherwise every call (every student)
            // would be graded against a different freshly generated rubric. The teacher reviews it like any draft.
            if (storedQuestion is not null && string.IsNullOrWhiteSpace(storedQuestion.Rubric)
                && string.Equals(storedQuestion.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase)
                && rubric.Steps.Count > 0)
            {
                rubric = rubric with { IsOfficial = false, UpdatedAt = DateTime.UtcNow };
                storedQuestion.Rubric = JsonSerializer.Serialize(rubric, JsonOptions);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                logger.LogInformation("[EvaluateSingle] Stored generated draft rubric {RubricId} on question {QuestionId}",
                    rubric.RubricId, storedQuestion.QuestionId);
            }

            hasOfficialRubric = false;
            warning = $"Chưa có Barem chính thức. AI đang tạm dùng kiến thức từ [{lessonName}] để chấm";
        }
        else
        {
            // Ensure existing rubric steps scale to targetMaxScore if needed
            var currentTotal = rubric.Steps.Sum(s => s.MaxScore);
            if (currentTotal > 0 && currentTotal != targetMaxScore && rubric.Steps.Count > 0)
            {
                var allocatedScores = EssayRubricScoreNormalizer.AllocateScores(
                    rubric.Steps.Select(s => s.MaxScore).ToArray(),
                    targetMaxScore);
                var scaledSteps = rubric.Steps
                    .Select((s, i) => s with { MaxScore = allocatedScores[i] })
                    .ToList();

                rubric = rubric with { Steps = scaledSteps, TotalScore = targetMaxScore };
            }
            // Every alternative method is worth the whole question too.
            if (rubric.Methods is { Count: > 0 } rubricMethods)
            {
                rubric = rubric with
                {
                    Methods = rubricMethods.Select(method =>
                    {
                        var methodTotal = method.Steps.Sum(s => s.MaxScore);
                        if (method.Steps.Count == 0 || methodTotal <= 0 || methodTotal == targetMaxScore) return method;
                        var scores = EssayRubricScoreNormalizer.AllocateScores(method.Steps.Select(s => s.MaxScore).ToArray(), targetMaxScore);
                        return method with { Steps = method.Steps.Select((s, i) => s with { MaxScore = scores[i] }).ToList() };
                    }).ToList()
                };
            }

            if (!rubric.IsOfficial)
            {
                var lessonName = rubric.SessionInfo?.LessonTitle
                    ?? input.SessionInfo?.LessonTitle
                    ?? "Chương trình chuẩn SGK";
                warning = $"Chưa có Barem chính thức. AI đang tạm dùng kiến thức từ [{lessonName}] để chấm";
                logger.LogDebug("[EvaluateSingle] Rubric is not official — emitting warning banner. Lesson={Lesson}", lessonName);
            }
            else
            {
                logger.LogDebug("[EvaluateSingle] Using OFFICIAL rubric {RubricId} with {StepCount} steps",
                    rubric.RubricId, rubric.Steps.Count);
            }
        }

        // 2. Delegate evaluation to AI Python Service (Stage 1 + Stage 2 full pipeline)
        var answer = !string.IsNullOrWhiteSpace(studentAnswerText)
            ? studentAnswerText
            : (studentSteps != null && studentSteps.Count > 0 ? string.Join("\n", studentSteps) : "(Học sinh chưa nhập bài làm)");
        var stepResults = new List<StepEvaluationResultDto>();
        decimal totalAwarded = 0.0m;
        bool detectedAlternativeMethod = false;
        string generalFeedback = string.Empty;
        QuestionGradingEvaluationResult? evalResult = null;

        try
        {
            // Same reference as class grading: every method of the rubric (a student may follow method 2) and its pitfalls.
            object? referenceMethodPayload = null;
            if (rubric is { Steps.Count: > 0 })
            {
                try
                {
                    referenceMethodPayload = EssayRubricInput.Build(JsonSerializer.Serialize(rubric, JsonOptions),
                        input.AssignmentId ?? Guid.Empty, input.QuestionId ?? Guid.Empty).ReferenceMethod;
                }
                catch (ServiceUnavailableException ex)
                {
                    logger.LogWarning(ex, "[EvaluateSingle] Rubric could not be converted with its methods; using its primary steps");
                }
            }
            referenceMethodPayload ??= rubric != null && rubric.Steps.Count > 0
                ? (object)new
                {
                    checkpoints = rubric.Steps.Select(s => new
                    {
                        step_order = s.StepNumber,
                        name = s.Description,
                        expected_outcome = s.SolutionKey ?? s.Description,
                        max_score = s.MaxScore,
                        criteria = s.Criteria ?? s.Description
                    }).ToList()
                }
                : null;

            var aiGradingRequest = new SingleQuestionGradingRequest(
                SubmissionId: input.AssignmentId?.ToString() ?? Guid.NewGuid().ToString(),
                QuestionId: input.QuestionId?.ToString() ?? Guid.NewGuid().ToString(),
                RawProblem: input.QuestionContent,
                MaxScore: targetMaxScore,
                StudentAnswerText: answer,
                StudentSteps: studentSteps,
                ReferenceMethod: referenceMethodPayload);

            logger.LogInformation("[EvaluateSingle] Calling AI Python Service for full grading pipeline...");
            var aiGradingResponse = await essayGradingAiClient.EvaluateSingleQuestionAsync(aiGradingRequest, cancellationToken);
            evalResult = aiGradingResponse.Result ?? throw new ServiceUnavailableException("AI Service returned missing evaluation result.");

            totalAwarded = EssayStepMapping.Score(targetMaxScore, evalResult.SuggestedScore, evalResult.StepEvaluations);
            stepResults.AddRange(evalResult.StepEvaluations?.Select(EssayStepMapping.Map) ?? []);

            detectedAlternativeMethod = evalResult.DetectedAlternativeMethod
                ?? string.Equals(evalResult.DetectedMethodName, "ALTERNATIVE", StringComparison.OrdinalIgnoreCase);
            if (evalResult.IsAutoGeneratedRubric == true) hasOfficialRubric = false;
            if (!string.IsNullOrWhiteSpace(evalResult.WarningMessage)) warning = evalResult.WarningMessage;

            // Construct general feedback strictly from AI Service data
            var aiComments = new List<string>();

            if (evalResult.TeacherReviewReasons != null && evalResult.TeacherReviewReasons.Count > 0)
            {
                aiComments.AddRange(evalResult.TeacherReviewReasons.Where(r => !string.IsNullOrWhiteSpace(r)));
            }

            var failedStepFeedbacks = evalResult.StepEvaluations?
                .Where(s => !string.IsNullOrWhiteSpace(s.Feedback) && s.Deduction > 0m)
                .Select(s => $"Bước {s.StepIndex}: {s.Feedback}")
                .ToList();

            if (failedStepFeedbacks != null && failedStepFeedbacks.Count > 0)
            {
                aiComments.AddRange(failedStepFeedbacks);
            }

            if (!string.IsNullOrWhiteSpace(evalResult.OverallFeedback))
            {
                generalFeedback = evalResult.OverallFeedback;
            }
            else if (aiComments.Count > 0)
            {
                generalFeedback = string.Join("\n• ", aiComments.Distinct());
            }
            else
            {
                generalFeedback = totalAwarded >= (targetMaxScore * 0.9m)
                    ? "AI đánh giá bài làm hoàn thành tốt, đạt các yêu cầu chính của bài toán."
                    : "AI đánh giá bài làm đạt yêu cầu cơ bản, cần hoàn thiện thêm các bước tính toán.";
            }
        }
        catch (Exception ex) when (ex is not ServiceUnavailableException and not BadRequestException and not OperationCanceledException)
        {
            logger.LogError(ex, "[EvaluateSingle] Failed to evaluate via AI Python Service");
            throw new ServiceUnavailableException("Không thể kết nối đến AI Service để chấm bài tự luận.");
        }

        var maxPossible = targetMaxScore;
        totalAwarded = Math.Clamp(totalAwarded, 0.0m, maxPossible);

        if (detectedAlternativeMethod && string.IsNullOrWhiteSpace(evalResult?.OverallFeedback))
        {
            generalFeedback = $"[Cách giải sáng tạo/khác barem]: Học sinh vận dụng phương pháp giải khác chuẩn xác. {generalFeedback}";
        }

        logger.LogInformation(
            "[EvaluateSingle] DONE — QuestionId={QuestionId}, Score={Score}/{MaxScore}, " +
            "HasOfficial={HasOfficial}, AltMethod={AltMethod}, Warning={HasWarning}",
            input.QuestionId, Math.Round(totalAwarded, 2), maxPossible,
            hasOfficialRubric, detectedAlternativeMethod, warning is not null);

        return new SingleQuestionEvaluationResultDto(
            QuestionId: input.QuestionId,
            Score: Math.Round(totalAwarded, 2),
            MaxScore: maxPossible,
            HasOfficialRubric: hasOfficialRubric,
            Warning: warning,
            DetectedAlternativeMethod: detectedAlternativeMethod,
            GeneralFeedback: generalFeedback,
            StepResults: stepResults,
            ReviewStatus: evalResult?.ReviewStatus,
            TeacherReviewReasons: evalResult?.TeacherReviewReasons,
            DetectedMethodId: evalResult?.DetectedMethodId,
            DetectedMethodName: evalResult?.DetectedMethodName,
            ReferenceId: evalResult?.ReferenceId,
            ReferenceVersion: evalResult?.ReferenceVersion,
            IsAutoGeneratedRubric: evalResult?.IsAutoGeneratedRubric,
            OverallFeedback: evalResult?.OverallFeedback);
    }

    private const string LegacySubmissionPublished = "PUBLISHED";

    public Task<SubmissionEvaluationResultDto> GradeSubmissionAsync(GradeSubmissionInput input, CancellationToken cancellationToken = default)
        => RunChargedAsync(AiFeatures.EssayQuestionGrading, 0, ct => GradeSubmissionCoreAsync(input, ct), cancellationToken);

    private async Task<SubmissionEvaluationResultDto> GradeSubmissionCoreAsync(GradeSubmissionInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (gradeSubmissionInputValidator ?? new GradeSubmissionValidator()).ValidateAndThrowAppAsync(input, cancellationToken);

        // Can be submission ID or attempt ID
        var submission = await assignmentRepository.GetSubmissionByIdAsync(input.SubmissionIdOrAttemptId, cancellationToken);
        var attempt = await assignmentRepository.GetAttemptByIdAsync(input.SubmissionIdOrAttemptId, includeDetails: true, false, cancellationToken);

        Guid studentId = submission?.StudentId ?? attempt?.StudentId ?? Guid.Empty;
        Guid assignmentId = submission?.AssignmentId ?? attempt?.AssignmentId ?? Guid.Empty;
        string studentName = submission?.Student?.User?.FullName ?? attempt?.Student?.User?.FullName ?? "Học sinh";

        var assignment = await assignmentRepository.GetAssignmentByIdAsync(assignmentId, includeQuestions: true, false, cancellationToken);
        if (assignment is null)
        {
            throw new KeyNotFoundException($"Assignment for submission '{input.SubmissionIdOrAttemptId}' not found.");
        }

        await RequireOwnedAssignmentAsync(assignment, cancellationToken);
        // Grades already released to the student are final: an AI result would change the feedback they read.
        if (attempt?.GradesPublishedAt is not null
            || (attempt is null && string.Equals(submission?.Status, LegacySubmissionPublished, StringComparison.OrdinalIgnoreCase)))
            throw new ConflictException("Bài này đã công bố điểm, không thể chấm lại bằng AI. Hãy sửa điểm thủ công.", "GRADES_PUBLISHED");

        // Find essay questions
        var essayQuestions = assignment.Questions
            .Where(q => !q.IsDeleted && string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
            .OrderBy(q => q.OrderIndex)
            .ToList();

        // A legacy submission holds one answer for the whole assignment, not one per question: grading every
        // question against the same text would award the same work several times over.
        if (attempt is null && submission is not null && essayQuestions.Count > 1)
            throw new BadRequestException(
                "Bài nộp dạng cũ không tách theo từng câu nên không thể chấm AI cho đề có nhiều câu tự luận. Hãy chấm thủ công.",
                "LEGACY_SUBMISSION_NOT_SPLIT");

        var evaluatedQuestions = new List<SingleQuestionEvaluationResultDto>();
        decimal totalScore = 0.0m;
        decimal maxScore = 0.0m;

        foreach (var q in essayQuestions)
        {
            string answerText = string.Empty;
            string? imageUrl = null;
            if (attempt is not null)
            {
                var sa = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == q.QuestionId);
                answerText = sa?.AnswerText ?? string.Empty;
            }
            else if (submission is not null)
            {
                answerText = submission.Content ?? string.Empty;
                imageUrl = submission.FileUrl;
            }

            var eval = await EvaluateSingleQuestionAsync(new EvaluateSingleQuestionInput(
                AssignmentId: assignmentId,
                QuestionId: q.QuestionId,
                QuestionContent: q.Content,
                StudentAnswerText: answerText,
                ImageUrl: imageUrl,
                SessionInfo: new SessionInfoDto(
                    LessonTitle: assignment.Lesson?.Title,
                    ChapterTitle: assignment.Class?.Subject?.SubjectName)), cancellationToken);

            evaluatedQuestions.Add(eval);
            totalScore += eval.Score;
            maxScore += eval.MaxScore;

            // Update student answer in attempt
            if (attempt is not null)
            {
                var sa = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == q.QuestionId);
                if (sa is not null)
                {
                    sa.AiSuggestedScore = eval.Score;
                    sa.AiFeedbackJson = JsonSerializer.Serialize(eval, JsonOptions);
                    if (sa.GradingStatus != GradingStatuses.TeacherConfirmed)
                        sa.GradingStatus = GradingStatuses.AiSuggested;

                    assignmentRepository.UpdateStudentAnswer(sa);
                }
            }
        }

        if (submission is not null)
        {
            submission.Status = GradingStatuses.AiSuggested;
            submission.AIReview = JsonSerializer.Serialize(evaluatedQuestions, JsonOptions);
            submission.TeacherFeedback = $"AI đã chấm xong. Điểm đạt: {totalScore}/{maxScore}";
            assignmentRepository.UpdateSubmission(submission);
        }

        if (attempt is not null)
        {

            assignmentRepository.UpdateAttempt(attempt);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new SubmissionEvaluationResultDto(
            SubmissionIdOrAttemptId: input.SubmissionIdOrAttemptId,
            StudentId: studentId,
            StudentName: studentName,
            TotalScore: Math.Round(totalScore, 2),
            MaxScore: maxScore,
            Status: "Graded",
            EvaluatedQuestions: evaluatedQuestions,
            GeneralFeedback: $"Đã hoàn thành chấm tự luận: {totalScore}/{maxScore} điểm.");
    }

    public async Task<BatchGradeJobStatusDto> StartBatchGradeJobAsync(StartBatchGradeJobInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (startBatchGradeJobInputValidator ?? new StartBatchGradeJobValidator()).ValidateAndThrowAppAsync(input, cancellationToken);
        var result = await assignmentService.BatchGradeClassWithAiAsync(input.AssignmentId, input.IsRegrade, cancellationToken);
        return EssayBatchJobTracker.Get(result.TrackingJobId)
            ?? throw new ServiceUnavailableException("Không thể khởi tạo theo dõi chấm bài.");
    }

    public async Task<BatchGradeJobStatusDto?> GetBatchJobStatusAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        // The durable snapshot works across restarts and instances; the in-memory tracker is the fallback
        // for jobs that have none (nothing queued, or started before this snapshot existed).
        var snapshot = EssayBatchJobSnapshot.Parse(await outboxRepository.GetByAggregateAsync(
            EssayBatchJobSnapshot.OutboxEventType, jobId.ToString(), cancellationToken));
        BatchGradeJobStatusDto? status;
        if (snapshot is not null && processedEventRepository is not null)
        {
            var events = await processedEventRepository.GetByJobIdsAsync(
                snapshot.Attempts.Select(a => a.JobId).ToArray(), cancellationToken);
            status = snapshot.ComputeStatus(jobId, events, DateTime.UtcNow);
        }
        else
        {
            status = EssayBatchJobTracker.Get(jobId);
        }
        if (status is null) return null;
        var assignment = await assignmentRepository.GetAssignmentByIdAsync(status.AssignmentId, true, true, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy bài tập.");
        await RequireOwnedAssignmentAsync(assignment, cancellationToken);
        return status;
    }

    public async Task<PublishGradesResultDto> PublishGradesAsync(PublishGradesInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (publishGradesInputValidator ?? new PublishGradesValidator()).ValidateAndThrowAppAsync(input, cancellationToken);

        logger.LogInformation("[PublishGrades] START — AssignmentId={AssignmentId}", input.AssignmentId);

        var assignment = await assignmentRepository.GetAssignmentByIdAsync(input.AssignmentId, true, false, cancellationToken)
            ?? throw new NotFoundException("Assignment not found.");
        await RequireOwnedAssignmentAsync(assignment, cancellationToken);
        var submissions = await assignmentRepository.GetSubmissionsByAssignmentAsync(input.AssignmentId, cancellationToken);
        var attempts = await assignmentRepository.GetAttemptsByAssignmentAsync(input.AssignmentId, true, cancellationToken);
        var liveQuestions = assignment.Questions.Where(q => !q.IsDeleted).ToList();
        var essayQuestionIds = liveQuestions
            .Where(q => string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
            .Select(q => q.QuestionId)
            .ToList();
        // Unsubmitted students never block; only attempts that were submitted and not yet published are in scope.
        // A timed-out attempt (Expired) was submitted by the clock: its result is released like any other.
        var pendingAttempts = attempts
            .Where(a => !a.IsDeleted && a.GradesPublishedAt is null
                && (a.Status == AttemptStatuses.Submitted || AttemptStatuses.HasFinalScore(a.Status)))
            .ToList();

        // An essay is ready when it already has a score, or the teacher accepts the AI suggestion by publishing.
        static StudentAnswer? EssayAnswer(AssignmentAttempt attempt, Guid questionId)
            => attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == questionId && !a.IsDeleted);
        static decimal? EffectiveScore(StudentAnswer? answer) => answer?.Score ?? answer?.AiSuggestedScore;

        var incomplete = pendingAttempts.Count(a => essayQuestionIds.Any(id => EffectiveScore(EssayAnswer(a, id)) is null));
        if (incomplete > 0)
            throw new ConflictException($"Còn {incomplete} bài đã nộp chưa chấm xong, chưa thể công bố điểm.", "GRADES_NOT_COMPLETE");

        var publishedAt = DateTime.UtcNow;
        var count = 0;
        // Legacy submissions: a graded one, or one the AI scored (publishing accepts the suggestion, as for attempts).
        foreach (var sub in submissions.Where(s => !s.IsDeleted
            && (string.Equals(s.Status, "Graded", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s.Status, GradingStatuses.AiSuggested, StringComparison.OrdinalIgnoreCase))))
        {
            sub.Status = LegacySubmissionPublished;

            assignmentRepository.UpdateSubmission(sub);
            count++;
        }
        var liveIds = liveQuestions.Select(q => q.QuestionId).ToHashSet();
        foreach (var att in pendingAttempts)
        {
            // Accept the remaining AI suggestions as the teacher's confirmed grade.
            foreach (var questionId in essayQuestionIds)
            {
                var answer = EssayAnswer(att, questionId)!;
                if (answer.Score.HasValue && answer.GradingStatus == GradingStatuses.TeacherConfirmed) continue;
                var finalScore = EffectiveScore(answer)!.Value;
                answer.GradedBy = answer.AiSuggestedScore is null
                    ? GradedByTypes.TeacherManual
                    : answer.AiSuggestedScore == finalScore ? GradedByTypes.AiAssistedApproved : GradedByTypes.AiOverridden;
                answer.Score = finalScore;
                answer.GradingStatus = GradingStatuses.TeacherConfirmed;
                assignmentRepository.UpdateStudentAnswer(answer);
            }

            foreach (var question in liveQuestions.Where(McqErrorCauseWriter.IsMcq))
            {
                var mcqAnswer = att.StudentAnswers.FirstOrDefault(a => a.QuestionId == question.QuestionId);
                if (mcqAnswer is null) continue;
                var written = McqErrorCauseWriter.EnsureWrongAnswerUnknownCause(question, mcqAnswer);
                if (string.Equals(written, mcqAnswer.AiFeedbackJson, StringComparison.Ordinal)) continue;
                mcqAnswer.AiFeedbackJson = written;
                assignmentRepository.UpdateStudentAnswer(mcqAnswer);
            }

            att.CompleteGrading(att.StudentAnswers.Where(a => !a.IsDeleted && liveIds.Contains(a.QuestionId)).Sum(a => a.Score ?? 0m));
            att.GradesPublishedAt = publishedAt;

            assignmentRepository.UpdateAttempt(att);
            count++;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        try
        {
            await assignmentService.TryNotifyGradingCompletedAsync(input.AssignmentId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "[PublishGrades] Notification failed. AssignmentId={AssignmentId}", input.AssignmentId);
        }

        logger.LogInformation(
            "[PublishGrades] DONE — AssignmentId={AssignmentId}, PublishedCount={Count}",
            input.AssignmentId, count);

        return new PublishGradesResultDto(
            AssignmentId: input.AssignmentId,
            PublishedCount: count,
            PublishedAt: publishedAt);
    }

    #region Private Helper Methods

    private Task<Assignment?> FindAssignmentByRubricIdAsync(Guid rubricId, CancellationToken cancellationToken)
        => assignmentRepository.GetAssignmentByRubricIdAsync(rubricId, cancellationToken);

    public async Task<RubricDto?> GetRubricByIdAsync(Guid rubricId, CancellationToken cancellationToken = default)
    {
        var assignment = await FindAssignmentByRubricIdAsync(rubricId, cancellationToken);
        if (assignment is null) return null;
        await RequireOwnedAssignmentAsync(assignment, cancellationToken);
        return assignment.Questions.Where(q => !q.IsDeleted && !string.IsNullOrWhiteSpace(q.Rubric))
            .Select(q => ParseRubric(q.Rubric!)).FirstOrDefault(r => r.RubricId == rubricId);
    }

    // Teacher-confirmed rubrics in RAG are private: tag/scope them with the signed-in teacher.
    // Null (not a teacher) means only shared knowledge is used and nothing is tagged.
    private async Task<string?> RagOwnerTeacherIdAsync(CancellationToken cancellationToken)
    {
        var teacherId = await CurrentTeacherIdAsync(cancellationToken);
        return teacherId is { } id && id != Guid.Empty ? id.ToString() : null;
    }

    private async Task RequireOwnedAssignmentAsync(Assignment assignment, CancellationToken cancellationToken)
    {
        if (assignment.IsDeleted) throw new NotFoundException("Không tìm thấy bài tập.");
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(currentUser, userRepository, logger, cancellationToken);
        if (assignment.CreatedByTeacherId == teacher.TeacherId) return;
        var ownedClass = await classRepository.GetByIdAsync(assignment.ClassId, cancellationToken);
        if (ownedClass is null || ownedClass.IsDeleted || ownedClass.TeacherId != teacher.TeacherId)
            throw new ForbiddenException("Bạn không có quyền truy cập bài tập này.");
    }

    private static RubricDto ParseRubric(string json)
    {
        try { return JsonSerializer.Deserialize<RubricDto>(json, JsonOptions)
            ?? throw new ServiceUnavailableException("Rubric lưu trữ không hợp lệ."); }
        catch (JsonException) { throw new ServiceUnavailableException("Rubric lưu trữ không hợp lệ."); }
    }

    // Methods arrive from the editor without ids (new methods) and possibly without a primary flag.
    // Give each a stable id and guarantee exactly one primary so grading never sees an ambiguous barem.
    private static IReadOnlyList<RubricMethodDto>? NormalizeMethods(IReadOnlyList<RubricMethodDto>? methods)
    {
        if (methods is null || methods.Count == 0) return methods;
        var primaryIndex = methods.ToList().FindIndex(m => m.IsPrimary);
        if (primaryIndex < 0) primaryIndex = 0;
        var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<RubricMethodDto>(methods.Count);
        for (var i = 0; i < methods.Count; i++)
        {
            var id = methods[i].MethodId?.Trim();
            if (string.IsNullOrEmpty(id) || !usedIds.Add(id))
            {
                var n = i + 1;
                do { id = $"M{n++:D2}"; } while (!usedIds.Add(id));
            }
            result.Add(methods[i] with { MethodId = id, IsPrimary = i == primaryIndex });
        }
        return result;
    }

    private static void ValidateSteps(IReadOnlyList<RubricStepDto> steps, decimal questionScore)
    {
        if (steps is null || steps.Count == 0 || steps.Any(s => s.MaxScore < 0 || s.StepNumber <= 0 || string.IsNullOrWhiteSpace(s.Description))
            || steps.Select(s => s.StepNumber).Distinct().Count() != steps.Count
            || steps.Sum(s => s.MaxScore) <= 0
            || (questionScore > 0 && steps.Sum(s => s.MaxScore) != questionScore))
            throw new BadRequestException("Các bước rubric phải hợp lệ và tổng điểm phải bằng điểm câu hỏi.");
    }

    /// <summary>A stored rubric JSON for the AI to refine; a malformed one is ignored instead of failing the batch.</summary>
    private object? ParseRubricJsonOrNull(string? rubric, Guid questionId)
    {
        if (string.IsNullOrWhiteSpace(rubric)) return null;
        try { return JsonSerializer.Deserialize<JsonElement>(rubric); }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Ignoring malformed stored rubric of question {QuestionId} for batch generation", questionId);
            return null;
        }
    }

    private static bool IsOfficialRubric(string? rubric)
    {
        if (string.IsNullOrWhiteSpace(rubric)) return false;
        try
        {
            using var document = JsonDocument.Parse(rubric);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && (document.RootElement.TryGetProperty("isOfficial", out var flag)
                    || document.RootElement.TryGetProperty("IsOfficial", out flag))
                && flag.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public async Task<BatchRubricGenerateResultDto> GenerateRubricsBatchAsync(
        BatchRubricGenerateInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await (batchRubricGenerateInputValidator ?? new BatchRubricGenerateValidator()).ValidateAndThrowAppAsync(input, cancellationToken);

        Guid? parsedJobId = ParseGuidNullable(input.JobId);
        Guid? parsedAssignmentId = ParseGuidNullable(input.AssignmentId);
        var parsedQuestionIds = input.QuestionIds?
            .Select(ParseGuidNullable)
            .Where(g => g.HasValue)
            .Select(g => g!.Value)
            .ToList();

        if (parsedJobId.HasValue == parsedAssignmentId.HasValue)
        {
            throw new BadRequestException("Phải cung cấp JobId hoặc AssignmentId để tạo Barem hàng loạt.");
        }

        if ((input.JobId is not null && !parsedJobId.HasValue) || (input.AssignmentId is not null && !parsedAssignmentId.HasValue)
            || input.QuestionIds?.Any(q => ParseGuidNullable(q) is null) == true)
            throw new BadRequestException("Invalid scope or question identity.");
        var batchJobId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var questionsToProcess = new List<(Guid QuestionId, string Content, decimal Score)>();
        var snapshots = new List<RubricGenerationSnapshot>();
        var referenceSolutions = new Dictionary<Guid, string?>();
        var currentRubrics = new Dictionary<Guid, object?>();

        string? batchSubject = "Toán";
        int? batchGrade = null;
        decimal? batchTotalScore = null;
        string? batchTopic = null;

        if (parsedJobId.HasValue)
        {
            var job = await examImportJobRepository.GetByIdAsync(parsedJobId.Value, asNoTracking: true, cancellationToken);
            if (job is null || job.IsDeleted)
            {
                throw new NotFoundException("Không tìm thấy tiến trình nhập đề thi.");
            }

            var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(currentUser, userRepository, logger, cancellationToken);
            if (job.TeacherId != teacher.TeacherId) throw new ForbiddenException("Bạn không sở hữu tiến trình nhập đề này.");
            batchTopic = job.ExamName;

            var parsedResult = await ExamImportResultLoader.LoadAndParseResultAsync(
                job, objectStorageService, string.Empty, logger, cancellationToken);

            var corrections = await examImportJobRepository.GetCorrectionsByJobIdAsync(parsedJobId.Value, cancellationToken);
            var mergedQuestions = ExamImportResultLoader.MergeQuestionsWithCorrections(
                parsedJobId.Value,
                parsedResult.Questions ?? [],
                corrections,
                logger,
                parsedResult.ReviewIssues,
                parsedResult.Blocks);

            var essayQuestions = mergedQuestions
                .Where(q => string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
                .ToList();
            batchTotalScore = AssignmentTotalScore(mergedQuestions.Select(q => q.Score));

            Assignment? referenceAssignment = null;
            if (job.AssignmentId.HasValue)
            {
                referenceAssignment = await assignmentRepository.GetAssignmentByIdAsync(job.AssignmentId.Value, true, true, cancellationToken);
                if (referenceAssignment is null || referenceAssignment.IsDeleted) throw new NotFoundException("Linked draft assignment not found.");
                await RequireOwnedAssignmentAsync(referenceAssignment, cancellationToken);
            }

            batchSubject = ResolveBatchSubject(job.Subject?.SubjectName, referenceAssignment?.Class?.Subject?.SubjectName, parsedResult.Subject);
            batchGrade = ResolveBatchGrade(job.GradeId, referenceAssignment?.Class?.GradeLevel, parsedResult.Grade?.ToString());

            if (parsedQuestionIds != null && parsedQuestionIds.Count > 0)
            {
                essayQuestions = essayQuestions
                    .Where(q => parsedQuestionIds.Contains(q.QuestionId))
                    .ToList();
            }
            else
            {
                // "Generate for everything" never replaces a rubric the teacher confirmed as official;
                // regenerating one of those must name the question explicitly.
                essayQuestions = essayQuestions.Where(q => !IsOfficialRubric(q.Rubric)).ToList();
            }

            foreach (var question in essayQuestions.Where(q => !corrections.Any(c => c.QuestionId == q.QuestionId)))
                await examImportJobRepository.AddCorrectionAsync(new ExamImportQuestionCorrection {
                    CorrectionId = Guid.NewGuid(), JobId = parsedJobId.Value, QuestionId = question.QuestionId,
                    Content = question.Content, QuestionType = question.QuestionType, Score = question.Score,
                    OrderIndex = question.OrderIndex, Explanation = question.Explanation, Rubric = question.Rubric,
                    ChoicesJson = "[]"
                }, cancellationToken);
            questionsToProcess.AddRange(essayQuestions.Select(q => (q.QuestionId, q.Content, q.Score)));
            snapshots.AddRange(essayQuestions.Select(q => new RubricGenerationSnapshot(q.QuestionId, q.Content, q.Score, q.Rubric,
                referenceAssignment?.Questions.FirstOrDefault(aq => aq.QuestionId == q.QuestionId && !aq.IsDeleted)?.TeacherReferenceJson,
                referenceAssignment?.AssignmentId)));
            foreach (var question in essayQuestions)
            {
                currentRubrics[question.QuestionId] = ParseRubricJsonOrNull(question.Rubric, question.QuestionId);
                referenceSolutions[question.QuestionId] = ApprovedReferenceSolution(referenceAssignment?.Questions
                    .FirstOrDefault(q => q.QuestionId == question.QuestionId && !q.IsDeleted)?.TeacherReferenceJson);
            }
        }

        else if (parsedAssignmentId.HasValue)
        {
            var assignment = await assignmentRepository.GetAssignmentByIdAsync(
                parsedAssignmentId.Value, includeQuestions: true, asNoTracking: true, cancellationToken);
            if (assignment is null || assignment.IsDeleted)
            {
                throw new NotFoundException("Không tìm thấy bài thi.");
            }

            await RequireOwnedAssignmentAsync(assignment, cancellationToken);
            batchTopic = assignment.Title;
            batchSubject = ResolveBatchSubject(assignment.Class?.Subject?.SubjectName);
            batchGrade = ResolveBatchGrade(assignment.Class?.GradeLevel);
            batchTotalScore = AssignmentTotalScore(assignment.Questions.Where(q => !q.IsDeleted).Select(q => q.Score));

            var essayQuestions = assignment.Questions
                .Where(q => !q.IsDeleted && string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (parsedQuestionIds != null && parsedQuestionIds.Count > 0)
            {
                essayQuestions = essayQuestions
                    .Where(q => parsedQuestionIds.Contains(q.QuestionId))
                    .ToList();
            }
            else
            {
                // "Generate for everything" never replaces a rubric the teacher confirmed as official;
                // regenerating one of those must name the question explicitly.
                essayQuestions = essayQuestions.Where(q => !IsOfficialRubric(q.Rubric)).ToList();
            }

            questionsToProcess.AddRange(essayQuestions.Select(q => (q.QuestionId, q.Content, q.Score)));
            snapshots.AddRange(essayQuestions.Select(q => new RubricGenerationSnapshot(q.QuestionId, q.Content, q.Score, q.Rubric, q.TeacherReferenceJson, assignment.AssignmentId)));
            foreach (var question in essayQuestions)
            {
                referenceSolutions[question.QuestionId] = ApprovedReferenceSolution(question.TeacherReferenceJson);
                currentRubrics[question.QuestionId] = ParseRubricJsonOrNull(question.Rubric, question.QuestionId);
            }
        }

        if (questionsToProcess.Count == 0)
        {
            return new BatchRubricGenerateResultDto(
                BatchJobId: batchJobId,
                JobId: parsedJobId,
                AssignmentId: parsedAssignmentId,
                TotalQuestions: 0,
                Status: "COMPLETED",
                Message: "Không tìm thấy câu hỏi tự luận nào cần tạo Barem.");
        }

        var payloadObj = new
        {
            batchJobId = batchJobId,
            jobId = parsedJobId,
            assignmentId = parsedAssignmentId,
            subject = batchSubject,
            grade = batchGrade,
            totalScore = batchTotalScore,
            topic = batchTopic,
            ownerTeacherId = await RagOwnerTeacherIdAsync(cancellationToken),
            questions = questionsToProcess.Select(item => new
            {
                questionId = item.QuestionId,
                questionContent = item.Content,
                maxScore = item.Score,
                rawSolution = referenceSolutions.GetValueOrDefault(item.QuestionId),
                existingSolutionKey = (string?)null,
                currentRubric = currentRubrics.GetValueOrDefault(item.QuestionId),
                teacherFeedback = (string?)null
            }).ToList()
        };

        var outboxId = Guid.NewGuid();
        await using var creditHold = await HoldAiCreditsAsync(
            AiFeatures.RubricBatchGenerate, questionsToProcess.Count, outboxId, cancellationToken);

        var outboxMessage = new OutboxMessage
        {
            Id = outboxId,
            EventType = "RubricBatchGenerateRequested",
            AggregateId = (parsedJobId ?? parsedAssignmentId ?? batchJobId).ToString(),
            Payload = JsonSerializer.Serialize(payloadObj, JsonOptions),
            Status = OutboxMessageStatus.Pending,
            CreatedAt = now
        };

        await outboxRepository.AddAsync(new OutboxMessage {
            Id = Guid.NewGuid(), EventType = "RubricGenerationSnapshot", AggregateId = batchJobId.ToString(),
            Payload = JsonSerializer.Serialize(new ScopedRubricGenerationSnapshot(parsedJobId, parsedAssignmentId, snapshots), JsonOptions), Status = OutboxMessageStatus.Published, CreatedAt = now
        }, cancellationToken);
        await outboxRepository.AddAsync(outboxMessage, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        creditHold.Keep();

        logger.LogInformation(
            "Enqueued {Count} rubric generation messages for BatchJobId={BatchJobId}, JobId={JobId}, AssignmentId={AssignmentId}",
            questionsToProcess.Count, batchJobId, input.JobId, input.AssignmentId);

        return new BatchRubricGenerateResultDto(
            BatchJobId: batchJobId,
            JobId: parsedJobId,
            AssignmentId: parsedAssignmentId,
            TotalQuestions: questionsToProcess.Count,
            Status: "QUEUED",
            Message: $"Hệ thống đang tiến hành tạo Barem AI cho {questionsToProcess.Count} câu tự luận. Kết quả sẽ tự động cập nhật khi hoàn tất.");
    }

    private static string ResolveBatchSubject(params string?[] candidates) =>
        candidates.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim() ?? "Toán";

    // Null when no candidate names a school grade: the AI service then infers the level from the
    // problem instead of treating every unknown class as grade 10.
    private static int? ResolveBatchGrade(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            var match = Regex.Match(candidate, @"\d+");
            if (match.Success && int.TryParse(match.Value, out var grade) && grade is >= 1 and <= 12)
                return grade;
        }
        return null;
    }

    // Whole assignment's score, so the AI service can size each question by its share; null when unknown.
    private static decimal? AssignmentTotalScore(IEnumerable<decimal>? scores)
    {
        var total = scores?.Where(s => s > 0).Sum() ?? 0m;
        return total > 0 ? total : null;
    }

    private static Guid? ParseGuidNullable(object? obj)
    {
        if (obj is null) return null;
        if (obj is Guid g) return g == Guid.Empty ? null : g;
        if (obj is JsonElement elem)
        {
            if (elem.ValueKind == JsonValueKind.String && Guid.TryParse(elem.GetString(), out var parsedStr))
                return parsedStr == Guid.Empty ? null : parsedStr;
            return null;
        }
        var str = obj.ToString();
        if (!string.IsNullOrWhiteSpace(str) && Guid.TryParse(str, out var parsed))
            return parsed == Guid.Empty ? null : parsed;
        return null;
    }
    private static bool IsImageUrlOrBase64(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var trimmed = text.Trim();
        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        var ext = System.IO.Path.GetExtension(trimmed).ToLowerInvariant();
        return ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp";
    }

    #endregion
}

