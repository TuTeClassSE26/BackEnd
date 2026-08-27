using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Application.Services.ExamImports.Models;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Seeds a ReviewRequired exam-import job + canned result.json so the teacher wizard
/// can be opened without AI / PDF upload.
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
        else
        {
            job.ResultBucket = bucket;
            job.ResultKey = resultKey;
            job.Status = ExamImportStatus.ReviewRequired;
            job.Progress = 100;
            job.CurrentStage = "reviewRequired";
            job.ErrorCode = null;
            job.ErrorMessage = null;
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "ExamImportReviewSeeder: refreshed ReviewRequired job {JobId}.",
                SeedConstants.SeedReviewJobId);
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

    private static ExamImportParsedResult BuildParsedResult() =>
        new(
            ExamName: "Nháp review — Đại số lớp 9 (seed)",
            Subject: "Toán",
            Grade: "9",
            DurationMinutes: 30,
            TotalScore: 3.0m,
            Questions:
            [
                new ExamImportParsedQuestion(
                    QuestionId: SeedConstants.SeedReviewQuestion1Id,
                    OrderIndex: 1,
                    QuestionType: "MCQ",
                    Content: "Giá trị của biểu thức 2x + 3 khi x = 4 là:",
                    Score: 1.0m,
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
                    Score: 1.0m,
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
                    Score: 1.0m,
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
