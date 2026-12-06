using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Analytics.Models;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Entities.Analytics;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Analytics;

public sealed class StudentAssessmentService(
    IClassRepository classRepository,
    IUserRepository userRepository,
    IAnalyticsRepository analyticsRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IStudentAssessmentCommentAiClient? commentAiClient,
    StudentAssessmentServiceV2 assessmentV2,
    AiInputProjector aiInputProjector,
    IOptions<AssessmentPipelineOptions> pipelineOptions,
    ILogger<StudentAssessmentService> logger,
    TuteClass.Application.Services.AiCredits.IAiCreditService? aiCredits = null,
    StudentInsightMonthlyRefreshService? insightRefresh = null,
    IClassInsightReviewQueue? classReviewQueue = null) : IStudentAssessmentService
{
    private AssessmentPipelineOptions Options => pipelineOptions.Value;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<StudentOverviewDto> GetOverviewAsync(
        Guid classId,
        Guid studentId,
        string? fromDate = null,
        string? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var (classEntity, _) = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        await EnsureStudentInClassAsync(classId, studentId, cancellationToken);
        var (fromUtc, toExclusive) = StudentAssessmentMapping.ParseDateRange(fromDate, toDate);

        if (Options.UsePipelineV2)
        {
            var scope = new AssessmentScope(
                classId, studentId, classEntity.SubjectId, fromUtc, toExclusive);
            var (analytics, assessment, _) = await assessmentV2.EvaluateAsync(scope, cancellationToken);
            var overviewRequest = aiInputProjector.BuildRequest(
                assessment, analytics, AIInsightScope.OVERVIEW);
            var hash = aiInputProjector.ComputeCanonicalHash(overviewRequest);
            var highlightsRequest = aiInputProjector.BuildRequest(
                assessment, analytics, AIInsightScope.HIGHLIGHTS);
            var highlightHash = aiInputProjector.ComputeCanonicalHash(highlightsRequest);
            var comment = await analyticsRepository.GetAssessmentCommentAsync(
                studentId, classEntity.SubjectId, cancellationToken);
            OverviewSavedCommentDto? saved = comment is null
                ? null
                : new OverviewSavedCommentDto(
                    comment.InputHash,
                    comment.GeneratedAt,
                    DeserializeOutput(comment.OutputJson));
            // Latest saved review regardless of date range, so it survives closing/reopening the
            // popup and day changes. FE compares its InputHash with AiInputHash to flag "stale".
            var savedInsights = await assessmentV2.TryGetLatestInsightsAsync(
                scope, AIInsightScope.OVERVIEW, cancellationToken);
            var savedHighlightInsights = await assessmentV2.TryGetLatestInsightsAsync(
                scope, AIInsightScope.HIGHLIGHTS, cancellationToken);
            return AssessmentV2Projection.ToOverview(
                analytics, assessment, hash, saved, savedInsights, savedHighlightInsights, highlightHash);
        }

        var profile = await ComputeProfileAsync(
            classEntity, studentId, fromUtc, toExclusive, cancellationToken);
        await MaybeShadowCompareAsync(classEntity, studentId, fromUtc, toExclusive, profile, cancellationToken);
        var aiInputHash = StudentAssessmentCalculator.ComputeInputHash(profile.AiInput);
        var legacyComment = await analyticsRepository.GetAssessmentCommentAsync(
            studentId, classEntity.SubjectId, cancellationToken);
        OverviewSavedCommentDto? legacySaved = legacyComment is null
            ? null
            : new OverviewSavedCommentDto(
                legacyComment.InputHash,
                legacyComment.GeneratedAt,
                DeserializeOutput(legacyComment.OutputJson));
        var reviewScope = new AssessmentScope(classId, studentId, classEntity.SubjectId, fromUtc, toExclusive);
        var legacySavedInsights = await assessmentV2.TryGetLatestInsightsAsync(
            reviewScope, AIInsightScope.OVERVIEW, cancellationToken);
        var legacySavedHighlightInsights = await assessmentV2.TryGetLatestInsightsAsync(
            reviewScope, AIInsightScope.HIGHLIGHTS, cancellationToken);
        // "Nhận xét" always saves V2 insights, fingerprinted with the V2 hash. Comparing them
        // with the legacy hash said "Đã có dữ liệu mới" forever, so use the V2 hashes for them.
        string? highlightInputHash = null;
        if (legacySavedInsights is not null || legacySavedHighlightInsights is not null)
        {
            var (v2Analytics, v2Assessment, _) = await assessmentV2.EvaluateAsync(reviewScope, cancellationToken);
            if (legacySavedInsights is not null)
            {
                aiInputHash = aiInputProjector.ComputeCanonicalHash(
                    aiInputProjector.BuildRequest(v2Assessment, v2Analytics, AIInsightScope.OVERVIEW));
            }
            highlightInputHash = aiInputProjector.ComputeCanonicalHash(
                aiInputProjector.BuildRequest(v2Assessment, v2Analytics, AIInsightScope.HIGHLIGHTS));
        }

        return new StudentOverviewDto(
            profile.AverageScoreOn10,
            StudentAssessmentMapping.MapAcademicLevelOrNull(profile.GradeBand, profile.GradedAssignmentCount),
            StudentAssessmentMapping.MapTrendCode(profile.SubjectTrend),
            StudentAssessmentMapping.ScoreDeltaOn10(profile.SubjectTrend),
            profile.Strengths.Select(s => new TopicRateDto(s.Text, StudentAssessmentMapping.ToCorrectRate(s.RatioPercent))).ToList(),
            profile.Weaknesses.Select(s => new TopicRateDto(s.Text, StudentAssessmentMapping.ToCorrectRate(s.RatioPercent))).ToList(),
            profile.ScoreSeries.Select(p => new OverviewPointDto(p.AssignmentId, p.Title, p.SubmittedAt, p.ScoreOn10)).ToList(),
            aiInputHash,
            legacySaved,
            SavedInsights: legacySavedInsights,
            SavedHighlightInsights: legacySavedHighlightInsights,
            HighlightInputHash: highlightInputHash);
    }

    public async Task<AssignmentAnalysisDto> GetAssignmentAnalysisAsync(
        Guid classId,
        Guid studentId,
        Guid assignmentId,
        CancellationToken cancellationToken = default)
    {
        var (classEntity, _) = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        await EnsureStudentInClassAsync(classId, studentId, cancellationToken);

        string? teacherComment;
        var attempt = (await analyticsRepository.GetGradedAttemptsForStudentClassAsync(
                studentId, classId, null, null, cancellationToken))
            .FirstOrDefault(a => a.AssignmentId == assignmentId);
        teacherComment = string.IsNullOrWhiteSpace(attempt?.TeacherFeedback)
            ? null
            : attempt!.TeacherFeedback.Trim();

        if (Options.UsePipelineV2)
        {
            var scope = new AssessmentScope(
                classId, studentId, classEntity.SubjectId, null, null);
            var (analytics, _, dataset) = await assessmentV2.EvaluateAsync(scope, cancellationToken);
            var projected = AssessmentV2Projection.ToAssignmentAnalysis(
                dataset, analytics, assignmentId, teacherComment);
            if (projected is null)
            {
                throw new ConflictException("Bài chưa được chấm hoặc học viên chưa có bài làm đã chấm.");
            }

            return projected with
            {
                ThinkingLevels = EnsureThinkingLevels(projected.ThinkingLevels)
            };
        }

        var assignments = await LoadAssignmentInputsAsync(classId, studentId, null, null, cancellationToken);
        var breakdown = StudentAssessmentCalculator.BuildAssignmentBreakdown(assignments, assignmentId);
        if (breakdown is null)
        {
            // Distinguish ungraded vs missing: if assignment exists for class but attempt not graded → 409
            throw new ConflictException("Bài chưa được chấm hoặc học viên chưa có bài làm đã chấm.");
        }

        var topics = breakdown.Knowledge
            .Select(k => new TopicRateDto(k.Name, StudentAssessmentMapping.ToCorrectRate(k.GradedRatioPercent)))
            .ToList();

        var thinking = EnsureThinkingLevels(
            breakdown.Cognitive
                .Select(c => new ThinkingLevelDto(
                    StudentAssessmentMapping.MapCognitiveCode(c.Key),
                    c.GradedCount == 0 ? null : StudentAssessmentMapping.ToCorrectRate(c.GradedRatioPercent)))
                .ToList());

        return new AssignmentAnalysisDto(
            breakdown.AssignmentId,
            breakdown.Title,
            breakdown.SubmittedAt,
            breakdown.ScoreOn10,
            StudentAssessmentMapping.MapAssignmentTrend(breakdown.ScoreTrendLabel),
            breakdown.ScoreDeltaOn10,
            topics,
            thinking,
            teacherComment);
    }

    public async Task<IReadOnlyDictionary<Guid, StudentListAssessmentFields>> GetListFieldsForStudentsAsync(
        Guid classId,
        IReadOnlyCollection<Guid> studentIds,
        IReadOnlyDictionary<Guid, (int Present, int Completed)>? attendanceByStudent = null,
        CancellationToken cancellationToken = default)
    {
        var attemptsByStudent = await analyticsRepository.GetGradedAttemptsForClassStudentsAsync(
            classId, studentIds, cancellationToken);
        var withNotes = await analyticsRepository.GetStudentIdsWithNotesAsync(
            classId, studentIds, cancellationToken);

        var result = new Dictionary<Guid, StudentListAssessmentFields>();
        foreach (var studentId in studentIds.Distinct())
        {
            attemptsByStudent.TryGetValue(studentId, out var attempts);
            attempts ??= [];
            var inputs = await MapAttemptsToInputsAsync(attempts, cancellationToken);
            var profile = StudentAssessmentCalculator.Compute("Subject", inputs);
            var reasons = new List<string>();
            var level = StudentAssessmentMapping.MapAcademicLevelOrNull(
                profile.GradeBand, profile.GradedAssignmentCount);
            if (level == StudentPopupCodes.Weak)
            {
                reasons.Add(StudentPopupCodes.LowAcademic);
            }

            if (attendanceByStudent is not null
                && attendanceByStudent.TryGetValue(studentId, out var att)
                && att.Completed > 0)
            {
                var absentRate = (decimal)(att.Completed - att.Present) / att.Completed;
                if (absentRate >= 0.20m)
                {
                    reasons.Add(StudentPopupCodes.FrequentAbsence);
                }
            }

            result[studentId] = new StudentListAssessmentFields(
                profile.AverageScoreOn10,
                level,
                reasons,
                withNotes.Contains(studentId));
        }

        return result;
    }

    public async Task<StudentAssessmentProfileDto> GetStudentAssessmentAsync(
        Guid classId,
        Guid studentId,
        string? fromDate = null,
        string? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var (classEntity, _) = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        await EnsureStudentInClassAsync(classId, studentId, cancellationToken);
        var (fromUtc, toExclusive) = StudentAssessmentMapping.ParseDateRange(fromDate, toDate);
        var computed = await ComputeProfileAsync(
            classEntity, studentId, fromUtc, toExclusive, cancellationToken);
        var hash = StudentAssessmentCalculator.ComputeInputHash(computed.AiInput);
        var comment = await analyticsRepository.GetAssessmentCommentAsync(
            studentId, classEntity.SubjectId, cancellationToken);
        SavedCommentDto? saved = comment is null
            ? null
            : new SavedCommentDto(comment.InputHash, comment.GeneratedAt, DeserializeOutput(comment.OutputJson));

        return MapDeepProfile(classEntity, studentId, computed, hash, saved);
    }

    public async Task<GenerateAssessmentCommentResultDto> GenerateCommentAsync(
        Guid classId,
        Guid studentId,
        string? fromDate = null,
        string? toDate = null,
        bool force = false,
        CancellationToken cancellationToken = default)
    {
        var (classEntity, _) = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        await EnsureStudentInClassAsync(classId, studentId, cancellationToken);
        var (fromUtc, toExclusive) = StudentAssessmentMapping.ParseDateRange(fromDate, toDate);
        var computed = await ComputeProfileAsync(
            classEntity, studentId, fromUtc, toExclusive, cancellationToken);
        var hash = StudentAssessmentCalculator.ComputeInputHash(computed.AiInput);

        var existing = await analyticsRepository.GetAssessmentCommentAsync(
            studentId, classEntity.SubjectId, cancellationToken);
        // Cache hit only when numbers unchanged AND caller did not ask to regenerate.
        if (!force
            && existing is not null
            && string.Equals(existing.InputHash, hash, StringComparison.OrdinalIgnoreCase))
        {
            return new GenerateAssessmentCommentResultDto(
                false, true, existing.InputHash, existing.GeneratedAt, DeserializeOutput(existing.OutputJson));
        }

        if (commentAiClient is null)
        {
            throw new ServiceUnavailableException("Dịch vụ nhận xét đánh giá học sinh chưa được cấu hình.");
        }

        var output = aiCredits is null
            ? await commentAiClient.GenerateCommentAsync(computed.AiInput, cancellationToken)
            : await aiCredits.RunAsync(classEntity.TeacherId, TuteClass.Application.Services.AiCredits.AiFeatures.StudentComment, 0,
                ct => commentAiClient.GenerateCommentAsync(computed.AiInput, ct), cancellationToken);
        var outputJson = JsonSerializer.Serialize(output, JsonOptions);
        var now = DateTime.UtcNow;
        if (existing is null)
        {
            await analyticsRepository.AddAssessmentCommentAsync(new StudentAssessmentComment
            {
                StudentId = studentId,
                SubjectId = classEntity.SubjectId,
                InputHash = hash,
                OutputJson = outputJson,
                GeneratedAt = now
            }, cancellationToken);
        }
        else
        {
            existing.InputHash = hash;
            existing.OutputJson = outputJson;
            existing.GeneratedAt = now;
            existing.UpdatedAt = now;
            analyticsRepository.UpdateAssessmentComment(existing);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new GenerateAssessmentCommentResultDto(true, false, hash, now, output);
    }

    public async Task<StructuredAIInsightsResult> GenerateInsightsAsync(
        Guid classId,
        Guid studentId,
        string scope,
        string? targetRef = null,
        string? fromDate = null,
        string? toDate = null,
        bool force = false,
        CancellationToken cancellationToken = default)
    {
        var (classEntity, _) = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        await EnsureStudentInClassAsync(classId, studentId, cancellationToken);
        var (fromUtc, toExclusive) = StudentAssessmentMapping.ParseDateRange(fromDate, toDate);
        if (!Enum.TryParse<AIInsightScope>(scope, true, out var insightScope))
        {
            throw new BadRequestException(
                "scope phải là OVERVIEW, KNOWLEDGE hoặc HIGHLIGHTS.");
        }

        var assessmentScope = new AssessmentScope(
            classId, studentId, classEntity.SubjectId, fromUtc, toExclusive);
        return await assessmentV2.GenerateInsightsAsync(
            assessmentScope, insightScope, targetRef, force, cancellationToken);
    }

    public async Task<StudentReviewResult> ReviewAsync(
        Guid classId,
        Guid studentId,
        string? fromDate = null,
        string? toDate = null,
        CancellationToken cancellationToken = default)
    {
        var (classEntity, _) = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        await EnsureStudentInClassAsync(classId, studentId, cancellationToken);
        var (fromUtc, toExclusive) = StudentAssessmentMapping.ParseDateRange(fromDate, toDate);
        var scope = new AssessmentScope(
            classId, studentId, classEntity.SubjectId, fromUtc, toExclusive);
        var (analytics, assessment, _) = await assessmentV2.EvaluateAsync(scope, cancellationToken);
        if (analytics.ScoreSeries.Count == 0)
        {
            throw new BadRequestException(
                "Học sinh chưa có bài đã chấm nên chưa thể nhận xét.",
                "StudentAssessment.Review.NoGradedWork");
        }

        return await assessmentV2.ReviewAsync(scope, analytics, assessment, cancellationToken);
    }

    public async Task<ClassReviewResult> ReviewClassAsync(
        Guid classId, CancellationToken cancellationToken = default)
    {
        await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        if (insightRefresh is null || classReviewQueue is null)
        {
            throw new BadRequestException(
                "Chức năng nhận xét cả lớp chưa được bật.", "StudentAssessment.ReviewClass.Unavailable");
        }

        if (classReviewQueue.IsRunning(classId))
        {
            return new ClassReviewResult(0, 0, 0, AlreadyRunning: true);
        }

        var preview = await insightRefresh.PreviewClassAsync(classId, DateTime.UtcNow, cancellationToken);
        if (preview.ChangedStudentIds.Count == 0)
        {
            return new ClassReviewResult(preview.TotalStudents, 0, preview.NoDataStudents, AlreadyRunning: false);
        }

        var queued = classReviewQueue.TryEnqueue(classId, preview.ChangedStudentIds);
        return new ClassReviewResult(
            preview.TotalStudents,
            queued ? preview.ChangedStudentIds.Count : 0,
            preview.NoDataStudents,
            AlreadyRunning: !queued);
    }

    private async Task MaybeShadowCompareAsync(
        ClassEntity classEntity,
        Guid studentId,
        DateTime? fromUtc,
        DateTime? toExclusive,
        StudentAssessmentProfile v1Profile,
        CancellationToken cancellationToken)
    {
        if (!Options.ShadowCompareV2 || Options.UsePipelineV2)
        {
            return;
        }

        try
        {
            var scope = new AssessmentScope(
                classEntity.ClassId, studentId, classEntity.SubjectId, fromUtc, toExclusive);
            var (analytics, _, _) = await assessmentV2.EvaluateAsync(scope, cancellationToken);
            var v1Avg = v1Profile.AverageScoreOn10;
            var v2Avg = analytics.AverageScoreOn10;
            if (v1Avg != v2Avg)
            {
                logger.LogInformation(
                    "Assessment shadow diff student={StudentId} v1Avg={V1} v2Avg={V2} v1Count={V1Count} v2Count={V2Count}",
                    studentId, v1Avg, v2Avg,
                    v1Profile.GradedAssignmentCount,
                    analytics.Completion.GradedAssignmentCount);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Assessment shadow compare failed for student {StudentId}", studentId);
        }
    }

    // ── Notes ──────────────────────────────────────────────────────────────

    public async Task<StudentClassNotesListDto> ListNotesAsync(
        Guid classId, Guid studentId, string? q, CancellationToken cancellationToken = default)
    {
        await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        await EnsureStudentInClassAsync(classId, studentId, cancellationToken);
        if (q is { Length: > 100 })
        {
            throw new BadRequestException("q must be at most 100 characters.");
        }

        var notes = await analyticsRepository.GetStudentClassNotesAsync(classId, studentId, q, cancellationToken);
        return new StudentClassNotesListDto(notes.Select(MapNote).ToList());
    }

    public async Task<IReadOnlyList<StudentProgressSessionDto>> GetProgressSessionsAsync(
        Guid classId, Guid studentId, CancellationToken cancellationToken = default)
    {
        await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        await EnsureStudentInClassAsync(classId, studentId, cancellationToken);
        var now = DateTime.UtcNow;
        var sessions = await classRepository.GetStudentSessionAttendanceAsync(classId, studentId, cancellationToken);
        return sessions
            .Where(session => session.SessionStatus != "Cancelled")
            .OrderByDescending(session => session.StartDateTime)
            .Select(session => new StudentProgressSessionDto(
                session.SessionId,
                session.StartDateTime,
                session.EndDateTime,
                session.AttendanceStatus
                    ?? (session.EndDateTime <= now ? "Absent" : null),
                session.LessonTitle))
            .ToList();
    }

    public async Task<StudentClassNoteDto> CreateNoteAsync(
        Guid classId, Guid studentId, UpsertStudentClassNoteInput input, CancellationToken cancellationToken = default)
    {
        await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        await EnsureStudentInClassAsync(classId, studentId, cancellationToken);
        var (title, content) = ValidateNoteInput(input);
        var note = new StudentClassNote
        {
            ClassId = classId,
            StudentId = studentId,
            Title = title,
            Content = content
        };
        await analyticsRepository.AddStudentClassNoteAsync(note, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return MapNote(note);
    }

    public async Task<StudentClassNoteDto> UpdateNoteAsync(
        Guid classId, Guid studentId, Guid noteId, UpsertStudentClassNoteInput input, CancellationToken cancellationToken = default)
    {
        await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        var note = await analyticsRepository.GetStudentClassNoteAsync(classId, studentId, noteId, cancellationToken)
            ?? throw new NotFoundException("StudentClassNote", noteId);
        var (title, content) = ValidateNoteInput(input);
        note.Title = title;
        note.Content = content;
        note.UpdatedAt = DateTime.UtcNow;
        analyticsRepository.UpdateStudentClassNote(note);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return MapNote(note);
    }

    public async Task DeleteNoteAsync(
        Guid classId, Guid studentId, Guid noteId, CancellationToken cancellationToken = default)
    {
        await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        var note = await analyticsRepository.GetStudentClassNoteAsync(classId, studentId, noteId, cancellationToken)
            ?? throw new NotFoundException("StudentClassNote", noteId);
        analyticsRepository.RemoveStudentClassNote(note);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<LearningSignalSnapshot> GetLearningSignalsAsync(
        Guid classId, Guid studentId, CancellationToken cancellationToken = default)
    {
        var (classEntity, _) = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        await EnsureStudentInClassAsync(classId, studentId, cancellationToken);
        var inputs = await LoadAssignmentInputsAsync(classId, studentId, null, null, cancellationToken);
        var profile = StudentAssessmentCalculator.Compute(classEntity.Subject.SubjectName, inputs);
        return new LearningSignalSnapshot(profile, inputs.SelectMany(a => a.Questions).ToList());
    }

    // ── Internals ──────────────────────────────────────────────────────────

    private async Task<StudentAssessmentProfile> ComputeProfileAsync(
        ClassEntity classEntity,
        Guid studentId,
        DateTime? fromUtc,
        DateTime? toExclusive,
        CancellationToken cancellationToken)
    {
        var inputs = await LoadAssignmentInputsAsync(
            classEntity.ClassId, studentId, fromUtc, toExclusive, cancellationToken);
        return StudentAssessmentCalculator.Compute(classEntity.Subject.SubjectName, inputs);
    }

    private async Task<IReadOnlyList<AssessmentAssignmentInput>> LoadAssignmentInputsAsync(
        Guid classId,
        Guid studentId,
        DateTime? fromUtc,
        DateTime? toExclusive,
        CancellationToken cancellationToken)
    {
        var attempts = await analyticsRepository.GetGradedAttemptsForStudentClassAsync(
            studentId, classId, fromUtc, toExclusive, cancellationToken);
        return await MapAttemptsToInputsAsync(attempts, cancellationToken);
    }

    private async Task<IReadOnlyList<AssessmentAssignmentInput>> MapAttemptsToInputsAsync(
        IReadOnlyList<AssignmentAttempt> attempts,
        CancellationToken cancellationToken)
    {
        var latest = attempts
            .GroupBy(a => a.AssignmentId)
            .Select(g => g.OrderByDescending(a => a.SubmittedAt).First())
            .OrderBy(a => a.SubmittedAt)
            .ToList();

        var nodeIds = latest.SelectMany(a => a.Assignment.Questions)
            .Where(q => q.CurriculumNodeId.HasValue)
            .Select(q => q.CurriculumNodeId!.Value)
            .Distinct()
            .ToList();
        var nodes = await analyticsRepository.GetCurriculumNodesByIdsAsync(nodeIds, cancellationToken);

        return latest.Select(attempt =>
        {
            var answerMap = attempt.StudentAnswers
                .Where(a => !a.IsDeleted)
                .GroupBy(a => a.QuestionId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.UpdatedAt ?? x.CreatedAt).First());
            var questions = attempt.Assignment.Questions
                .Where(q => !q.IsDeleted)
                .OrderBy(q => q.OrderIndex)
                .Select(q => MapQuestion(q, answerMap, attempt, nodes))
                .ToList();
            return new AssessmentAssignmentInput(
                attempt.AssignmentId,
                attempt.Assignment.Title,
                attempt.SubmittedAt!.Value,
                attempt.Assignment.DurationMinutes,
                attempt.StartedAt,
                attempt.SubmittedAt,
                questions);
        }).ToList();
    }

    private static AssessmentQuestionInput MapQuestion(
        AssignmentQuestion question,
        IReadOnlyDictionary<Guid, StudentAnswer> answerMap,
        AssignmentAttempt attempt,
        IReadOnlyDictionary<Guid, CurriculumNode> nodes)
    {
        answerMap.TryGetValue(question.QuestionId, out var answer);
        var attempted = IsAttempted(question, answer);
        var earned = ResolveEarnedScore(question, answer, attempt);
        var scoreReady = !IsEssay(question) || IsTeacherConfirmed(answer, attempt);
        var includeInMastery = question.TagConfirmed && question.CurriculumNodeId.HasValue && scoreReady;

        string? knowledgeName = null;
        Guid? lessonId = null;
        string? lessonName = null;
        Guid? chapterId = null;
        string? chapterName = null;
        if (includeInMastery
            && question.CurriculumNodeId is Guid knowledgeId
            && nodes.TryGetValue(knowledgeId, out var knowledgeNode))
        {
            knowledgeName = knowledgeNode.Name;
            ResolveAncestors(knowledgeNode, nodes, out lessonId, out lessonName, out chapterId, out chapterName);
        }

        string? firstStep = null;
        string? firstKind = null;
        var lowConfidence = false;
        var hasStep = false;
        if (answer is not null
            && IsEssay(question)
            && IsTeacherConfirmed(answer, attempt)
            && TryParseFirstError(answer.AiFeedbackJson, out firstStep, out firstKind, out lowConfidence))
        {
            hasStep = true;
        }

        return new AssessmentQuestionInput(
            question.QuestionId, question.AssignmentId, question.Score, earned, attempted, includeInMastery,
            includeInMastery ? question.CurriculumNodeId : null, knowledgeName,
            lessonId, lessonName, chapterId, chapterName,
            includeInMastery ? question.CognitiveLevel?.ToAssessmentGroup() : null,
            firstStep, firstKind, lowConfidence, hasStep);
    }

    private static void ResolveAncestors(
        CurriculumNode knowledge,
        IReadOnlyDictionary<Guid, CurriculumNode> nodes,
        out Guid? lessonId, out string? lessonName, out Guid? chapterId, out string? chapterName)
    {
        lessonId = null; lessonName = null; chapterId = null; chapterName = null;
        if (knowledge.NodeType == CurriculumNodeType.Chapter)
        {
            chapterId = knowledge.CurriculumNodeId; chapterName = knowledge.Name; return;
        }
        if (knowledge.NodeType == CurriculumNodeType.Lesson)
        {
            lessonId = knowledge.CurriculumNodeId; lessonName = knowledge.Name;
            if (knowledge.ParentId is Guid p && nodes.TryGetValue(p, out var chapter))
            { chapterId = chapter.CurriculumNodeId; chapterName = chapter.Name; }
            return;
        }
        if (knowledge.ParentId is Guid lessonParent && nodes.TryGetValue(lessonParent, out var lesson))
        {
            lessonId = lesson.CurriculumNodeId; lessonName = lesson.Name;
            if (lesson.ParentId is Guid chapterParent && nodes.TryGetValue(chapterParent, out var chapter))
            { chapterId = chapter.CurriculumNodeId; chapterName = chapter.Name; }
        }
    }

    private static bool IsAttempted(AssignmentQuestion question, StudentAnswer? answer)
    {
        if (answer is null || answer.IsDeleted) return false;
        if (IsEssay(question))
            return !string.IsNullOrWhiteSpace(answer.AnswerText) || answer.Attachments.Any(a => !a.IsDeleted);
        return answer.SelectedOptionId.HasValue || !string.IsNullOrWhiteSpace(answer.AnswerText);
    }

    private static decimal? ResolveEarnedScore(AssignmentQuestion question, StudentAnswer? answer, AssignmentAttempt attempt)
    {
        if (answer?.Score is null) return null;
        if (IsEssay(question) && !IsTeacherConfirmed(answer, attempt)) return null;
        return answer.Score;
    }

    private static bool IsTeacherConfirmed(StudentAnswer? answer, AssignmentAttempt attempt)
    {
        if (attempt.GradesPublishedAt.HasValue) return true;
        if (answer is null) return false;
        return answer.GradedBy is GradedByTypes.TeacherManual
            or GradedByTypes.AiAssistedApproved
            or GradedByTypes.AiOverridden;
    }

    private static bool IsEssay(AssignmentQuestion question) =>
        string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase);

    private static bool TryParseFirstError(string? json, out string? stepName, out string? kind, out bool lowConfidence)
    {
        stepName = null; kind = null; lowConfidence = false;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!TryGetSteps(doc.RootElement, out var steps)) return false;
            var confidences = new List<decimal>();
            foreach (var step in steps.EnumerateArray())
            {
                if (step.TryGetProperty("confidence", out var c) && c.TryGetDecimal(out var cv)) confidences.Add(cv);
                var isFirst = GetBool(step, "isFirstMeaningfulError") || GetBool(step, "IsFirstMeaningfulError");
                var consequential = GetBool(step, "consequentialError") || GetBool(step, "ConsequentialError");
                if (!isFirst || consequential) continue;
                kind = StudentAssessmentCalculator.MapFirstErrorKind(GetString(step, "status") ?? GetString(step, "Status"));
                stepName = GetString(step, "stepName") ?? GetString(step, "StepName");
            }
            if (confidences.Count > 0 && confidences.Average() < 0.7m) lowConfidence = true;
            return kind is not null || stepName is not null;
        }
        catch (JsonException) { return false; }
    }

    private static bool TryGetSteps(JsonElement root, out JsonElement steps)
    {
        if (root.TryGetProperty("step_evaluations", out steps) || root.TryGetProperty("stepEvaluations", out steps))
            return steps.ValueKind == JsonValueKind.Array;
        if (root.TryGetProperty("evaluation", out var evaluation)
            && evaluation.TryGetProperty("stepEvaluations", out steps))
            return steps.ValueKind == JsonValueKind.Array;
        steps = default; return false;
    }

    private static bool GetBool(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.True;
    private static string? GetString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    private static IReadOnlyList<ThinkingLevelDto> EnsureThinkingLevels(IReadOnlyList<ThinkingLevelDto> levels)
    {
        ThinkingLevelDto Pick(string code) =>
            levels.FirstOrDefault(l => l.Level == code) ?? new ThinkingLevelDto(code, null);
        return
        [
            Pick(StudentPopupCodes.Remember),
            Pick(StudentPopupCodes.Understand),
            Pick(StudentPopupCodes.Apply)
        ];
    }

    private static (string Title, string Content) ValidateNoteInput(UpsertStudentClassNoteInput input)
    {
        var title = (input.Title ?? string.Empty).Trim();
        var content = (input.Content ?? string.Empty).Trim();
        if (title.Length is < 1 or > 120)
            throw new BadRequestException("title must be 1–120 characters after trim.");
        if (content.Length is < 1 or > 500)
            throw new BadRequestException("content must be 1–500 characters after trim.");
        return (title, content);
    }

    private static StudentClassNoteDto MapNote(StudentClassNote n) =>
        new(n.NoteId, n.ClassId, n.StudentId, n.Title, n.Content, n.CreatedAt, n.UpdatedAt);

    private static object DeserializeOutput(string json)
    {
        try { return JsonSerializer.Deserialize<object>(json, JsonOptions) ?? new { }; }
        catch (JsonException) { return new { raw = json }; }
    }

    private static StudentAssessmentProfileDto MapDeepProfile(
        ClassEntity classEntity,
        Guid studentId,
        StudentAssessmentProfile computed,
        string hash,
        SavedCommentDto? saved) =>
        new(
            classEntity.ClassId, studentId, classEntity.SubjectId, computed.SubjectName,
            computed.GradedAssignmentCount, computed.AverageScoreOn10, computed.GradeBand,
            computed.NeedsAttention, computed.InsufficientData, computed.TrendLabel,
            computed.Strengths.Select(s => new StrengthWeaknessDto(s.Text, s.Kind, s.Label, s.RatioPercent, s.QuestionCount)).ToList(),
            computed.Weaknesses.Select(s => new StrengthWeaknessDto(s.Text, s.Kind, s.Label, s.RatioPercent, s.QuestionCount)).ToList(),
            computed.ScoreSeries.Select(p => new ScoreSeriesPointDto(p.AssignmentId, p.Title, p.SubmittedAt, p.ScoreOn10, p.ScorePercent)).ToList(),
            computed.Knowledge.Select(MapGroup).ToList(),
            computed.Lessons.Select(MapGroup).ToList(),
            computed.Chapters.Select(MapGroup).ToList(),
            computed.Cognitive.Select(MapGroup).ToList(),
            computed.RecentPace.Select(p => new PaceDto(p.AssignmentId, p.TimeRatio, p.ScorePercent, p.Style)).ToList(),
            computed.SubjectTrend is null ? null : new TrendDto(
                computed.SubjectTrend.Key, computed.SubjectTrend.Name,
                computed.SubjectTrend.PreviousPercent, computed.SubjectTrend.RecentPercent,
                computed.SubjectTrend.Delta, computed.SubjectTrend.ScoreLabel,
                computed.SubjectTrend.ComparableDifficulty, computed.SubjectTrend.AbilityLabel,
                computed.SubjectTrend.SufficientData),
            computed.ChapterTrends.Select(t => new TrendDto(
                t.Key, t.Name, t.PreviousPercent, t.RecentPercent, t.Delta,
                t.ScoreLabel, t.ComparableDifficulty, t.AbilityLabel, t.SufficientData)).ToList(),
            computed.ReviewList.Select(r => new ReviewItemDto(r.Text, r.Kind, r.RatioPercent, r.QuestionCount)).ToList(),
            computed.AvoidingApply, computed.DominantFirstErrorKind, computed.TopFirstErrorSteps,
            computed.AiInput, hash, saved);

    private static MasteryGroupDto MapGroup(MasteryGroupResult g) =>
        new(g.Key, g.Name, g.ParentKey, g.GradedRatioPercent, g.AllRatioPercent,
            g.GradedCount, g.TotalCount, g.BlankCount, g.Label, g.SufficientData);

    private async Task<(ClassEntity Class, Guid TeacherId)> EnsureTeacherOwnsClassAsync(
        Guid classId, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            throw new UnauthorizedException();
        var user = await userRepository.GetByIdWithProfilesAsync(
            currentUser.UserId.Value, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException("User", currentUser.UserId.Value);
        if (user.TeacherProfile is null)
            throw new ForbiddenException("Only teachers can view student assessment.");
        var classEntity = await classRepository.GetByIdWithDetailsAsync(classId, cancellationToken)
            ?? throw new NotFoundException("Class", classId);
        if (classEntity.TeacherId != user.TeacherProfile.TeacherId)
            throw new ForbiddenException("You can only view assessment for your own classes.");
        return (classEntity, user.TeacherProfile.TeacherId);
    }

    private async Task EnsureStudentInClassAsync(Guid classId, Guid studentId, CancellationToken cancellationToken)
    {
        var enrollment = await classRepository.GetEnrollmentAsync(classId, studentId, cancellationToken)
            ?? throw new NotFoundException("ClassStudent", studentId);
        if (!string.Equals(enrollment.Status, ClassStudentStatus.Active.ToString(), StringComparison.OrdinalIgnoreCase))
            throw new NotFoundException("ClassStudent", studentId);
    }
}
