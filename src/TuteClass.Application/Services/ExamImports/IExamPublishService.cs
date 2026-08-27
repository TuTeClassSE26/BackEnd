using TuteClass.Application.Services.ExamImports.Models;

namespace TuteClass.Application.Services.ExamImports;

public interface IExamPublishService
{
    Task<PublishedExamResultDto> PublishExamAsync(Guid jobId, CancellationToken cancellationToken = default);
}
