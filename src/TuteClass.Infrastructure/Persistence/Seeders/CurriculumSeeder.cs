using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

public sealed class CurriculumSeeder(ILogger<CurriculumSeeder> logger) : IDataSeeder
{
    public const string DataFolderName = "data";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly IReadOnlyDictionary<string, Guid> SubjectIds =
        new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase)
        {
            ["toan"] = SeedConstants.SubjectToanId,
            ["ngu-van"] = SeedConstants.SubjectVanId,
            ["tieng-anh"] = SeedConstants.SubjectAnhId,
            ["vat-ly"] = SeedConstants.SubjectLyId,
            ["hoa-hoc"] = SeedConstants.SubjectHoaId,
            ["sinh-hoc"] = SeedConstants.SubjectSinhHocId,
            ["lich-su"] = SeedConstants.SubjectLichSuId,
            ["dia-ly"] = SeedConstants.SubjectDiaLyId,
            ["tin-hoc"] = SeedConstants.SubjectTinHocId
        };

    public int Order => 35;

    public string? DataDirectoryOverride { get; init; }

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        await EnsureSeriesAsync(db, now, cancellationToken);

        var directory = DataDirectoryOverride ?? LocateDataDirectory();
        if (!Directory.Exists(directory))
        {
            logger.LogWarning("CurriculumSeeder: data directory not found at {Directory}.", directory);
            return;
        }

        var desired = ReadSlices(directory, now);
        var existing = await db.CurriculumNodes
            .IgnoreQueryFilters()
            .ToDictionaryAsync(node => node.Code, cancellationToken);

        var desiredCodes = desired.Select(node => node.Code).ToHashSet(StringComparer.Ordinal);
        var added = 0;
        var updated = 0;
        const int saveBatchSize = 300;
        foreach (var nodeType in new[] { CurriculumNodeType.Chapter, CurriculumNodeType.Lesson, CurriculumNodeType.Knowledge })
        {
            var pending = 0;
            foreach (var node in desired.Where(item => item.NodeType == nodeType))
            {
                if (!existing.TryGetValue(node.Code, out var current))
                {
                    db.CurriculumNodes.Add(node);
                    existing[node.Code] = node;
                    added++;
                    pending++;
                }
                else if (ApplyChanges(current, node))
                {
                    updated++;
                    pending++;
                }

                if (pending >= saveBatchSize)
                {
                    await db.SaveChangesAsync(cancellationToken);
                    pending = 0;
                }
            }

            if (pending > 0)
            {
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        var removed = 0;
        foreach (var current in existing.Values.Where(node => !node.IsDeleted && !desiredCodes.Contains(node.Code)))
        {
            current.IsDeleted = true;
            current.DeletedAt = now;
            removed++;
        }

        if (removed > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation(
            "CurriculumSeeder: catalog ready. Added={Added}, Updated={Updated}, Removed={Removed}.",
            added,
            updated,
            removed);
    }

    public static string LocateDataDirectory()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Persistence", "Seeders", "Curriculum", DataFolderName),
            Path.Combine(AppContext.BaseDirectory, "Curriculum", DataFolderName)
        };
        return candidates.FirstOrDefault(Directory.Exists) ?? candidates[0];
    }

    public static Guid IdFromCode(string code)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("tuteclass-curriculum:" + code));
        var bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    private static async Task EnsureSeriesAsync(ApplicationDbContext db, DateTime now, CancellationToken cancellationToken)
    {
        var series = new (Guid Id, string Code, string Name, int SortOrder)[]
        {
            (SeedConstants.TextbookSeriesKnttId, "kntt", "Kết nối tri thức với cuộc sống", 1),
            (SeedConstants.TextbookSeriesCanhDieuId, "cd", "Cánh Diều", 2),
            (SeedConstants.TextbookSeriesChanTroiId, "ctst", "Chân trời sáng tạo", 3)
        };

        var existing = await db.TextbookSeries
            .ToDictionaryAsync(item => item.TextbookSeriesId, cancellationToken);

        foreach (var item in series)
        {
            if (!existing.TryGetValue(item.Id, out var current))
            {
                db.TextbookSeries.Add(new TextbookSeries
                {
                    TextbookSeriesId = item.Id,
                    Code = item.Code,
                    Name = item.Name,
                    SortOrder = item.SortOrder,
                    CreatedAt = now
                });
                continue;
            }

            current.Code = item.Code;
            current.Name = item.Name;
            current.SortOrder = item.SortOrder;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static List<CurriculumNode> ReadSlices(string directory, DateTime now)
    {
        var nodes = new List<CurriculumNode>();
        foreach (var file in Directory.EnumerateFiles(directory, "*.json", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            var slice = JsonSerializer.Deserialize<CurriculumSliceFile>(File.ReadAllText(file), JsonOptions)
                ?? throw new InvalidOperationException($"Curriculum slice is empty: {file}");
            nodes.AddRange(Expand(slice, now, file));
        }

        return nodes;
    }

    private static IEnumerable<CurriculumNode> Expand(CurriculumSliceFile slice, DateTime now, string file)
    {
        if (!SubjectIds.TryGetValue(slice.SubjectSlug, out var subjectId))
        {
            throw new InvalidOperationException($"Unknown subject slug '{slice.SubjectSlug}' in {file}.");
        }

        var seriesId = slice.SeriesCode switch
        {
            "kntt" => SeedConstants.TextbookSeriesKnttId,
            "cd" => SeedConstants.TextbookSeriesCanhDieuId,
            "ctst" => SeedConstants.TextbookSeriesChanTroiId,
            _ => throw new InvalidOperationException($"Unknown series '{slice.SeriesCode}' in {file}.")
        };

        if (slice.Grade is < 1 or > 12)
        {
            throw new InvalidOperationException($"Grade {slice.Grade} is outside 1-12 in {file}.");
        }

        var gradeLevel = ((ClassGradeLevel)slice.Grade).ToStorageValue();
        var chapters = slice.Chapters ?? [];
        for (var chapterIndex = 0; chapterIndex < chapters.Count; chapterIndex++)
        {
            var chapter = chapters[chapterIndex];
            var chapterCode = $"{slice.SeriesCode}.{slice.SubjectSlug}.{slice.Grade}.ch{chapterIndex + 1:00}";
            var chapterId = IdFromCode(chapterCode);
            yield return CreateNode(chapterId, null, CurriculumNodeType.Chapter, chapterCode, chapter.Name, null, null, chapterIndex + 1);

            var lessons = chapter.Lessons ?? [];
            for (var lessonIndex = 0; lessonIndex < lessons.Count; lessonIndex++)
            {
                var lesson = lessons[lessonIndex];
                var lessonCode = $"{chapterCode}.b{lessonIndex + 1:00}";
                var lessonId = IdFromCode(lessonCode);
                yield return CreateNode(lessonId, chapterId, CurriculumNodeType.Lesson, lessonCode, lesson.Name, null, null, lessonIndex + 1);

                // "index" pins a row's code after junk rows before it were removed, so kNN never shifts.
                var knowledge = lesson.Knowledge ?? [];
                var previousIndex = 0;
                for (var knowledgeIndex = 0; knowledgeIndex < knowledge.Count; knowledgeIndex++)
                {
                    var item = knowledge[knowledgeIndex];
                    var index = item.Index ?? knowledgeIndex + 1;
                    if (index <= previousIndex)
                    {
                        throw new InvalidOperationException(
                            $"Knowledge index {index} in lesson '{lesson.Name}' must be greater than {previousIndex} in {file}.");
                    }

                    previousIndex = index;
                    var knowledgeCode = $"{lessonCode}.k{index:00}";
                    yield return CreateNode(
                        IdFromCode(knowledgeCode),
                        lessonId,
                        CurriculumNodeType.Knowledge,
                        knowledgeCode,
                        item.Name,
                        item.Requirement,
                        item.CognitiveLevel,
                        index);
                }
            }
        }

        CurriculumNode CreateNode(
            Guid id,
            Guid? parentId,
            CurriculumNodeType nodeType,
            string code,
            string name,
            string? requirement,
            string? requirementLevel,
            int sortOrder) => new()
        {
            CurriculumNodeId = id,
            SubjectId = subjectId,
            TextbookSeriesId = seriesId,
            ParentId = parentId,
            GradeLevel = gradeLevel,
            NodeType = nodeType,
            Code = code,
            Name = name.Trim(),
            Requirement = string.IsNullOrWhiteSpace(requirement) ? null : requirement.Trim(),
            RequirementLevel = AllowedLevel(requirementLevel),
            ProgramLabel = string.IsNullOrWhiteSpace(slice.ProgramLabel) ? null : slice.ProgramLabel.Trim(),
            SortOrder = sortOrder,
            CreatedAt = now,
            IsDeleted = false
        };
    }

    private static bool ApplyChanges(CurriculumNode current, CurriculumNode desired)
    {
        var changed = false;
        changed |= Assign(current.SubjectId != desired.SubjectId, () => current.SubjectId = desired.SubjectId);
        changed |= Assign(current.TextbookSeriesId != desired.TextbookSeriesId, () => current.TextbookSeriesId = desired.TextbookSeriesId);
        changed |= Assign(current.ParentId != desired.ParentId, () => current.ParentId = desired.ParentId);
        changed |= Assign(current.GradeLevel != desired.GradeLevel, () => current.GradeLevel = desired.GradeLevel);
        changed |= Assign(current.NodeType != desired.NodeType, () => current.NodeType = desired.NodeType);
        changed |= Assign(current.Name != desired.Name, () => current.Name = desired.Name);
        changed |= Assign(current.Requirement != desired.Requirement, () => current.Requirement = desired.Requirement);
        changed |= Assign(current.RequirementLevel != desired.RequirementLevel, () => current.RequirementLevel = desired.RequirementLevel);
        changed |= Assign(current.ProgramLabel != desired.ProgramLabel, () => current.ProgramLabel = desired.ProgramLabel);
        changed |= Assign(current.SortOrder != desired.SortOrder, () => current.SortOrder = desired.SortOrder);
        changed |= Assign(current.IsDeleted, () =>
        {
            current.IsDeleted = false;
            current.DeletedAt = null;
            current.DeletedByUserId = null;
        });
        if (changed)
        {
            current.UpdatedAt = desired.CreatedAt;
        }

        return changed;
    }

    private static string? AllowedLevel(string? level)
    {
        return level is "Recognize" or "Understand" or "Apply" or "ApplyHigh" ? level : null;
    }

    private static bool Assign(bool shouldAssign, Action assign)
    {
        if (!shouldAssign)
        {
            return false;
        }

        assign();
        return true;
    }

    private sealed class CurriculumSliceFile
    {
        public string SeriesCode { get; set; } = string.Empty;
        public string SubjectSlug { get; set; } = string.Empty;
        public int Grade { get; set; }
        public string? ProgramLabel { get; set; }
        public List<CurriculumSliceChapter> Chapters { get; set; } = [];
    }

    private sealed class CurriculumSliceChapter
    {
        public string Name { get; set; } = string.Empty;
        public List<CurriculumSliceLesson> Lessons { get; set; } = [];
    }

    private sealed class CurriculumSliceLesson
    {
        public string Name { get; set; } = string.Empty;
        public List<CurriculumSliceKnowledge> Knowledge { get; set; } = [];
    }

    private sealed class CurriculumSliceKnowledge
    {
        public string Name { get; set; } = string.Empty;
        public string? Requirement { get; set; }
        public string? CognitiveLevel { get; set; }
        public int? Index { get; set; }
    }
}
