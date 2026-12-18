using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Curriculum.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Curriculum;

public sealed class CurriculumCatalogService(ICurriculumRepository curriculumRepository) : ICurriculumCatalog
{
    public async Task<IReadOnlyList<TextbookSeriesItemDto>> ListSeriesAsync(
        Guid subjectId,
        string gradeId,
        CancellationToken cancellationToken = default)
    {
        var gradeLevel = RequireSchoolGrade(gradeId);
        if (subjectId == Guid.Empty)
        {
            throw new BadRequestException("Mã môn học không hợp lệ.", "INVALID_SUBJECT");
        }

        var series = await curriculumRepository.ListSeriesForOfferingAsync(
            subjectId,
            gradeLevel.ToStorageValue(),
            cancellationToken);

        return series
            .Select(item => new TextbookSeriesItemDto(item.TextbookSeriesId, item.Code, item.Name))
            .ToList();
    }

    public async Task<CurriculumTreeDto> GetTreeAsync(
        Guid subjectId,
        string gradeId,
        Guid textbookSeriesId,
        CancellationToken cancellationToken = default)
    {
        var gradeLevel = RequireSchoolGrade(gradeId);
        if (subjectId == Guid.Empty)
        {
            throw new BadRequestException("Mã môn học không hợp lệ.", "INVALID_SUBJECT");
        }

        if (textbookSeriesId == Guid.Empty)
        {
            throw new BadRequestException("Bộ sách không hợp lệ.", "INVALID_TEXTBOOK_SERIES");
        }

        var series = await curriculumRepository.GetSeriesAsync(textbookSeriesId, cancellationToken)
            ?? throw new BadRequestException("Bộ sách không tồn tại.", "INVALID_TEXTBOOK_SERIES");

        var nodes = await curriculumRepository.ListNodesAsync(
            subjectId,
            gradeLevel.ToStorageValue(),
            textbookSeriesId,
            cancellationToken);

        var lessonsByChapter = nodes
            .Where(node => node.NodeType == CurriculumNodeType.Lesson && node.ParentId is not null)
            .GroupBy(node => node.ParentId!.Value)
            .ToDictionary(group => group.Key, group => group.OrderBy(node => node.SortOrder).ToList());
        var knowledgeByLesson = nodes
            .Where(node => node.NodeType == CurriculumNodeType.Knowledge && node.ParentId is not null)
            .GroupBy(node => node.ParentId!.Value)
            .ToDictionary(group => group.Key, group => group.OrderBy(node => node.SortOrder).ToList());

        // A lesson with no knowledge (a bare "Lesson 4" header) has nothing to select or tag.
        var chapters = nodes
            .Where(node => node.NodeType == CurriculumNodeType.Chapter)
            .OrderBy(node => node.SortOrder)
            .Select(chapter =>
            {
                var lessons = (lessonsByChapter.GetValueOrDefault(chapter.CurriculumNodeId) ?? [])
                    .Where(lesson => knowledgeByLesson.ContainsKey(lesson.CurriculumNodeId))
                    .ToList();
                return new CurriculumChapterDto(
                    chapter.CurriculumNodeId,
                    chapter.Name,
                    chapter.SortOrder,
                    lessons.Select(lesson =>
                    {
                        var knowledge = knowledgeByLesson.GetValueOrDefault(lesson.CurriculumNodeId) ?? [];
                        return new CurriculumLessonDto(
                            lesson.CurriculumNodeId,
                            lesson.Name,
                            lesson.SortOrder,
                            knowledge.Select(item => new CurriculumKnowledgeDto(
                                item.CurriculumNodeId,
                                item.Name,
                                item.Requirement,
                                item.SortOrder,
                                item.RequirementLevel)).ToList());
                    }).ToList());
            })
            .Where(chapter => chapter.Lessons.Count > 0)
            .ToList();

        return new CurriculumTreeDto(
            series.TextbookSeriesId,
            series.Name,
            chapters.Count == 0 ? null : nodes.Select(node => node.ProgramLabel).FirstOrDefault(label => !string.IsNullOrWhiteSpace(label)),
            chapters);
    }

