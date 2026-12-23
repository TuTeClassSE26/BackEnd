using FluentAssertions;
using TuteClass.Domain.Enums;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportJobTests
{
    [Fact]
    public void NewExamImportJob_HasExpectedDefaults()
    {
        var job = new ExamImportJob();

        job.JobId.Should().NotBeEmpty();
        job.DocumentId.Should().NotBeEmpty();
        job.ConcurrencyToken.Should().NotBeEmpty();
        job.Status.Should().Be(ExamImportStatus.Queued);
        job.Progress.Should().Be(0);
        job.CurrentStage.Should().Be("queued");
        job.OriginalBucket.Should().BeNull();
        job.OriginalKey.Should().BeNull();
        job.PreviewBucket.Should().BeNull();
        job.PreviewKey.Should().BeNull();
        job.ResultBucket.Should().BeNull();
        job.ResultKey.Should().BeNull();
        job.ErrorCode.Should().BeNull();
        job.ErrorMessage.Should().BeNull();
        job.CompletedAt.Should().BeNull();
    }

    [Fact]
    public void ValidStatusTransitions_HappyPath_CompletesSuccessfully()
    {
        var job = new ExamImportJob();

        // 1. Queued -> Uploading -> Queued after durable object upload
        job.MarkAsUploading();
        job.Status.Should().Be(ExamImportStatus.Uploading);
        job.OriginalBucket.Should().BeNull();
        job.OriginalKey.Should().BeNull();
        job.Progress.Should().Be(5);
        job.CurrentStage.Should().Be("uploading");

        job.MarkAsQueued("my-bucket", "imports/job/original/source.pdf");
        job.Status.Should().Be(ExamImportStatus.Queued);
        job.OriginalBucket.Should().Be("my-bucket");
        job.OriginalKey.Should().Be("imports/job/original/source.pdf");
        job.Progress.Should().Be(10);
        job.CurrentStage.Should().Be("queued");

        // 2. Queued -> Processing
        job.MarkAsProcessing(progress: 30, stage: "parsing");
        job.Status.Should().Be(ExamImportStatus.Processing);
        job.Progress.Should().Be(30);
        job.CurrentStage.Should().Be("parsing");

        // 3. Processing -> ReviewRequired
        job.MarkAsReviewRequired(
            previewBucket: "my-bucket",
            previewKey: "preview/exam.pdf",
            resultBucket: "my-bucket",
            resultKey: "results/exam.json");
        job.Status.Should().Be(ExamImportStatus.ReviewRequired);
        job.PreviewBucket.Should().Be("my-bucket");
        job.PreviewKey.Should().Be("preview/exam.pdf");
        job.ResultBucket.Should().Be("my-bucket");
        job.ResultKey.Should().Be("results/exam.json");
        job.Progress.Should().Be(100);
        job.CurrentStage.Should().Be("reviewRequired");
        job.CompletedAt.Should().NotBeNull();
        var completedAt = job.CompletedAt;

        // 4. ReviewRequired -> Verified
        job.MarkAsVerified();
        job.Status.Should().Be(ExamImportStatus.Verified);
        job.Progress.Should().Be(100);
        job.CurrentStage.Should().Be("verified");

        // 4b. Verified -> ReviewRequired (reopen)
        job.MarkAsReopenedForReview();
        job.Status.Should().Be(ExamImportStatus.ReviewRequired);
        job.CurrentStage.Should().Be("reviewRequired");

        job.MarkAsVerified();

        // 5. Verified -> Published
        job.MarkAsPublished();
        job.Status.Should().Be(ExamImportStatus.Published);
        job.Progress.Should().Be(100);
        job.CurrentStage.Should().Be("published");
        job.CompletedAt.Should().Be(completedAt);

        // 6. Published -> ReviewRequired (unpublish)
        job.MarkAsReopenedForReview();
        job.Status.Should().Be(ExamImportStatus.ReviewRequired);
        job.CurrentStage.Should().Be("reviewRequired");
    }

    [Fact]
    public void MarkAsFailed_SetsFailedStatusAndErrorDetails()
    {
        var job = new ExamImportJob();
        job.MarkAsUploading("bucket", "key");

        job.MarkAsFailed("AI_PARSING_ERROR", "Could not extract questions from document.");

        job.Status.Should().Be(ExamImportStatus.Failed);
        job.ErrorCode.Should().Be("AI_PARSING_ERROR");
        job.ErrorMessage.Should().Be("Could not extract questions from document.");
        job.CurrentStage.Should().Be("failed");
        job.CompletedAt.Should().NotBeNull();
    }

    [Theory]
    [InlineData(ExamImportStatus.Queued, "QUEUED")]
    [InlineData(ExamImportStatus.Uploading, "UPLOADING")]
    [InlineData(ExamImportStatus.Processing, "PROCESSING")]
    [InlineData(ExamImportStatus.ReviewRequired, "REVIEW_REQUIRED")]
    [InlineData(ExamImportStatus.Verified, "VERIFIED")]
    [InlineData(ExamImportStatus.Published, "PUBLISHED")]
    [InlineData(ExamImportStatus.Failed, "FAILED")]
    public void ToApiValue_MapsEveryStatusToStableContractValue(
        ExamImportStatus status,
        string expected)
    {
        status.ToApiValue().Should().Be(expected);
    }

    [Theory]
    [InlineData(null, "key")]
    [InlineData("", "key")]
    [InlineData("bucket", null)]
    [InlineData("bucket", " ")]
    public void MarkAsQueued_MissingStorageReference_ThrowsArgumentException(string? bucket, string? key)
    {
        var job = new ExamImportJob();
        job.MarkAsUploading();

        var act = () => job.MarkAsQueued(bucket!, key!);

        act.Should().Throw<ArgumentException>();
        job.Status.Should().Be(ExamImportStatus.Uploading);
    }

    [Theory]
    [InlineData(ExamImportStatus.Processing, ExamImportStatus.Published)]
    [InlineData(ExamImportStatus.Failed, ExamImportStatus.Verified)]
    [InlineData(ExamImportStatus.Queued, ExamImportStatus.Verified)]
    [InlineData(ExamImportStatus.Published, ExamImportStatus.Queued)]
    [InlineData(ExamImportStatus.Failed, ExamImportStatus.Processing)]
    [InlineData(ExamImportStatus.ReviewRequired, ExamImportStatus.Uploading)]
    [InlineData(ExamImportStatus.ReviewRequired, ExamImportStatus.Failed)]
    [InlineData(ExamImportStatus.Verified, ExamImportStatus.Failed)]
    public void InvalidStatusTransitions_ThrowsInvalidOperationException(
        ExamImportStatus initialStatus,
        ExamImportStatus targetStatus)
    {
        var job = new ExamImportJob { Status = initialStatus };

        var canTransition = job.CanTransitionTo(targetStatus);
        canTransition.Should().BeFalse();

        var act = () => job.TransitionTo(targetStatus);
        act.Should().Throw<InvalidOperationException>()
            .WithMessage($"*Không thể chuyển trạng thái ExamImportJob từ '{initialStatus}' sang '{targetStatus}'*");
    }
}
