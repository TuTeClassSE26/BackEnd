using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Seeds a published MCQ exam on Toán 9A for student attempt demos.
/// Exam-import drafts are represented only by ExamImportReviewSeeder (no draft Assignment).
/// Idempotent: safe to re-run for targeted repairs without wiping user data.
/// </summary>
public sealed class AssignmentSeeder(ILogger<AssignmentSeeder> logger) : IDataSeeder
{
    public int Order => 60;

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        await EnsurePublishedExamAsync(db, now, cancellationToken);
        await RepairLegacySeedDraftAsync(db, cancellationToken);
    }

    private async Task EnsurePublishedExamAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var existing = await db.Assignments
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(
                a => a.AssignmentId == SeedConstants.SeedPublishedExamId,
                cancellationToken);

        if (existing is not null)
        {
            await RepairPublishedExamSessionLinkAsync(db, existing, cancellationToken);
            return;
        }

        var assignment = new Assignment
        {
            AssignmentId = SeedConstants.SeedPublishedExamId,
            ClassId = SeedConstants.ClassToan9Id,
            SessionId = SeedConstants.ScheduleTestEditableSessionId,
            LessonId = SeedConstants.ScheduleTestEditableLessonId,
            Title = "Kiểm tra 15 phút — Đại số lớp 9",
            Description = "Đề thi demo (3 câu MCQ). Học sinh Toán 9A dùng để test start / autosave / submit.",
            IsExam = true,
            AssignmentType = "Exam",
            AllowLateSubmission = false,
            AIGenerated = false,
            Deadline = now.AddDays(30),
            DurationMinutes = 45,
            TotalScore = 10.0m,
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
            score: 4.0m,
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
            score: 3.0m,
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
            score: 3.0m,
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
            "AssignmentSeeder: published exam {AssignmentId} linked to session {SessionId}.",
            SeedConstants.SeedPublishedExamId,
            SeedConstants.ScheduleTestEditableSessionId);
    }

    private async Task RepairPublishedExamSessionLinkAsync(
        ApplicationDbContext db,
        Assignment existing,
        CancellationToken cancellationToken)
    {
        var changed = false;

        if (existing.SessionId != SeedConstants.ScheduleTestEditableSessionId)
        {
            existing.SessionId = SeedConstants.ScheduleTestEditableSessionId;
            changed = true;
            logger.LogInformation(
                "AssignmentSeeder: repaired SessionId on seed published exam {AssignmentId} → {SessionId}.",
                existing.AssignmentId,
                SeedConstants.ScheduleTestEditableSessionId);
        }

        if (existing.LessonId is null)
        {
            existing.LessonId = SeedConstants.ScheduleTestEditableLessonId;
            changed = true;
        }

        if (changed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            logger.LogInformation("AssignmentSeeder: published exam already present with correct SessionId.");
        }
    }

    private async Task RepairLegacySeedDraftAsync(
        ApplicationDbContext db,
        CancellationToken cancellationToken)
    {
        var draft = await db.Assignments
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(
                a => a.AssignmentId == SeedConstants.SeedDraftAssignmentId,
                cancellationToken);

        var job = await db.ExamImportJobs
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(j => j.JobId == SeedConstants.SeedReviewJobId, cancellationToken);

        var changed = false;

        // Verified (or any non-Published) seed job still linked to the legacy Draft assignment.
        if (job is not null &&
            job.Status != ExamImportStatus.Published &&
            job.AssignmentId == SeedConstants.SeedDraftAssignmentId)
        {
            job.AssignmentId = null;
            changed = true;
            logger.LogInformation(
                "AssignmentSeeder: cleared legacy draft link from review job {JobId} (was status {Status}).",
                SeedConstants.SeedReviewJobId,
                job.Status);
        }

        if (draft is not null && !draft.IsDeleted)
        {
            draft.IsDeleted = true;
            draft.DeletedAt = DateTime.UtcNow;
            draft.DeletedByUserId = SeedConstants.TeacherUserId;
            changed = true;
            logger.LogInformation(
                "AssignmentSeeder: soft-deleted legacy seed draft assignment {AssignmentId}.",
                SeedConstants.SeedDraftAssignmentId);
        }

        if (changed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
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
