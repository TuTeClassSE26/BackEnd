using TuteClass.Application.Services.Curriculum.Models;

namespace TuteClass.Application.Services.Curriculum;

public interface ICurriculumCatalog
{
    Task<IReadOnlyList<TextbookSeriesItemDto>> ListSeriesAsync(
        Guid subjectId,
        string gradeId,
        CancellationToken cancellationToken = default);

    Task<CurriculumTreeDto> GetTreeAsync(
        Guid subjectId,
        string gradeId,
        Guid textbookSeriesId,
        CancellationToken cancellationToken = default);

    Task<ResolvedCurriculumSelection> ResolveKnowledgeAsync(
        Guid subjectId,
        string gradeStorage,
        Guid textbookSeriesId,
        IReadOnlyList<Guid> knowledgeNodeIds,
        CancellationToken cancellationToken = default);
}
