using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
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

namespace TuteClass.Application.Services.EssayGrading;

public sealed class EssayGradingService(
    IAssignmentRepository assignmentRepository,
    IExamImportJobRepository examImportJobRepository,
    IOutboxRepository outboxRepository,
    IUnitOfWork unitOfWork,
    IEssayGradingAiClient essayGradingAiClient,
    IObjectStorageService objectStorageService,
    IServiceScopeFactory serviceScopeFactory,
    ILogger<EssayGradingService> logger) : IEssayGradingService
{
    private static readonly ConcurrentDictionary<Guid, BatchGradeJobStatusDto> BatchJobs = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public async Task<RubricDto> GenerateRubricAsync(GenerateRubricInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();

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
        string? coreConcept = null;
        string? finalAnswer = null;
        IReadOnlyList<string>? strategySteps = null;
        IReadOnlyList<string>? commonPitfalls = null;

        try
        {
            // Sanitize SessionInfo to satisfy AI Service Pydantic validation (requires non-null subject string & integer gradeLevel)
            int parsedGrade = 10;
            if (!string.IsNullOrWhiteSpace(input.SessionInfo?.GradeLevel))
            {
                var digits = System.Text.RegularExpressions.Regex.Match(input.SessionInfo.GradeLevel, @"\d+");
                if (digits.Success && int.TryParse(digits.Value, out var val))
                {
                    parsedGrade = val;
                }
            }

            var safeSessionInfo = new
            {
                subject = !string.IsNullOrWhiteSpace(input.SessionInfo?.Subject) ? input.SessionInfo.Subject : "Toán",
                gradeLevel = parsedGrade,
                grade_level = parsedGrade,
                className = input.SessionInfo?.ClassName ?? "Lớp 10",
                chapterTitle = input.SessionInfo?.ChapterTitle ?? "Toán học",
                lessonTitle = input.SessionInfo?.LessonTitle ?? "Bài tập tự luận",
                learningObjectives = input.SessionInfo?.LearningObjectives ?? ""
            };

            // Call AI Service (FastAPI / RAG) directly
            var aiRequest = new GenerateRubricAiRequest(
                QuestionContent: input.QuestionContent ?? string.Empty,
                MaxScore: maxScore,
                SessionInfo: safeSessionInfo,
                TeacherFeedback: input.TeacherFeedback,
                CurrentRubric: input.CurrentRubric,
                RawSolution: input.RawSolution,
                ExistingSolutionKey: input.ExistingSolutionKey);

            var aiResponse = await essayGradingAiClient.GenerateRubricAsync(aiRequest, cancellationToken);
            
            // Extract methods (prefer methods list if provided, fallback to single solutionMethod)
            var rawMethods = aiResponse.Methods ?? (aiResponse.SolutionMethod != null ? new[] { aiResponse.SolutionMethod } : Array.Empty<SolutionMethodAiDto>());
            var mappedMethods = new List<RubricMethodDto>();

            foreach (var m in rawMethods)
            {
                if (m.Checkpoints != null && m.Checkpoints.Count > 0)
                {
                    var methodSteps = MapCheckpointsToSteps(m.Checkpoints, maxScore);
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
                commonPitfalls = aiResponse.CommonPitfalls;

                logger.LogInformation("[GenerateRubric] Successfully generated {Count} steps ({MethodCount} methods) with Last-step Correction, TotalScore={Total}",
                    steps.Count, mappedMethods.Count, steps.Sum(s => s.MaxScore));
            }
            else
            {
                logger.LogWarning("[GenerateRubric] AI service returned empty checkpoints");
                throw new ServiceUnavailableException("AI Service không trả về dữ liệu Barem cho câu hỏi này.");
            }
        }
        catch (Exception ex) when (ex is not ServiceUnavailableException and not BadRequestException)
        {
            logger.LogError(ex, "[GenerateRubric] Failed to call AI service for rubric generation");
            throw new ServiceUnavailableException("Không thể kết nối đến AI Service để sinh Barem tự động.");
        }

        logger.LogDebug("[GenerateRubric] Final rubric produced {StepCount} steps. " +
            "Step scores: [{StepScores}]",
            steps.Count,
            string.Join(", ", steps.Select(s => $"Step{s.StepNumber}={s.MaxScore}")));

        var targetAssignmentId = input.AssignmentId ?? Guid.Empty;
        var rubricId = Guid.NewGuid();
        var rubric = new RubricDto(
            RubricId: rubricId,
            AssignmentId: targetAssignmentId,
            QuestionId: input.QuestionId,
            IsOfficial: false, // Default: AI-suggested draft
            SessionInfo: input.SessionInfo,
            Steps: steps,
            TotalScore: steps.Sum(s => s.MaxScore),
            UpdatedAt: DateTime.UtcNow,
            CoreConcept: coreConcept,
            FinalAnswer: finalAnswer,
            StrategySteps: strategySteps,
            CommonPitfalls: commonPitfalls,
            Methods: methods);

        logger.LogInformation(
            "[GenerateRubric] DONE — RubricId={RubricId}, StepCount={StepCount}, TotalScore={TotalScore}, IsOfficial={IsOfficial}",
            rubricId, steps.Count, rubric.TotalScore, rubric.IsOfficial);

        return rubric;
    }


    public async Task<RubricDto> SaveRubricAsync(SaveRubricInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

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

        var rubricId = input.RubricId.HasValue && input.RubricId.Value != Guid.Empty
            ? input.RubricId.Value
            : Guid.NewGuid();

        var totalScore = input.Steps.Sum(s => s.MaxScore);
        var rubric = new RubricDto(
            RubricId: rubricId,
            AssignmentId: input.AssignmentId,
            QuestionId: input.QuestionId,
            IsOfficial: input.IsOfficial,
            SessionInfo: input.SessionInfo,
            Steps: input.Steps,
            TotalScore: totalScore,
            UpdatedAt: DateTime.UtcNow,
            CoreConcept: input.CoreConcept,
            FinalAnswer: input.FinalAnswer,
            StrategySteps: input.StrategySteps,
            CommonPitfalls: input.CommonPitfalls,
            Methods: input.Methods);

        if (input.QuestionId.HasValue && input.QuestionId.Value != Guid.Empty && assignment.Questions != null)
        {
            var question = assignment.Questions.FirstOrDefault(q => q.QuestionId == input.QuestionId.Value);
            if (question != null)
            {
                question.Rubric = JsonSerializer.Serialize(rubric, JsonOptions);
                logger.LogInformation("[SaveRubric] Saved Rubric directly to AssignmentQuestion {QuestionId}", question.QuestionId);
            }
        }
        else if (assignment.Questions != null && assignment.Questions.Count == 1)
        {
            var singleQuestion = assignment.Questions.First();
            singleQuestion.Rubric = JsonSerializer.Serialize(rubric, JsonOptions);
            logger.LogInformation("[SaveRubric] Saved Rubric to single AssignmentQuestion {QuestionId}", singleQuestion.QuestionId);
        }

        if (totalScore > 0 && assignment.TotalScore is null or <= 0)
        {
            logger.LogDebug("[SaveRubric] Assignment TotalScore was {OldScore}; updated to {NewScore}",
                assignment.TotalScore, totalScore);
            assignment.TotalScore = totalScore;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);


        logger.LogInformation(
            "[SaveRubric] DONE — RubricId={RubricId}, AssignmentId={AssignmentId}, " +
            "IsOfficial={IsOfficial}, TotalScore={TotalScore}",
            rubricId, input.AssignmentId, input.IsOfficial, totalScore);

        return rubric;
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

        string? rawRubricJson = null;
        if (questionId.HasValue && questionId.Value != Guid.Empty && assignment.Questions != null)
        {
            var question = assignment.Questions.FirstOrDefault(q => q.QuestionId == questionId.Value);
            if (question != null && !string.IsNullOrWhiteSpace(question.Rubric))
            {
                rawRubricJson = question.Rubric;
            }
        }
        else if (assignment.Questions != null && assignment.Questions.Count == 1)
        {
            rawRubricJson = assignment.Questions.First().Rubric;
        }

        if (string.IsNullOrWhiteSpace(rawRubricJson))
        {
            logger.LogDebug("[GetRubric] No rubric found for AssignmentId={AssignmentId}, QuestionId={QuestionId}",
                assignmentId, questionId);
            return null;
        }

        try
        {
            var rubric = JsonSerializer.Deserialize<RubricDto>(rawRubricJson, JsonOptions);
            logger.LogDebug("[GetRubric] DONE — RubricId={RubricId}, IsOfficial={IsOfficial}, StepCount={StepCount}",
                rubric?.RubricId, rubric?.IsOfficial, rubric?.Steps?.Count ?? 0);
            return rubric;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[GetRubric] FAIL — Failed to parse rubric JSON for AssignmentId={AssignmentId}", assignmentId);
            return null;
        }
    }


    public async Task<ConfirmRubricResultDto> ConfirmAndRegradeAsync(ConfirmRubricInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        // Find assignment containing this rubric or match directly
        var assignment = await FindAssignmentByRubricIdAsync(input.RubricId, cancellationToken);
        if (assignment is null)
        {
            throw new KeyNotFoundException($"Rubric with ID '{input.RubricId}' was not found in any assignment.");
        }

        AssignmentQuestion? targetQuestion = null;
        RubricDto? existingRubric = null;

        if (assignment.Questions != null)
        {
            foreach (var q in assignment.Questions)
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
            UpdatedAt = DateTime.UtcNow
        };

        targetQuestion.Rubric = JsonSerializer.Serialize(updatedRubric, JsonOptions);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        // Sync official rubric to AI Service Knowledge Base (pgvector RAG)
        var targetQuestionId = targetQuestion.QuestionId.ToString();

        _ = essayGradingAiClient.IngestOfficialRubricAsync(
            new IngestOfficialRubricAiRequest(
                QuestionId: targetQuestionId,
                RawProblem: assignment.Title ?? assignment.Description ?? string.Empty,
                IsOfficial: true,
                Rubric: updatedRubric),
            cancellationToken);




        Guid? batchJobId = null;
        if (input.ApplyRegrade)
        {
            var job = await StartBatchGradeJobAsync(new StartBatchGradeJobInput(assignment.AssignmentId, IsRegrade: true), cancellationToken);
            batchJobId = job.JobId;
        }

        logger.LogInformation("Locked Rubric {RubricId} as official. ApplyRegrade={ApplyRegrade}, JobId={JobId}",
            input.RubricId, input.ApplyRegrade, batchJobId);


        return new ConfirmRubricResultDto(
            RubricId: input.RubricId,
            IsOfficial: true,
            RegradeTriggered: input.ApplyRegrade,
            BatchJobId: batchJobId,
            Message: input.ApplyRegrade
                ? "Barem đã được chốt chính thức. Hệ thống đang tiến hành chấm lại bài nộp của cả lớp dưới nền."
                : "Barem đã được chốt chính thức thành công.");
    }

    public async Task<OcrProcessResultDto> ProcessOcrAsync(OcrProcessInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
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
        catch (Exception ex) when (ex is not ServiceUnavailableException and not BadRequestException)
        {
            logger.LogError(ex, "[ProcessOcr] Failed to process OCR via AI Service for image {ImageUrl}", input.ImageUrl);
            throw new ServiceUnavailableException("Không thể nhận diện chữ viết tay/OCR từ hình ảnh bài làm của học sinh.");
        }

        return new OcrProcessResultDto(
            ExtractedText: string.Empty,
            StudentSteps: [],
            Confidence: 0.0m);
    }

    public async Task<StudentSubmissionResultDto> SubmitStudentAnswerAsync(StudentSubmissionInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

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

    public async Task<SingleQuestionEvaluationResultDto> EvaluateSingleQuestionAsync(
        EvaluateSingleQuestionInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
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
                logger.LogWarning(ex, "[EvaluateSingle] OCR processing failed for image; proceeding with raw text fallback");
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

        // 1. Resolve Target MaxScore for this question
        decimal targetMaxScore = 10.0m;
        if (input.MaxScore.HasValue && input.MaxScore.Value > 0)
        {
            targetMaxScore = input.MaxScore.Value;
        }
        else if (rubric is not null && rubric.TotalScore > 0)
        {
            targetMaxScore = rubric.TotalScore;
        }
        else if (input.AssignmentId.HasValue && input.QuestionId.HasValue)
        {
            var assignment = await assignmentRepository.GetAssignmentByIdAsync(input.AssignmentId.Value, includeQuestions: true, false, cancellationToken);
            var question = assignment?.Questions?.FirstOrDefault(q => q.QuestionId == input.QuestionId.Value);
            if (question != null && question.Score > 0)
            {
                targetMaxScore = question.Score;
            }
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

            hasOfficialRubric = false;
            warning = $"Chưa có Barem chính thức. AI đang tạm dùng kiến thức từ [{lessonName}] để chấm";
        }
        else
        {
            // Ensure existing rubric steps scale to targetMaxScore if needed with Last-step Correction
            var currentTotal = rubric.Steps.Sum(s => s.MaxScore);
            if (currentTotal > 0 && Math.Abs(currentTotal - targetMaxScore) > 0.001m && rubric.Steps.Count > 0)
            {
                var ratio = targetMaxScore / currentTotal;
                var scaledSteps = new List<RubricStepDto>();
                decimal accumulatedScore = 0.0m;

                for (int i = 0; i < rubric.Steps.Count; i++)
                {
                    var s = rubric.Steps[i];
                    decimal stepScore;
                    if (i == rubric.Steps.Count - 1)
                    {
                        stepScore = Math.Round(targetMaxScore - accumulatedScore, 2);
                    }
                    else
                    {
                        stepScore = Math.Round(s.MaxScore * ratio, 2);
                        accumulatedScore += stepScore;
                    }

                    scaledSteps.Add(new RubricStepDto(
                        StepNumber: s.StepNumber,
                        Description: s.Description,
                        MaxScore: stepScore,
                        SolutionKey: s.SolutionKey,
                        Criteria: s.Criteria));
                }

                rubric = rubric with { Steps = scaledSteps, TotalScore = targetMaxScore };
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

        try
        {
            var referenceMethodPayload = rubric != null && rubric.Steps.Count > 0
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
            var evalResult = aiGradingResponse.Result;

            totalAwarded = evalResult?.SuggestedScore ?? 0.0m;

            if (evalResult?.StepEvaluations != null && evalResult.StepEvaluations.Count > 0)
            {
                foreach (var eval in evalResult.StepEvaluations)
                {
                    var matchedStep = rubric?.Steps?.FirstOrDefault(s => s.StepNumber == eval.StepIndex);
                    var stepMaxScore = matchedStep?.MaxScore ?? eval.Deduction;

                    stepResults.Add(new StepEvaluationResultDto(
                        StepNumber: eval.StepIndex,
                        Description: matchedStep?.Description ?? eval.Feedback ?? $"Bước {eval.StepIndex}",
                        MaxScore: stepMaxScore,
                        AwardedScore: Math.Max(0.0m, stepMaxScore - eval.Deduction),
                        Status: eval.Status ?? "passed",
                        Feedback: eval.Feedback ?? string.Empty,
                        ConsequentialError: eval.ConsequentialError,
                        IsFirstMeaningfulError: eval.IsFirstMeaningfulError));
                }
            }
            else
            {
                // Fallback to rubric steps layout if step_evaluations empty
                foreach (var step in rubric?.Steps ?? [])
                {
                    stepResults.Add(new StepEvaluationResultDto(
                        StepNumber: step.StepNumber,
                        Description: step.Description,
                        MaxScore: step.MaxScore,
                        AwardedScore: step.MaxScore,
                        Status: "passed",
                        Feedback: "Hoàn thành bước này."));
                }
            }

            detectedAlternativeMethod = string.Equals(evalResult?.DetectedMethodName, "ALTERNATIVE", StringComparison.OrdinalIgnoreCase);

            // Construct general feedback strictly from AI Service data
            var aiComments = new List<string>();

            if (evalResult?.TeacherReviewReasons != null && evalResult.TeacherReviewReasons.Count > 0)
            {
                aiComments.AddRange(evalResult.TeacherReviewReasons.Where(r => !string.IsNullOrWhiteSpace(r)));
            }

            var failedStepFeedbacks = evalResult?.StepEvaluations?
                .Where(s => !string.IsNullOrWhiteSpace(s.Feedback) && s.Deduction > 0m)
                .Select(s => $"Bước {s.StepIndex}: {s.Feedback}")
                .ToList();

            if (failedStepFeedbacks != null && failedStepFeedbacks.Count > 0)
            {
                aiComments.AddRange(failedStepFeedbacks);
            }

            if (aiComments.Count > 0)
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
        catch (Exception ex) when (ex is not ServiceUnavailableException and not BadRequestException)
        {
            logger.LogError(ex, "[EvaluateSingle] Failed to evaluate via AI Python Service");
            throw new ServiceUnavailableException("Không thể kết nối đến AI Service để chấm bài tự luận.");
        }

        var maxPossible = targetMaxScore;
        totalAwarded = Math.Clamp(totalAwarded, 0.0m, maxPossible);

        if (detectedAlternativeMethod)
        {
            generalFeedback = $"[Cách giải sáng tạo/khác barem]: Học sinh vận dụng phương pháp giải khác chuẩn xác. {generalFeedback}";
        }

        // 3. Persist AI evaluation result to DB (AiSuggestedScore & AiFeedbackJson)
        if (input.AssignmentId.HasValue && input.QuestionId.HasValue)
        {
            try
            {
                var attempts = await assignmentRepository.GetAttemptsByAssignmentIdAsync(input.AssignmentId.Value, includeDetails: true, cancellationToken);
                var activeAttempt = attempts.FirstOrDefault();
                if (activeAttempt != null)
                {
                    var studentAnswer = activeAttempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == input.QuestionId.Value);
                    var aiFeedbackSerialized = JsonSerializer.Serialize(stepResults, JsonOptions);

                    if (studentAnswer == null)
                    {
                        studentAnswer = new StudentAnswer
                        {
                            AnswerId = Guid.NewGuid(),
                            AttemptId = activeAttempt.AttemptId,
                            QuestionId = input.QuestionId.Value,
                            AnswerText = studentAnswerText,
                            AiSuggestedScore = Math.Round(totalAwarded, 2),
                            AiFeedbackJson = aiFeedbackSerialized,
                            Score = Math.Round(totalAwarded, 2),
                            Feedback = generalFeedback,
                            GradingStatus = "AI_SUGGESTED",
                            CreatedAt = DateTime.UtcNow
                        };
                        await assignmentRepository.AddStudentAnswerAsync(studentAnswer, cancellationToken);
                        activeAttempt.StudentAnswers.Add(studentAnswer);
                    }
                    else
                    {
                        studentAnswer.AiSuggestedScore = Math.Round(totalAwarded, 2);
                        studentAnswer.AiFeedbackJson = aiFeedbackSerialized;

                        if (string.IsNullOrWhiteSpace(studentAnswer.AnswerText) || IsImageUrlOrBase64(studentAnswer.AnswerText))
                        {
                            studentAnswer.AnswerText = studentAnswerText;
                        }

                        // Only override official Score & Feedback if Teacher hasn't explicitly graded it yet
                        if (!string.Equals(studentAnswer.GradingStatus, "TEACHER_GRADED", StringComparison.OrdinalIgnoreCase))
                        {
                            studentAnswer.Score = studentAnswer.AiSuggestedScore;
                            studentAnswer.Feedback = generalFeedback;
                            studentAnswer.GradingStatus = "AI_SUGGESTED";
                        }

                        assignmentRepository.UpdateStudentAnswer(studentAnswer);
                    }

                    await unitOfWork.SaveChangesAsync(cancellationToken);
                    logger.LogInformation("[EvaluateSingle] Successfully persisted AI evaluation result to StudentAnswer in DB");
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "[EvaluateSingle] Failed to persist AI evaluation to DB (non-fatal)");
            }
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
            StepResults: stepResults);
    }

    public async Task<SubmissionEvaluationResultDto> GradeSubmissionAsync(GradeSubmissionInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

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

        // Find essay questions
        var essayQuestions = assignment.Questions
            .Where(q => string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
            .OrderBy(q => q.OrderIndex)
            .ToList();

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
                    sa.Score = eval.Score;
                    sa.Feedback = eval.GeneralFeedback;
                    assignmentRepository.UpdateStudentAnswer(sa);
                }
            }
        }

        if (submission is not null)
        {
            submission.Status = "Graded";
            submission.AIReview = JsonSerializer.Serialize(evaluatedQuestions, JsonOptions);
            submission.TeacherFeedback = $"AI đã chấm xong. Điểm đạt: {totalScore}/{maxScore}";
            assignmentRepository.UpdateSubmission(submission);
        }

        if (attempt is not null)
        {
            attempt.Score = totalScore;
            attempt.Status = AttemptStatuses.Graded;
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

        logger.LogInformation(
            "[BatchGrade] START — AssignmentId={AssignmentId}, IsRegrade={IsRegrade}",
            input.AssignmentId, input.IsRegrade);

        var assignment = await assignmentRepository.GetAssignmentByIdAsync(input.AssignmentId, includeQuestions: true, false, cancellationToken);
        if (assignment is null)
        {
            logger.LogWarning("[BatchGrade] FAIL — Assignment {AssignmentId} NOT FOUND", input.AssignmentId);
            throw new KeyNotFoundException($"Assignment '{input.AssignmentId}' not found.");
        }

        var attempts = await assignmentRepository.GetAttemptsByAssignmentIdAsync(
            input.AssignmentId, includeDetails: true, cancellationToken);

        var targetAttempts = (attempts ?? [])
            .Where(at => at.Status is AttemptStatuses.Submitted or AttemptStatuses.InProgress
                || (input.IsRegrade && at.Status == AttemptStatuses.Graded))
            .ToList();

        var essayQuestions = assignment.Questions
            .Where(q => string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var totalCount = targetAttempts.Count > 0 ? targetAttempts.Count : 1;
        var jobId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        logger.LogInformation(
            "[BatchGrade] Dispatching for {AttemptCount} attempts with {EssayCount} essay questions each",
            targetAttempts.Count, essayQuestions.Count);

        // Dispatch one Outbox message per submission. Each message contains all essay questions for that attempt.
        var totalMessages = 0;
        if (targetAttempts.Count > 0 && essayQuestions.Count > 0)
        {
            foreach (var attempt in targetAttempts)
            {
                var questionItems = new List<SubmissionEssayGradingQuestionItem>();

                foreach (var essayQ in essayQuestions)
                {
                    var studentAnswer = attempt.StudentAnswers?.FirstOrDefault(a => a.QuestionId == essayQ.QuestionId);
                    var answerText = studentAnswer?.AnswerText ?? string.Empty;

                    var steps = new List<EssayGradingStudentWorkStep>
                    {
                        new(StepIndex: 1, RawText: answerText, LatexContent: answerText, Confidence: 1.0m)
                    };

                    object? referenceMethodPayload = null;
                    if (!string.IsNullOrWhiteSpace(essayQ.Rubric))
                    {
                        try
                        {
                            using var doc = JsonDocument.Parse(essayQ.Rubric);
                            var root = doc.RootElement;

                            // 1. If JSON already has "checkpoints" array
                            if (root.ValueKind == JsonValueKind.Object &&
                                (root.TryGetProperty("checkpoints", out var checkpointsEl) || root.TryGetProperty("Checkpoints", out checkpointsEl)))
                            {
                                referenceMethodPayload = JsonSerializer.Deserialize<object>(essayQ.Rubric);
                            }
                            // 2. Otherwise parse as standard RubricDto
                            else
                            {
                                var parsedRubric = JsonSerializer.Deserialize<RubricDto>(
                                    essayQ.Rubric,
                                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

                                if (parsedRubric?.Steps != null && parsedRubric.Steps.Count > 0)
                                {
                                    referenceMethodPayload = new
                                    {
                                        checkpoints = parsedRubric.Steps.Select(s => new
                                        {
                                            step_order = s.StepNumber,
                                            name = s.Description,
                                            expected_outcome = s.SolutionKey ?? s.Description,
                                            max_score = s.MaxScore,
                                            criteria = s.Criteria ?? s.Description
                                        }).ToList()
                                    };
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            logger.LogWarning(ex, "[BatchGrade] Failed to parse question Rubric JSON for QuestionId={QuestionId}", essayQ.QuestionId);
                        }
                    }

                    questionItems.Add(new SubmissionEssayGradingQuestionItem(
                        QuestionId: essayQ.QuestionId.ToString(),
                        MaxPossibleScore: essayQ.Score,
                        QuestionText: essayQ.Content,
                        StudentWork: new EssayGradingStudentWork(
                            SubmissionId: attempt.AttemptId.ToString(),
                            QuestionId: essayQ.QuestionId.ToString(),
                            OverallOcrConfidence: 1.0m,
                            Steps: steps),
                        Rubric: essayQ.Rubric,
                        ReferenceMethod: referenceMethodPayload));
                }

                if (questionItems.Count == 0)
                {
                    continue;
                }

                var queueMessage = new SubmissionEssayGradingQueueMessage(
                    SchemaVersion: 1,
                    MessageId: Guid.NewGuid(),
                    JobId: jobId,
                    JobType: "ai.submission.grading",
                    AssignmentId: input.AssignmentId,
                    SubmissionId: attempt.AttemptId.ToString(),
                    Subject: assignment.Class?.Subject?.SubjectName ?? "Toán",
                    Grade: null,
                    Questions: questionItems);

                var outboxMessage = new OutboxMessage
                {
                    Id = Guid.NewGuid(),
                    EventType = "EssayGradingRequested",
                    AggregateId = attempt.AttemptId.ToString(),
                    Payload = EssayGradingAiContract.Serialize(queueMessage),
                    Status = OutboxMessageStatus.Pending,
                    CreatedAt = now
                };

                await outboxRepository.AddAsync(outboxMessage, cancellationToken);
                totalMessages++;
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation(
            "[BatchGrade] Dispatched {TotalMessages} Outbox messages for JobId={JobId}, AssignmentId={AssignmentId}",
            totalMessages, jobId, input.AssignmentId);

        var initialStatus = new BatchGradeJobStatusDto(
            JobId: jobId,
            AssignmentId: input.AssignmentId,
            Status: totalMessages > 0 ? "PROCESSING" : "COMPLETED",
            CompletedCount: 0,
            TotalCount: totalCount,
            ProgressPercentage: 0,
            StartedAt: now,
            CompletedAt: totalMessages == 0 ? now : null);

        BatchJobs[jobId] = initialStatus;

        if (totalMessages > 0)
        {
            // Poll DB every 3s to count truly graded attempts for accurate progress
            _ = Task.Run(async () =>
            {
                try
                {
                    var deadline = DateTime.UtcNow.AddMinutes(30);
                    while (DateTime.UtcNow < deadline)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(3));

                        using var scope = serviceScopeFactory.CreateScope();
                        var repo = scope.ServiceProvider.GetRequiredService<IAssignmentRepository>();
                        var latestAttempts = await repo.GetAttemptsByAssignmentIdAsync(
                            input.AssignmentId, includeDetails: false, CancellationToken.None);

                        var gradedCount = latestAttempts.Count(at => at.Status == AttemptStatuses.Graded);
                        var pct = (int)Math.Round((double)gradedCount / totalCount * 100);
                        var isCompleted = gradedCount >= totalCount;

                        BatchJobs[jobId] = initialStatus with
                        {
                            CompletedCount = gradedCount,
                            ProgressPercentage = Math.Min(pct, 100),
                            Status = isCompleted ? "COMPLETED" : "PROCESSING",
                            CompletedAt = isCompleted ? DateTime.UtcNow : null
                        };

                        logger.LogDebug("[BatchGrade] Job {JobId} DB poll: {Graded}/{Total} graded", jobId, gradedCount, totalCount);

                        if (isCompleted) break;
                    }

                    logger.LogInformation(
                        "[BatchGrade] COMPLETED — JobId={JobId}, AssignmentId={AssignmentId}, Total={Total}",
                        jobId, input.AssignmentId, totalCount);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "[BatchGrade] FAILED polling — JobId={JobId}, Error={Error}", jobId, ex.Message);
                    BatchJobs[jobId] = initialStatus with { Status = "FAILED" };
                }
            });
        }

        return initialStatus;
    }

    public Task<BatchGradeJobStatusDto?> GetBatchJobStatusAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        BatchJobs.TryGetValue(jobId, out var status);
        return Task.FromResult(status);
    }

    public Task<BatchGradeJobStatusDto> CreateJobStatusAsync(Guid assignmentId, int totalSubmissionsQueued, CancellationToken cancellationToken = default)
    {
        var jobId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var totalCount = totalSubmissionsQueued > 0 ? totalSubmissionsQueued : 1;

        var initialStatus = new BatchGradeJobStatusDto(
            JobId: jobId,
            AssignmentId: assignmentId,
            Status: totalSubmissionsQueued > 0 ? "PROCESSING" : "COMPLETED",
            CompletedCount: 0,
            TotalCount: totalCount,
            ProgressPercentage: 0,
            StartedAt: now,
            CompletedAt: totalSubmissionsQueued == 0 ? now : null);

        BatchJobs[jobId] = initialStatus;

        if (totalSubmissionsQueued > 0)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    var deadline = DateTime.UtcNow.AddMinutes(30);
                    while (DateTime.UtcNow < deadline)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(3));

                        using var scope = serviceScopeFactory.CreateScope();
                        var repo = scope.ServiceProvider.GetRequiredService<IAssignmentRepository>();
                        var latestAttempts = await repo.GetAttemptsByAssignmentIdAsync(
                            assignmentId, includeDetails: false, CancellationToken.None);

                        var gradedCount = latestAttempts.Count(at => at.Status == AttemptStatuses.Graded);
                        var pct = (int)Math.Round((double)gradedCount / totalCount * 100);
                        var isCompleted = gradedCount >= totalCount;

                        BatchJobs[jobId] = initialStatus with
                        {
                            CompletedCount = gradedCount,
                            ProgressPercentage = Math.Min(pct, 100),
                            Status = isCompleted ? "COMPLETED" : "PROCESSING",
                            CompletedAt = isCompleted ? DateTime.UtcNow : null
                        };

                        logger.LogDebug("[BatchGrade] Job {JobId} DB poll: {Graded}/{Total} graded", jobId, gradedCount, totalCount);

                        if (isCompleted) break;
                    }

                    logger.LogInformation(
                        "[BatchGrade] COMPLETED — JobId={JobId}, AssignmentId={AssignmentId}, Total={Total}",
                        jobId, assignmentId, totalCount);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "[BatchGrade] FAILED polling — JobId={JobId}", jobId);
                    BatchJobs[jobId] = initialStatus with { Status = "FAILED" };
                }
            });
        }

        return Task.FromResult(initialStatus);
    }

    public async Task<PublishGradesResultDto> PublishGradesAsync(PublishGradesInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        logger.LogInformation("[PublishGrades] START — AssignmentId={AssignmentId}", input.AssignmentId);

        var submissions = await assignmentRepository.GetSubmissionsByAssignmentAsync(input.AssignmentId, cancellationToken);
        var attempts = await assignmentRepository.GetAttemptsByAssignmentAsync(input.AssignmentId, false, cancellationToken);

        logger.LogDebug("[PublishGrades] Found {SubCount} submissions, {AttCount} attempts",
            submissions.Count, attempts.Count);

        int count = 0;
        foreach (var sub in submissions)
        {
            sub.Status = "PUBLISHED";
            assignmentRepository.UpdateSubmission(sub);
            count++;
        }

        foreach (var att in attempts)
        {
            if (att.Status == AttemptStatuses.Graded)
            {
                att.Status = AttemptStatuses.Graded; // Remains graded/published
                count++;
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "[PublishGrades] DONE — AssignmentId={AssignmentId}, PublishedCount={Count}",
            input.AssignmentId, count);

        return new PublishGradesResultDto(
            AssignmentId: input.AssignmentId,
            PublishedCount: count,
            PublishedAt: DateTime.UtcNow);
    }

    #region Private Helper Methods

    private static List<RubricStepDto> MapCheckpointsToSteps(
        IReadOnlyList<SemanticCheckpointAiDto> checkpoints,
        decimal maxScore)
    {
        var generatedSteps = new List<RubricStepDto>();
        if (checkpoints == null || checkpoints.Count == 0) return generatedSteps;

        bool aiCalculatedScores = checkpoints.All(c => c.MaxScore.HasValue && c.MaxScore.Value > 0);

        if (aiCalculatedScores)
        {
            for (int i = 0; i < checkpoints.Count; i++)
            {
                var c = checkpoints[i];
                var stepName = !string.IsNullOrWhiteSpace(c.Name) ? c.Name : (!string.IsNullOrWhiteSpace(c.Description) ? c.Description : $"Bước {c.StepOrder}");
                var solution = !string.IsNullOrWhiteSpace(c.ExpectedOutcome) ? c.ExpectedOutcome : c.SolutionKey;

                generatedSteps.Add(new RubricStepDto(
                    StepNumber: c.StepOrder > 0 ? c.StepOrder : i + 1,
                    Description: stepName,
                    MaxScore: c.MaxScore!.Value,
                    SolutionKey: solution,
                    Criteria: c.Criteria ?? stepName));
            }

            return generatedSteps;
        }

        var rawTotal = checkpoints.Sum(c => (c.RelativeWeight.HasValue && c.RelativeWeight.Value > 0) ? c.RelativeWeight.Value
            : ((c.MaxScore.HasValue && c.MaxScore.Value > 0) ? c.MaxScore.Value : 1.0m));
        var ratio = maxScore / (rawTotal > 0 ? rawTotal : checkpoints.Count);
        decimal accumulatedScore = 0.0m;

        for (int i = 0; i < checkpoints.Count; i++)
        {
            var c = checkpoints[i];
            var stepName = !string.IsNullOrWhiteSpace(c.Name) ? c.Name : (!string.IsNullOrWhiteSpace(c.Description) ? c.Description : $"Bước {c.StepOrder}");
            var solution = !string.IsNullOrWhiteSpace(c.ExpectedOutcome) ? c.ExpectedOutcome : c.SolutionKey;

            decimal stepScore;
            if (i == checkpoints.Count - 1)
            {
                stepScore = Math.Round(maxScore - accumulatedScore, 2);
            }
            else
            {
                var raw = (c.RelativeWeight.HasValue && c.RelativeWeight.Value > 0) ? c.RelativeWeight.Value
                    : ((c.MaxScore.HasValue && c.MaxScore.Value > 0) ? c.MaxScore.Value : 1.0m);
                stepScore = Math.Round(raw * ratio, 2);
                accumulatedScore += stepScore;
            }

            generatedSteps.Add(new RubricStepDto(
                StepNumber: c.StepOrder > 0 ? c.StepOrder : i + 1,
                Description: stepName,
                MaxScore: stepScore,
                SolutionKey: solution,
                Criteria: c.Criteria ?? stepName));
        }

        return generatedSteps;
    }



    private async Task<Assignment?> FindAssignmentByRubricIdAsync(Guid rubricId, CancellationToken cancellationToken)
    {
        var targetStr = rubricId.ToString();
        var publishedExams = await assignmentRepository.GetPublishedExamsForStudentAsync(Guid.Empty, cancellationToken);
        var match = publishedExams.FirstOrDefault(a => a.Questions != null && a.Questions.Any(q => !string.IsNullOrWhiteSpace(q.Rubric) && q.Rubric.Contains(targetStr)));
        if (match is not null) return match;

        return await assignmentRepository.GetAssignmentByIdAsync(rubricId, includeQuestions: true, asNoTracking: false, cancellationToken);
    }

    public async Task<BatchRubricGenerateResultDto> GenerateRubricsBatchAsync(
        BatchRubricGenerateInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        Guid? parsedJobId = ParseGuidNullable(input.JobId);
        Guid? parsedAssignmentId = ParseGuidNullable(input.AssignmentId);
        var parsedQuestionIds = input.QuestionIds?
            .Select(ParseGuidNullable)
            .Where(g => g.HasValue)
            .Select(g => g!.Value)
            .ToList();

        if (!parsedJobId.HasValue && !parsedAssignmentId.HasValue)
        {
            throw new BadRequestException("Phải cung cấp JobId hoặc AssignmentId để tạo Barem hàng loạt.");
        }

        var batchJobId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var questionsToProcess = new List<(Guid QuestionId, string Content, decimal Score)>();

        string? batchSubject = "Toán";
        int batchGrade = 10;
        string? batchTopic = null;

        if (parsedJobId.HasValue)
        {
            var job = await examImportJobRepository.GetByIdAsync(parsedJobId.Value, asNoTracking: true, cancellationToken);
            if (job is null || job.IsDeleted)
            {
                throw new NotFoundException("Không tìm thấy tiến trình nhập đề thi.");
            }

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

            if (parsedQuestionIds != null && parsedQuestionIds.Count > 0)
            {
                essayQuestions = essayQuestions
                    .Where(q => parsedQuestionIds.Contains(q.QuestionId))
                    .ToList();
            }

            questionsToProcess.AddRange(essayQuestions.Select(q => (q.QuestionId, q.Content, q.Score)));
        }

        else if (parsedAssignmentId.HasValue)
        {
            var assignment = await assignmentRepository.GetAssignmentByIdAsync(
                parsedAssignmentId.Value, includeQuestions: true, asNoTracking: true, cancellationToken);
            if (assignment is null || assignment.IsDeleted)
            {
                throw new NotFoundException("Không tìm thấy bài thi.");
            }

            batchTopic = assignment.Title;

            var essayQuestions = assignment.Questions
                .Where(q => string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (parsedQuestionIds != null && parsedQuestionIds.Count > 0)
            {
                essayQuestions = essayQuestions
                    .Where(q => parsedQuestionIds.Contains(q.QuestionId))
                    .ToList();
            }

            questionsToProcess.AddRange(essayQuestions.Select(q => (q.QuestionId, q.Content, q.Score)));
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
            topic = batchTopic,
            questions = questionsToProcess.Select(item => new
            {
                questionId = item.QuestionId,
                questionContent = item.Content,
                maxScore = item.Score
            }).ToList()
        };

        var outboxMessage = new OutboxMessage
        {
            Id = Guid.NewGuid(),
            EventType = "RubricBatchGenerateRequested",
            AggregateId = (parsedJobId ?? parsedAssignmentId ?? batchJobId).ToString(),
            Payload = JsonSerializer.Serialize(payloadObj, JsonOptions),
            Status = OutboxMessageStatus.Pending,
            CreatedAt = now
        };

        await outboxRepository.AddAsync(outboxMessage, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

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

    private static Guid? ParseGuidNullable(object? obj)
    {
        if (obj is null) return null;
        if (obj is Guid g) return g;
        if (obj is JsonElement elem)
        {
            if (elem.ValueKind == JsonValueKind.String && Guid.TryParse(elem.GetString(), out var parsedStr))
                return parsedStr;
            return null;
        }
        var str = obj.ToString();
        if (!string.IsNullOrWhiteSpace(str) && Guid.TryParse(str, out var parsed))
            return parsed;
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
