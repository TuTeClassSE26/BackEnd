using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Application.Services.Assignments;

public interface IExamImportEventService
{
    Task HandleProgressEventAsync(ExamImportProgressEvent evt, CancellationToken cancellationToken = default);

    Task HandleCompletedEventAsync(ExamImportCompletedEvent evt, CancellationToken cancellationToken = default);

    Task HandleFailedEventAsync(ExamImportFailedEvent evt, CancellationToken cancellationToken = default);

    Task HandleQuestionEditCompletedEventAsync(
        QuestionEditCompletedEvent evt,
        CancellationToken cancellationToken = default);

    Task HandleQuestionEditFailedEventAsync(
        QuestionEditFailedEvent evt,
        CancellationToken cancellationToken = default);
}
