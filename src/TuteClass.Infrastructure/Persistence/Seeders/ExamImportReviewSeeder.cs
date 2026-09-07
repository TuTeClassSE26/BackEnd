using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Seeds a ReviewRequired exam-import job + canned result.json so the teacher wizard
/// can be opened without AI / PDF upload. Does not create an Assignment until Publish.
/// </summary>
public sealed class ExamImportReviewSeeder(
    IObjectStorageService objectStorage,
    IOptions<ObjectStorageOptions> storageOptions,
    ILogger<ExamImportReviewSeeder> logger) : IDataSeeder
{
    public int Order => 55;

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var bucket = storageOptions.Value.BucketName;
        if (string.IsNullOrWhiteSpace(bucket))
        {
            logger.LogWarning("ExamImportReviewSeeder: ObjectStorage:BucketName is empty; skipping.");
            return;
        }

        var resultKey = ExamImportStorageKeyHelper.BuildResultKey(SeedConstants.SeedReviewJobId);
        var now = DateTime.UtcNow;

        var job = await db.ExamImportJobs
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(j => j.JobId == SeedConstants.SeedReviewJobId, cancellationToken);

        if (job is null)
        {
            job = new ExamImportJob
            {
                JobId = SeedConstants.SeedReviewJobId,
                DocumentId = SeedConstants.SeedReviewDocumentId,
                TeacherId = SeedConstants.TeacherProfileId,
                ExamName = "Nháp review — Đại số lớp 9 (seed)",
                SubjectId = SeedConstants.SubjectToanId,
                GradeId = ClassGradeLevels.Grade9,
                SessionId = SeedConstants.ScheduleTestEditableSessionId,
                OriginalFileName = "seed-review.pdf",
                ResultBucket = bucket,
                ResultKey = resultKey,
                AssignmentId = null,
                Status = ExamImportStatus.ReviewRequired,
                Progress = 100,
                CurrentStage = "reviewRequired",
                CompletedAt = now,
                CreatedAt = now,
                CreatedByUserId = SeedConstants.TeacherUserId
            };
            db.ExamImportJobs.Add(job);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "ExamImportReviewSeeder: created ReviewRequired job {JobId}.",
                SeedConstants.SeedReviewJobId);
        }
        else if (job.Status == ExamImportStatus.Published)
        {
            // Idempotent: never demote a published seed job.
            logger.LogInformation(
                "ExamImportReviewSeeder: job {JobId} already Published; leaving status and AssignmentId unchanged.",
                SeedConstants.SeedReviewJobId);
        }
        else
        {
            await RepairLegacyDraftLinkAsync(db, job, cancellationToken);

            job.ResultBucket = bucket;
            job.ResultKey = resultKey;
            job.ErrorCode = null;
            job.ErrorMessage = null;
            if (job.Status is not (ExamImportStatus.ReviewRequired or ExamImportStatus.Verified))
            {
                job.Status = ExamImportStatus.ReviewRequired;
                job.Progress = 100;
                job.CurrentStage = "reviewRequired";
                job.CompletedAt ??= now;
            }

            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "ExamImportReviewSeeder: refreshed job {JobId} at status {Status}.",
                SeedConstants.SeedReviewJobId,
                job.Status);
        }

        if (job.Status != ExamImportStatus.Published)
        {
            await EnsureNormalizedScoreCorrectionsAsync(db, job, now, cancellationToken);
        }

        var artifact = BuildParsedResult();
        var json = JsonSerializer.Serialize(artifact);
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        await objectStorage.UploadAsync(
            stream,
            bucket,
            resultKey,
            "application/json",
            cancellationToken);

        logger.LogInformation(
            "ExamImportReviewSeeder: uploaded result artifact to {Bucket}/{Key}.",
            bucket,
            resultKey);
    }

    private async Task RepairLegacyDraftLinkAsync(
        ApplicationDbContext db,
        ExamImportJob job,
        CancellationToken cancellationToken)
    {
        if (job.AssignmentId != SeedConstants.SeedDraftAssignmentId)
        {
            return;
        }

        job.AssignmentId = null;
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "ExamImportReviewSeeder: cleared legacy draft AssignmentId from job {JobId}.",
            job.JobId);
    }

    private async Task EnsureNormalizedScoreCorrectionsAsync(
        ApplicationDbContext db,
        ExamImportJob job,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var corrections = await db.ExamImportQuestionCorrections
            .Where(c => c.JobId == job.JobId)
            .ToListAsync(cancellationToken);

        var seedQuestionIds = new HashSet<Guid>
        {
            SeedConstants.SeedReviewQuestion1Id,
            SeedConstants.SeedReviewQuestion2Id,
            SeedConstants.SeedReviewQuestion3Id
        };

        var onlySeedQuestions = corrections.Count == 0 ||
            corrections.All(c => seedQuestionIds.Contains(c.QuestionId));
        var totalScore = corrections.Sum(c => c.Score);
        var needsRepair = corrections.Count == 0 ||
            (onlySeedQuestions && totalScore != ExamImportScoreRules.RequiredTotalScore);

        if (!needsRepair)
        {
            // Preserve teacher-edited corrections (extra questions or already totaling 10).
            return;
        }

        if (corrections.Count > 0)
        {
            db.ExamImportQuestionCorrections.RemoveRange(corrections);
            await db.SaveChangesAsync(cancellationToken);
        }

        var artifact = BuildParsedResult();
        var normalized = ExamImportResultLoader.BuildNormalizedScoreCorrections(
            job.JobId,
            SeedConstants.TeacherUserId,
            artifact.Questions ?? []);

        foreach (var correction in normalized)
        {
            correction.CreatedAt = now;
            db.ExamImportQuestionCorrections.Add(correction);
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "ExamImportReviewSeeder: ensured score corrections totaling {Total} for job {JobId}.",
            ExamImportScoreRules.RequiredTotalScore,
            job.JobId);
    }

    private static ExamImportParsedResult BuildParsedResult() =>
        new(
            ExamName: "Nháp review — Đại số lớp 9 (seed)",
            Subject: "Toán",
            Grade: "9",
            DurationMinutes: 30,
            TotalScore: ExamImportScoreRules.RequiredTotalScore,
            Questions:
            [
                new ExamImportParsedQuestion(
                    QuestionId: SeedConstants.SeedReviewQuestion1Id,
                    OrderIndex: 1,
                    QuestionType: "MCQ",
                    Content: "Giá trị của biểu thức 2x + 3 khi x = 4 là:",
                    Score: 4.0m,
                    Explanation: null,
                    Choices:
                    [
                        new ExamImportParsedChoice(SeedConstants.SeedReviewQ1OptionAId, "11", true, 1),
                        new ExamImportParsedChoice(SeedConstants.SeedReviewQ1OptionBId, "8", false, 2),
                        new ExamImportParsedChoice(SeedConstants.SeedReviewQ1OptionCId, "7", false, 3),
                        new ExamImportParsedChoice(SeedConstants.SeedReviewQ1OptionDId, "14", false, 4)
                    ],
                    Options: null,
                    ReviewIssues: null),
                new ExamImportParsedQuestion(
                    QuestionId: SeedConstants.SeedReviewQuestion2Id,
                    OrderIndex: 2,
                    QuestionType: "MCQ",
                    Content: "Nghiệm của phương trình 3x − 6 = 0 là:",
                    Score: 3.0m,
                    Explanation: null,
                    Choices:
                    [
                        new ExamImportParsedChoice(SeedConstants.SeedReviewQ2OptionAId, "x = 1", false, 1),
                        new ExamImportParsedChoice(SeedConstants.SeedReviewQ2OptionBId, "x = 2", true, 2),
                        new ExamImportParsedChoice(SeedConstants.SeedReviewQ2OptionCId, "x = 3", false, 3),
                        new ExamImportParsedChoice(SeedConstants.SeedReviewQ2OptionDId, "x = 6", false, 4)
                    ],
                    Options: null,
                    ReviewIssues: null),
                new ExamImportParsedQuestion(
                    QuestionId: SeedConstants.SeedReviewQuestion3Id,
                    OrderIndex: 3,
                    QuestionType: "MCQ",
                    Content: "Trong các số sau, số nào là số chính phương?",
                    Score: 3.0m,
                    Explanation: null,
                    Choices:
                    [
                        new ExamImportParsedChoice(SeedConstants.SeedReviewQ3OptionAId, "12", false, 1),
                        new ExamImportParsedChoice(SeedConstants.SeedReviewQ3OptionBId, "18", false, 2),
                        new ExamImportParsedChoice(SeedConstants.SeedReviewQ3OptionCId, "16", true, 3),
                        new ExamImportParsedChoice(SeedConstants.SeedReviewQ3OptionDId, "20", false, 4)
                    ],
                    Options: null,
                    ReviewIssues: null)
            ],
            ReviewIssues: [],
            DocumentId: SeedConstants.SeedReviewDocumentId);
}
