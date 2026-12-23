using TuteClass.Domain.Entities.Curriculum;

namespace TuteClass.Application.IRepository;

public interface ICurriculumRepository
{
    Task<IReadOnlyList<TextbookSeries>> ListSeriesForOfferingAsync(
        Guid subjectId,
        string gradeLevel,
        CancellationToken cancellationToken = default);

    Task<TextbookSeries?> GetSeriesAsync(Guid textbookSeriesId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CurriculumNode>> ListNodesAsync(
        Guid subjectId,
        string gradeLevel,
        Guid textbookSeriesId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CurriculumNode>> ListByIdsAsync(
        IReadOnlyCollection<Guid> nodeIds,
        CancellationToken cancellationToken = default);
}
