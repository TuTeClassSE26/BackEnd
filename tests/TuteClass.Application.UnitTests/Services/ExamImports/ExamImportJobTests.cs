using FluentAssertions;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.ExamImports;

public sealed class ExamImportJobTests
{
    [Fact]
    public void NewExamImportJob_HasExpectedDefaults()
    {
        var job = new ExamImportJob();

        job.JobId.Should().NotBeEmpty();
        job.Status.Should().Be(ExamImportStatus.Queued);
        job.Progress.Should().Be(0);
        job.CurrentStage.Should().Be("Queued");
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

        // 1. Queued -> Uploading
        job.MarkAsUploading("my-bucket", "raw/exam.pdf");
        job.Status.Should().Be(ExamImportStatus.Uploading);
        job.OriginalBucket.Should().Be("my-bucket");
        job.OriginalKey.Should().Be("raw/exam.pdf");
        job.Progress.Should().Be(5);
        job.CurrentStage.Should().Be("Uploading");

        // 2. Uploading -> Processing
        job.MarkAsProcessing(progress: 30, stage: "Parsing AI");
        job.Status.Should().Be(ExamImportStatus.Processing);
        job.Progress.Should().Be(30);
        job.CurrentStage.Should().Be("Parsing AI");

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
        job.Progress.Should().Be(80);

        // 4. ReviewRequired -> Verified
        job.MarkAsVerified();
        job.Status.Should().Be(ExamImportStatus.Verified);
        job.Progress.Should().Be(95);

        // 5. Verified -> Published
        job.MarkAsPublished();
        job.Status.Should().Be(ExamImportStatus.Published);
        job.Progress.Should().Be(100);
        job.CompletedAt.Should().NotBeNull();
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
        job.CurrentStage.Should().Be("Failed");
        job.CompletedAt.Should().NotBeNull();
    }

    [Theory]
    [InlineData(ExamImportStatus.Processing, ExamImportStatus.Published)]
    [InlineData(ExamImportStatus.Failed, ExamImportStatus.Verified)]
    [InlineData(ExamImportStatus.Queued, ExamImportStatus.Verified)]
    [InlineData(ExamImportStatus.Published, ExamImportStatus.Queued)]
    [InlineData(ExamImportStatus.Failed, ExamImportStatus.Processing)]
    [InlineData(ExamImportStatus.ReviewRequired, ExamImportStatus.Uploading)]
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
