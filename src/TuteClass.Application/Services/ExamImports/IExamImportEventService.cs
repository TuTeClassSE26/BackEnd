using TuteClass.Application.Services.ExamImports.Models.AiContracts;

namespace TuteClass.Application.Services.ExamImports;

public interface IExamImportEventService
{
    Task HandleProgressEventAsync(ExamImportProgressEvent evt, CancellationToken cancellationToken = default);

    Task HandleCompletedEventAsync(ExamImportCompletedEvent evt, CancellationToken cancellationToken = default);

    Task HandleFailedEventAsync(ExamImportFailedEvent evt, CancellationToken cancellationToken = default);
}
