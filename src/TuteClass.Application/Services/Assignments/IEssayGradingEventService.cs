using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Application.Services.Assignments;

public interface IEssayGradingEventService
{
    Task HandleProgressEventAsync(
        EssayGradingProgressEvent evt,
        CancellationToken cancellationToken = default);

    Task HandleCompletedEventAsync(
        EssayGradingCompletedEvent evt,
        CancellationToken cancellationToken = default);

    Task HandleFailedEventAsync(
        EssayGradingFailedEvent evt,
        CancellationToken cancellationToken = default);

    Task HandleRubricBatchCompletedEventAsync(
        RubricBatchCompletedEvent evt,
        CancellationToken cancellationToken = default);

    Task HandleRubricBatchFailedEventAsync(
        RubricBatchFailedEvent evt,
        CancellationToken cancellationToken = default);

    Task HandleSubmissionGradingCompletedEventAsync(
        SubmissionGradingCompletedEvent evt,
        CancellationToken cancellationToken = default);

    Task HandleSubmissionGradingFailedEventAsync(
        SubmissionGradingFailedEvent evt,
        CancellationToken cancellationToken = default);
}
