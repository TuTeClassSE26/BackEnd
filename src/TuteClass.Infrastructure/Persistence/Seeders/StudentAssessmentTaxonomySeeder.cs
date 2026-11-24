using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Seeds a Toán 9A tagged essay exam + verified taxonomy errors[] for assessment/insight demos.
/// Does not modify the Toán 12 AI-grading essay (SeedEssayExamId).
/// </summary>
public sealed class StudentAssessmentTaxonomySeeder(ILogger<StudentAssessmentTaxonomySeeder> logger) : IDataSeeder
{
    public int Order => 66;

    private const string ExamKey = "essay-ch01";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record EssayPersona(
        Guid ProfileId,
        string Name,
        string Pattern,
        decimal ScoreQ1,
        decimal ScoreQ2,
        Func<string> BuildQ1Json,
        Func<string> BuildQ2Json);

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        await EnsureEssayExamAsync(db, now, cancellationToken);
        await EnsureTaxonomyAttemptsAsync(db, now, cancellationToken);
        await BackfillMcqUnknownCauseAsync(db, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "StudentAssessmentTaxonomySeeder: essay-ch01 + taxonomy feedback + MCQ unknown-cause backfill ready.");
    }

    private async Task EnsureEssayExamAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var assignmentId = SeedConstants.AssessmentDemoId(ExamKey);
        var existing = await db.Assignments
            .IgnoreQueryFilters()
            .Include(a => a.Questions)
            .SingleOrDefaultAsync(a => a.AssignmentId == assignmentId, cancellationToken);

        if (existing is null)
        {
            var createdAt = now.Date.AddDays(-40).AddHours(8);
            var assignment = new Assignment
            {
                AssignmentId = assignmentId,
                ClassId = SeedConstants.ClassToan9Id,
                Title = "KT tự luận — PT tích & BPT (taxonomy demo)",
                Description = "Bài tự luận gắn curriculum Toán 9 để demo lỗi taxonomy đã xác minh.",
                IsExam = true,
                AssignmentType = "Exam",
                AllowLateSubmission = false,
                AIGenerated = false,
                Deadline = createdAt.AddDays(5),
                DurationMinutes = 45,
                TotalScore = 4m,
                CreatedByTeacherId = SeedConstants.TeacherProfileId,
                Status = AssignmentStatuses.Published,
                CreatedAt = createdAt,
                CreatedByUserId = SeedConstants.TeacherUserId
            };

            assignment.Questions.Add(BuildQuestion(
                qIndex: 1,
                content: "Giải phương trình $(x-2)(x-3)=0$ và phân tích các bước. Nêu điều kiện nếu có.",
                knowledgeCode: "cd.toan.9.ch01.b01.k03",
                score: 2m,
                createdAt));
            assignment.Questions.Add(BuildQuestion(
                qIndex: 2,
                content: "Giải bất phương trình $-2x+4\\le 0$. Nhắc rõ quy tắc đổi chiều khi nhân/chia số âm.",
                knowledgeCode: "cd.toan.9.ch02.b02.k02",
                score: 2m,
                createdAt));

            db.Assignments.Add(assignment);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Created taxonomy essay exam {Key} ({Id}).", ExamKey, assignmentId);
            return;
        }

        // Repair tags on existing questions.
        var changed = false;
        foreach (var (qIndex, code, cognitive) in new[]
                 {
                     (1, "cd.toan.9.ch01.b01.k03", CognitiveLevel.Apply),
                     (2, "cd.toan.9.ch02.b02.k02", CognitiveLevel.Apply)
                 })
        {
            var qId = SeedConstants.AssessmentDemoId($"{ExamKey}.q{qIndex}");
            var question = existing.Questions.FirstOrDefault(q => q.QuestionId == qId)
                ?? await db.AssignmentQuestions.IgnoreQueryFilters()
                    .SingleOrDefaultAsync(q => q.QuestionId == qId, cancellationToken);
            if (question is null)
                continue;

            var nodeId = CurriculumSeeder.IdFromCode(DemoCurriculumMap.ToKntt(code));
            if (question.TagConfirmed
                && question.CurriculumNodeId == nodeId
                && question.QuestionType == "ESSAY")
                continue;

            question.QuestionType = "ESSAY";
            question.CurriculumNodeId = nodeId;
            question.CognitiveLevel = cognitive;
            question.TagSource = QuestionTagSource.Teacher;
            question.TagConfirmed = true;
            question.TagConfidence = 1.0m;
            changed = true;
        }

        if (changed)
            await db.SaveChangesAsync(cancellationToken);
    }

    private static AssignmentQuestion BuildQuestion(
        int qIndex,
        string content,
        string knowledgeCode,
        decimal score,
        DateTime createdAt) =>
        new()
        {
            QuestionId = SeedConstants.AssessmentDemoId($"{ExamKey}.q{qIndex}"),
            AssignmentId = SeedConstants.AssessmentDemoId(ExamKey),
            QuestionType = "ESSAY",
            Content = content,
            Score = score,
            OrderIndex = qIndex,
            CurriculumNodeId = CurriculumSeeder.IdFromCode(DemoCurriculumMap.ToKntt(knowledgeCode)),
            CognitiveLevel = CognitiveLevel.Apply,
            TagSource = QuestionTagSource.Teacher,
            TagConfirmed = true,
            TagConfidence = 1.0m,
            CreatedAt = createdAt
        };

    private async Task EnsureTaxonomyAttemptsAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var assignmentId = SeedConstants.AssessmentDemoId(ExamKey);
        var q1 = SeedConstants.AssessmentDemoId($"{ExamKey}.q1");
        var q2 = SeedConstants.AssessmentDemoId($"{ExamKey}.q2");
        var submittedAt = DateTime.SpecifyKind(now.Date.AddDays(-35).AddHours(10), DateTimeKind.Utc);
        var startedAt = submittedAt.AddMinutes(-40);

        foreach (var persona in BuildPersonas())
        {
            var attemptId = SeedConstants.AssessmentDemoId($"{ExamKey}.attempt.{persona.ProfileId:N}");
            var attempt = await db.AssignmentAttempts
                .IgnoreQueryFilters()
                .Include(a => a.StudentAnswers)
                .SingleOrDefaultAsync(a => a.AttemptId == attemptId, cancellationToken);

            if (attempt is null)
            {
                attempt = new AssignmentAttempt
                {
                    AttemptId = attemptId,
                    AssignmentId = assignmentId,
                    StudentId = persona.ProfileId,
                    StartedAt = startedAt,
                    SubmittedAt = submittedAt,
                    ExpiresAt = startedAt.AddMinutes(45),
                    Status = AttemptStatuses.Graded,
                    GradesPublishedAt = submittedAt.AddMinutes(8),
                    Score = persona.ScoreQ1 + persona.ScoreQ2,
                    TeacherFeedback = $"Taxonomy demo — {persona.Name}: {persona.Pattern}",
                    ConcurrencyToken = Guid.NewGuid(),
                    CreatedAt = startedAt
                };

                attempt.StudentAnswers.Add(MakeAnswer(
                    persona.ProfileId, 1, q1, persona.ScoreQ1, persona.BuildQ1Json(), startedAt));
                attempt.StudentAnswers.Add(MakeAnswer(
                    persona.ProfileId, 2, q2, persona.ScoreQ2, persona.BuildQ2Json(), startedAt));
                db.AssignmentAttempts.Add(attempt);
                continue;
            }

            // Repair published + feedback JSON.
            attempt.Status = AttemptStatuses.Graded;
            attempt.GradesPublishedAt ??= submittedAt.AddMinutes(8);
            attempt.Score = persona.ScoreQ1 + persona.ScoreQ2;
            RepairAnswer(attempt, persona.ProfileId, 1, q1, persona.ScoreQ1, persona.BuildQ1Json(), startedAt);
            RepairAnswer(attempt, persona.ProfileId, 2, q2, persona.ScoreQ2, persona.BuildQ2Json(), startedAt);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static void RepairAnswer(
        AssignmentAttempt attempt,
        Guid profileId,
        int qIndex,
        Guid questionId,
        decimal score,
        string json,
        DateTime createdAt)
    {
        var answerId = SeedConstants.AssessmentDemoId($"{ExamKey}.answer.{profileId:N}.q{qIndex}");
        var answer = attempt.StudentAnswers.FirstOrDefault(a => a.AnswerId == answerId);
        if (answer is null)
        {
            attempt.StudentAnswers.Add(MakeAnswer(profileId, qIndex, questionId, score, json, createdAt));
            return;
        }

        answer.Score = score;
        answer.GradingStatus = GradingStatuses.TeacherConfirmed;
        answer.GradedBy = GradedByTypes.TeacherManual;
        if (string.IsNullOrWhiteSpace(answer.AiFeedbackJson)
            || !answer.AiFeedbackJson.Contains("\"errors\"", StringComparison.OrdinalIgnoreCase))
        {
            answer.AiFeedbackJson = json;
        }
    }

    private static StudentAnswer MakeAnswer(
        Guid profileId,
        int qIndex,
        Guid questionId,
        decimal score,
        string json,
        DateTime createdAt) =>
        new()
        {
            AnswerId = SeedConstants.AssessmentDemoId($"{ExamKey}.answer.{profileId:N}.q{qIndex}"),
            AttemptId = SeedConstants.AssessmentDemoId($"{ExamKey}.attempt.{profileId:N}"),
            QuestionId = questionId,
            AnswerText = $"Bài làm demo taxonomy Q{qIndex}",
            Score = score,
            AiFeedbackJson = json,
            GradingStatus = GradingStatuses.TeacherConfirmed,
            GradedBy = GradedByTypes.TeacherManual,
            CreatedAt = createdAt
        };

    private static EssayPersona[] BuildPersonas() =>
    [
        new(
            SeedConstants.SharedClassStudents[1].ProfileId,
            "Ngọc Lan",
            "Weak — condition + logical",
            ScoreQ1: 0.5m,
            ScoreQ2: 0.5m,
            BuildQ1Json: () => FeedbackJson(
                suggested: 0.5m,
                max: 2m,
                steps:
                [
                    Step(1, "Đặt điều kiện / nhân tử", "LOGIC_ERROR", 0.5m, 2m,
                    [
                        Err("err-nl-q1-01", "FACTORISATION_ERROR", "ALGEBRAIC_ERROR",
                            "Viết (x-2)(x-2)=0 thay vì (x-2)(x-3)=0", "TEACHER_VERIFIED")
                    ])
                ]),
            BuildQ2Json: () => FeedbackJson(
                suggested: 0.5m,
                max: 2m,
                steps:
                [
                    Step(1, "Đổi chiều khi nhân số âm", "LOGIC_ERROR", 0.5m, 2m,
                    [
                        Err("err-nl-q2-01", "MISSING_DOMAIN_CONDITION", "CONDITION_ERROR",
                            "Không nêu điều kiện / quên đổi chiều khi nhân −2", "TEACHER_VERIFIED"),
                        Err("err-nl-q2-02", "UNJUSTIFIED_CONCLUSION", "LOGICAL_ERROR",
                            "Kết luận x≤2 không có bước đổi chiều", "TEACHER_VERIFIED"),
                        Err("err-nl-q2-ai", "LIKE_TERMS_ERROR", "ALGEBRAIC_ERROR",
                            "AI gợi ý thêm (chưa xác minh)", "AI_DETECTED")
                    ])
                ])),
        new(
            SeedConstants.SharedClassStudents[0].ProfileId,
            "Hoàng Phúc",
            "Weak ch02 — BPT conditions",
            ScoreQ1: 1.5m,
            ScoreQ2: 0.5m,
            BuildQ1Json: () => FeedbackJson(
                suggested: 1.5m,
                max: 2m,
                steps:
                [
                    Step(1, "Giải PT tích", "CALCULATION_ERROR", 1.5m, 2m,
                    [
                        Err("err-hp-q1-01", "ARITHMETIC_BASIC_ERROR", "CALCULATION_ERROR",
                            "Nhầm dấu khi chuyển hạng tử", "TEACHER_VERIFIED")
                    ])
                ]),
            BuildQ2Json: () => FeedbackJson(
                suggested: 0.5m,
                max: 2m,
                steps:
                [
                    Step(1, "Giải BPT", "LOGIC_ERROR", 0.5m, 2m,
                    [
                        Err("err-hp-q2-01", "IGNORED_GIVEN_CONSTRAINT", "CONDITION_ERROR",
                            "Bỏ qua quy tắc đổi chiều khi chia cho số âm", "TEACHER_VERIFIED"),
                        Err("err-hp-q2-02", "CONDITION_CHECK_FAILURE", "CONDITION_ERROR",
                            "Không đối chiếu nghiệm với điều kiện", "TEACHER_VERIFIED")
                    ])
                ])),
        new(
            SeedConstants.Student2ProfileId,
            "Bảo Khang",
            "Weak Apply — algebraic",
            ScoreQ1: 0.5m,
            ScoreQ2: 1.5m,
            BuildQ1Json: () => FeedbackJson(
                suggested: 0.5m,
                max: 2m,
                steps:
                [
                    Step(1, "Khai triển / chuyển vế", "LOGIC_ERROR", 0.5m, 2m,
                    [
                        Err("err-bk-q1-01", "DISTRIBUTIVE_PROPERTY_ERROR", "ALGEBRAIC_ERROR",
                            "2(x−3)=2x−3 thiếu nhân vào hạng tử", "TEACHER_VERIFIED"),
                        Err("err-bk-q1-02", "TRANSPOSE_SIGN_ERROR", "ALGEBRAIC_ERROR",
                            "Chuyển +3 thành +3 sang vế kia", "TEACHER_VERIFIED")
                    ])
                ]),
            BuildQ2Json: () => FeedbackJson(
                suggested: 1.5m,
                max: 2m,
                steps:
                [
                    Step(1, "BPT cơ bản", "CALCULATION_ERROR", 1.5m, 2m,
                    [
                        Err("err-bk-q2-01", "SIGN_ARITHMETIC_ERROR", "CALCULATION_ERROR",
                            "Sai dấu phụ khi rút gọn", "TEACHER_VERIFIED")
                    ])
                ])),
        new(
            SeedConstants.SharedClassStudents[4].ProfileId,
            "Đức Anh",
            "Weak ch01 — factorisation",
            ScoreQ1: 0.5m,
            ScoreQ2: 1.75m,
            BuildQ1Json: () => FeedbackJson(
                suggested: 0.5m,
                max: 2m,
                steps:
                [
                    Step(1, "Phân tích nhân tử", "LOGIC_ERROR", 0.5m, 2m,
                    [
                        Err("err-da-q1-01", "FACTORISATION_ERROR", "ALGEBRAIC_ERROR",
                            "x²−5x+6=(x−2)(x−2)", "TEACHER_VERIFIED"),
                        Err("err-da-q1-02", "LIKE_TERMS_ERROR", "ALGEBRAIC_ERROR",
                            "Thu gọn −5x+6 sai cấu trúc", "TEACHER_VERIFIED")
                    ])
                ]),
            BuildQ2Json: () => FeedbackJson(
                suggested: 1.75m,
                max: 2m,
                steps:
                [
                    Step(1, "BPT", "CORRECT", 1.75m, 2m, [])
                ])),
        new(
            SeedConstants.Student3ProfileId,
            "Thảo Vy",
            "Improving — 1 verified only",
            ScoreQ1: 1.0m,
            ScoreQ2: 1.5m,
            BuildQ1Json: () => FeedbackJson(
                suggested: 1.0m,
                max: 2m,
                steps:
                [
                    Step(1, "PT tích", "LOGIC_ERROR", 1.0m, 2m,
                    [
                        Err("err-tv-q1-01", "FACTORISATION_ERROR", "ALGEBRAIC_ERROR",
                            "Nhầm một thừa số", "TEACHER_VERIFIED"),
                        Err("err-tv-q1-ai", "ARITHMETIC_BASIC_ERROR", "CALCULATION_ERROR",
                            "AI đề xuất thêm", "AI_DETECTED")
                    ])
                ]),
            BuildQ2Json: () => FeedbackJson(
                suggested: 1.5m,
                max: 2m,
                steps:
                [
                    Step(1, "BPT", "PARTIAL", 1.5m, 2m, [])
                ]))
    ];

    private static string FeedbackJson(decimal suggested, decimal max, object[] steps) =>
        JsonSerializer.Serialize(new
        {
            suggestedScore = suggested,
            maxPossibleScore = max,
            overallFeedback = "Nhận xét seed taxonomy (đã xác minh một phần).",
            reviewStatus = "LOW_RISK_READY_FOR_QUICK_APPROVAL",
            stepEvaluations = steps
        }, JsonOptions);

    private static object Step(
        int index,
        string name,
        string status,
        decimal awarded,
        decimal max,
        object[] errors) =>
        new
        {
            stepIndex = index,
            stepName = name,
            status,
            awardedScore = awarded,
            maxScore = max,
            deduction = Math.Max(0, max - awarded),
            feedback = status is "CORRECT" ? "Đúng hướng." : "Có lỗi cần chỉnh.",
            teacherVerified = errors.Length > 0,
            errors
        };

    private static object Err(
        string errorId,
        string errorCode,
        string category,
        string evidence,
        string verificationStatus) =>
        new
        {
            errorId,
            errorCode,
            category,
            evidence,
            expectedCorrection = (string?)null,
            rootErrorId = (string?)null,
            confidence = 0.95,
            verificationStatus,
            teacherNote = verificationStatus.StartsWith("TEACHER", StringComparison.Ordinal)
                ? "Seed: giáo viên xác nhận"
                : (string?)null
        };

    private async Task BackfillMcqUnknownCauseAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var demoIds = SeedConstants.SeedAssessmentDemoAssignmentIds;
        var answers = await db.StudentAnswers
            .IgnoreQueryFilters()
            .Include(a => a.Question)
            .ThenInclude(q => q!.Options)
            .Where(a =>
                !a.IsDeleted
                && a.Question != null
                && demoIds.Contains(a.Question.AssignmentId)
                && a.Question.QuestionType == "MCQ"
                && a.SelectedOptionId != null)
            .ToListAsync(cancellationToken);

        var payload = JsonSerializer.Serialize(new
        {
            resultStatus = "WRONG_ANSWER",
            errorCause = "ERROR_CAUSE_UNKNOWN"
        }, JsonOptions);

        var changed = 0;
        foreach (var answer in answers)
        {
            var correctIds = answer.Question!.Options
                .Where(o => !o.IsDeleted && o.IsCorrect)
                .Select(o => o.OptionId)
                .ToHashSet();
            if (answer.SelectedOptionId is not { } selected || correctIds.Contains(selected))
                continue;

            if (!string.IsNullOrWhiteSpace(answer.AiFeedbackJson)
                && answer.AiFeedbackJson.Contains("ERROR_CAUSE_UNKNOWN", StringComparison.OrdinalIgnoreCase))
                continue;

            // Do not overwrite essay-shaped JSON.
            if (!string.IsNullOrWhiteSpace(answer.AiFeedbackJson)
                && (answer.AiFeedbackJson.Contains("stepEvaluations", StringComparison.OrdinalIgnoreCase)
                    || answer.AiFeedbackJson.Contains("step_evaluations", StringComparison.OrdinalIgnoreCase)))
                continue;

            answer.AiFeedbackJson = payload;
            changed++;
        }

        if (changed > 0)
        {
            logger.LogInformation(
                "StudentAssessmentTaxonomySeeder: backfilled ERROR_CAUSE_UNKNOWN on {Count} wrong MCQ answers.",
                changed);
        }
    }
}