    public async Task<ResolvedCurriculumSelection> ResolveKnowledgeAsync(
        Guid subjectId,
        string gradeStorage,
        Guid textbookSeriesId,
        IReadOnlyList<Guid> knowledgeNodeIds,
        CancellationToken cancellationToken = default)
    {
        var ids = (knowledgeNodeIds ?? [])
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        if (ids.Count == 0)
        {
            throw new BadRequestException("Phải chọn ít nhất một nội dung kiến thức.", "INVALID_TOPICS");
        }

        if (!ClassGradeLevels.TryParse(gradeStorage, out _) && !TryParseSchoolGrade(gradeStorage, out _))
        {
            throw new BadRequestException("Khối lớp không hợp lệ.", "INVALID_GRADE");
        }

        var selected = await curriculumRepository.ListByIdsAsync(ids, cancellationToken);
        if (selected.Count != ids.Count
            || selected.Any(node =>
                node.NodeType != CurriculumNodeType.Knowledge
                || node.SubjectId != subjectId
                || !string.Equals(node.GradeLevel, gradeStorage, StringComparison.Ordinal)
                || node.TextbookSeriesId != textbookSeriesId))
        {
            throw new BadRequestException(
                "Kiến thức đã chọn không cùng môn, khối hoặc bộ sách của lớp.",
                "INVALID_TOPICS");
        }

        var lessonIds = selected.Select(node => node.ParentId).OfType<Guid>().Distinct().ToList();
        var lessons = await curriculumRepository.ListByIdsAsync(lessonIds, cancellationToken);
        var chapterIds = lessons.Select(node => node.ParentId).OfType<Guid>().Distinct().ToList();
        var chapters = await curriculumRepository.ListByIdsAsync(chapterIds, cancellationToken);
        var lessonById = lessons.ToDictionary(node => node.CurriculumNodeId);
        var chapterById = chapters.ToDictionary(node => node.CurriculumNodeId);

        var ordered = selected
            .Select(knowledge =>
            {
                lessonById.TryGetValue(knowledge.ParentId ?? Guid.Empty, out var lesson);
                chapterById.TryGetValue(lesson?.ParentId ?? Guid.Empty, out var chapter);
                return (knowledge, lesson, chapter);
            })
            .OrderBy(item => item.chapter?.SortOrder ?? int.MaxValue)
            .ThenBy(item => item.lesson?.SortOrder ?? int.MaxValue)
            .ThenBy(item => item.knowledge.SortOrder)
            .ToList();

        var chapterNames = ordered
            .Select(item => item.chapter?.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var items = ordered
            .Select(item => new ResolvedCurriculumTopic(
                item.knowledge.CurriculumNodeId,
                string.IsNullOrWhiteSpace(item.knowledge.Requirement)
                    ? item.knowledge.Name
                    : $"{item.knowledge.Name}. {item.knowledge.Requirement}",
                item.chapter?.Name,
                item.lesson?.Name))
            .ToList();

        return new ResolvedCurriculumSelection(
            string.Join("; ", chapterNames),
            items.Select(item => item.Text).ToList(),
            items);
    }

    internal static ClassGradeLevel RequireSchoolGrade(string? gradeId)
    {
        if (!TryParseSchoolGrade(gradeId, out var gradeLevel))
        {
            throw new BadRequestException("Khối lớp không hợp lệ.", "INVALID_GRADE");
        }

        return gradeLevel;
    }

    internal static bool TryParseSchoolGrade(string? value, out ClassGradeLevel level)
    {
        level = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (int.TryParse(value, out var number) && number is >= 1 and <= 12)
        {
            level = (ClassGradeLevel)number;
            return true;
        }

        return Enum.TryParse(value, ignoreCase: false, out level)
            && level is >= ClassGradeLevel.Grade1 and <= ClassGradeLevel.Grade12;
    }
}
