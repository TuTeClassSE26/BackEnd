using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Seeds published + draft MCQ exams on Toán 9A. Draft links to the seed ReviewRequired import job.
/// </summary>
public sealed class AssignmentSeeder(ILogger<AssignmentSeeder> logger) : IDataSeeder
{
    public int Order => 60;

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        await EnsurePublishedExamAsync(db, now, cancellationToken);
        await EnsureDraftAssignmentAsync(db, now, cancellationToken);
        await LinkDraftToReviewJobAsync(db, cancellationToken);
    }

    private async Task EnsurePublishedExamAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var exists = await db.Assignments
            .IgnoreQueryFilters()
            .AnyAsync(a => a.AssignmentId == SeedConstants.SeedPublishedExamId, cancellationToken);
        if (exists)
        {
            logger.LogInformation("AssignmentSeeder: published exam already present.");
            return;
        }

        var assignment = new Assignment
        {
            AssignmentId = SeedConstants.SeedPublishedExamId,
            ClassId = SeedConstants.ClassToan9Id,
            LessonId = SeedConstants.ScheduleTestEditableLessonId,
            Title = "Kiểm tra 15 phút — Đại số lớp 9",
            Description = "Đề thi demo (3 câu MCQ). Học sinh Toán 9A dùng để test start / autosave / submit.",
            IsExam = true,
            AssignmentType = "Exam",
            AllowLateSubmission = false,
            AIGenerated = false,
            Deadline = now.AddDays(30),
            DurationMinutes = 45,
            TotalScore = 3.0m,
            CreatedByTeacherId = SeedConstants.TeacherProfileId,
            Status = AssignmentStatuses.Published,
            CreatedAt = now,
            CreatedByUserId = SeedConstants.TeacherUserId
        };

        AddMcq(
            assignment,
            SeedConstants.SeedPublishedExamQuestion1Id,
            orderIndex: 1,
            content: "Giá trị của biểu thức 2x + 3 khi x = 4 là:",
            score: 1.0m,
            options:
            [
                (SeedConstants.SeedPublishedExamQ1OptionAId, "11", true, 1),
                (SeedConstants.SeedPublishedExamQ1OptionBId, "8", false, 2),
                (SeedConstants.SeedPublishedExamQ1OptionCId, "7", false, 3),
                (SeedConstants.SeedPublishedExamQ1OptionDId, "14", false, 4)
            ],
            now);

        AddMcq(
            assignment,
            SeedConstants.SeedPublishedExamQuestion2Id,
            orderIndex: 2,
            content: "Nghiệm của phương trình 3x − 6 = 0 là:",
            score: 1.0m,
            options:
            [
                (SeedConstants.SeedPublishedExamQ2OptionAId, "x = 1", false, 1),
                (SeedConstants.SeedPublishedExamQ2OptionBId, "x = 2", true, 2),
                (SeedConstants.SeedPublishedExamQ2OptionCId, "x = 3", false, 3),
                (SeedConstants.SeedPublishedExamQ2OptionDId, "x = 6", false, 4)
            ],
            now);

        AddMcq(
            assignment,
            SeedConstants.SeedPublishedExamQuestion3Id,
            orderIndex: 3,
            content: "Trong các số sau, số nào là số chính phương?",
            score: 1.0m,
            options:
            [
                (SeedConstants.SeedPublishedExamQ3OptionAId, "12", false, 1),
                (SeedConstants.SeedPublishedExamQ3OptionBId, "18", false, 2),
                (SeedConstants.SeedPublishedExamQ3OptionCId, "16", true, 3),
                (SeedConstants.SeedPublishedExamQ3OptionDId, "20", false, 4)
            ],
            now);

        db.Assignments.Add(assignment);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "AssignmentSeeder: published exam {AssignmentId} with 3 MCQ questions ready.",
            SeedConstants.SeedPublishedExamId);
    }

    private async Task EnsureDraftAssignmentAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var exists = await db.Assignments
            .IgnoreQueryFilters()
            .AnyAsync(a => a.AssignmentId == SeedConstants.SeedDraftAssignmentId, cancellationToken);
        if (exists)
        {
            logger.LogInformation("AssignmentSeeder: draft assignment already present.");
            return;
        }

        var assignment = new Assignment
        {
            AssignmentId = SeedConstants.SeedDraftAssignmentId,
            ClassId = SeedConstants.ClassToan9Id,
            LessonId = SeedConstants.ScheduleTestEditableLessonId,
            SessionId = SeedConstants.ScheduleTestEditableSessionId,
            Title = "Nháp — Ôn tập phương trình bậc nhất",
            Description = "Bản nháp demo. Bấm trên Teacher List để mở wizard review (cần ExamImportReviewSeeder).",
            IsExam = true,
            AssignmentType = "Exam",
            AllowLateSubmission = false,
            AIGenerated = true,
            Deadline = now.AddDays(14),
            DurationMinutes = 30,
            TotalScore = 3.0m,
            CreatedByTeacherId = SeedConstants.TeacherProfileId,
            Status = AssignmentStatuses.Draft,
            CreatedAt = now,
            CreatedByUserId = SeedConstants.TeacherUserId
        };

        AddMcq(
            assignment,
            SeedConstants.SeedDraftAssignmentQuestion1Id,
            orderIndex: 1,
            content: "Giá trị của biểu thức 2x + 3 khi x = 4 là:",
            score: 1.0m,
            options:
            [
                (SeedConstants.SeedDraftAssignmentQ1OptionAId, "11", true, 1),
                (SeedConstants.SeedDraftAssignmentQ1OptionBId, "8", false, 2),
                (SeedConstants.SeedDraftAssignmentQ1OptionCId, "7", false, 3),
                (SeedConstants.SeedDraftAssignmentQ1OptionDId, "14", false, 4)
            ],
            now);

        AddMcq(
            assignment,
            SeedConstants.SeedDraftAssignmentQuestion2Id,
            orderIndex: 2,
            content: "Nghiệm của phương trình 3x − 6 = 0 là:",
            score: 1.0m,
            options:
            [
                (SeedConstants.SeedDraftAssignmentQ2OptionAId, "x = 1", false, 1),
                (SeedConstants.SeedDraftAssignmentQ2OptionBId, "x = 2", true, 2),
                (SeedConstants.SeedDraftAssignmentQ2OptionCId, "x = 3", false, 3),
                (SeedConstants.SeedDraftAssignmentQ2OptionDId, "x = 6", false, 4)
            ],
            now);

        AddMcq(
            assignment,
            SeedConstants.SeedDraftAssignmentQuestion3Id,
            orderIndex: 3,
            content: "Trong các số sau, số nào là số chính phương?",
            score: 1.0m,
            options:
            [
                (SeedConstants.SeedDraftAssignmentQ3OptionAId, "12", false, 1),
                (SeedConstants.SeedDraftAssignmentQ3OptionBId, "18", false, 2),
                (SeedConstants.SeedDraftAssignmentQ3OptionCId, "16", true, 3),
                (SeedConstants.SeedDraftAssignmentQ3OptionDId, "20", false, 4)
            ],
            now);

        db.Assignments.Add(assignment);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "AssignmentSeeder: draft assignment {AssignmentId} ready.",
            SeedConstants.SeedDraftAssignmentId);
    }

    private async Task LinkDraftToReviewJobAsync(
        ApplicationDbContext db,
        CancellationToken cancellationToken)
    {
        var job = await db.ExamImportJobs
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(j => j.JobId == SeedConstants.SeedReviewJobId, cancellationToken);
        if (job is null)
        {
            logger.LogWarning(
                "AssignmentSeeder: seed review job {JobId} missing; draft will not link to wizard.",
                SeedConstants.SeedReviewJobId);
            return;
        }

        if (job.AssignmentId == SeedConstants.SeedDraftAssignmentId)
        {
            return;
        }

        job.AssignmentId = SeedConstants.SeedDraftAssignmentId;
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "AssignmentSeeder: linked review job {JobId} to draft {AssignmentId}.",
            SeedConstants.SeedReviewJobId,
            SeedConstants.SeedDraftAssignmentId);
    }

    private static void AddMcq(
        Assignment assignment,
        Guid questionId,
        int orderIndex,
        string content,
        decimal score,
        (Guid OptionId, string Content, bool IsCorrect, int OrderIndex)[] options,
        DateTime now)
    {
        var question = new AssignmentQuestion
        {
            QuestionId = questionId,
            AssignmentId = assignment.AssignmentId,
            QuestionType = "MCQ",
            Content = content,
            Score = score,
            OrderIndex = orderIndex,
            CreatedAt = now
        };

        foreach (var option in options)
        {
            question.Options.Add(new AssignmentQuestionOption
            {
                OptionId = option.OptionId,
                QuestionId = questionId,
                Content = option.Content,
                IsCorrect = option.IsCorrect,
                OrderIndex = option.OrderIndex,
                CreatedAt = now
            });
        }

        assignment.Questions.Add(question);
    }
}
