using System.Text.RegularExpressions;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Services.Analytics;

/// <summary>
/// Builds teacher-facing highlight names with chapter/lesson context:
/// LESSON → "Chương X Bài Y: …"; KNOWLEDGE → "Chương X Bài Y: Dạng bài …".
/// </summary>
public static partial class CurriculumHighlightLabel
{
    private const string KnowledgeFormPrefix = "Dạng bài";

    [GeneratedRegex(@"^(Chương|Bài)\s+(\d+)\s*:?\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LeadingUnitRegex();

    public static string ForKnowledgeNode(
        AssessmentItem item,
        IReadOnlyList<AssessmentItem> fullAssessment)
    {
        var bare = StripMasterySuffix(item.DisplayLabel) ?? item.TargetRef;
        if (!IsNodeLevel(item, "LESSON") && !IsNodeLevel(item, "KNOWLEDGE"))
        {
            return bare;
        }

        var chapter = FindAncestor(fullAssessment, item, "CHAPTER");
        var lesson = IsNodeLevel(item, "LESSON")
            ? item
            : FindAncestor(fullAssessment, item, "LESSON");

        var chapterShort = ShortUnitLabel(chapter is null ? null : StripMasterySuffix(chapter.DisplayLabel), "Chương");
        var lessonSource = IsNodeLevel(item, "LESSON") ? bare : StripMasterySuffix(lesson?.DisplayLabel);
        var (lessonShort, lessonBody) = SplitUnit(lessonSource, "Bài");

        if (IsNodeLevel(item, "LESSON"))
        {
            var body = string.IsNullOrWhiteSpace(lessonBody) ? bare : lessonBody;
            return Compose(chapterShort, lessonShort, body);
        }

        // KNOWLEDGE / nội dung cần đạt — "Chương X Bài Y: Dạng bài <tên yêu cầu>".
        return Compose(chapterShort, lessonShort, WithDangBaiPrefix(bare));
    }

    private static string WithDangBaiPrefix(string knowledgeName)
    {
        var name = knowledgeName.Trim();
        if (name.StartsWith(KnowledgeFormPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return name;
        }

        return $"{KnowledgeFormPrefix} {name}";
    }

    private static string Compose(string? chapterShort, string? lessonShort, string body)
    {
        body = body.Trim();
        var prefix = string.Join(
            " ",
            new[] { chapterShort, lessonShort }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (string.IsNullOrWhiteSpace(prefix))
        {
            return body;
        }

        // Avoid "Chương 1 Bài 2: Chương 1 Bài 2: …" if body already starts with the same units.
        if (body.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return body;
        }

        return $"{prefix}: {body}";
    }

    private static string? ShortUnitLabel(string? display, string fallbackUnit)
    {
        var (shortLabel, _) = SplitUnit(display, fallbackUnit);
        return shortLabel;
    }

    private static (string? ShortLabel, string Body) SplitUnit(string? display, string fallbackUnit)
    {
        if (string.IsNullOrWhiteSpace(display))
        {
            return (null, "");
        }

        var match = LeadingUnitRegex().Match(display.Trim());
        if (!match.Success)
        {
            return (null, display.Trim());
        }

        var unit = match.Groups[1].Value;
        // Normalize casing to "Chương"/"Bài"
        unit = unit.Equals("Bài", StringComparison.OrdinalIgnoreCase) ? "Bài"
            : unit.Equals("Chương", StringComparison.OrdinalIgnoreCase) ? "Chương"
            : fallbackUnit;
        var number = match.Groups[2].Value;
        var body = match.Groups[3].Value.Trim();
        return ($"{unit} {number}", body);
    }

    private static AssessmentItem? FindAncestor(
        IReadOnlyList<AssessmentItem> fullAssessment,
        AssessmentItem child,
        string level)
    {
        return fullAssessment
            .Where(item =>
                IsNodeLevel(item, level)
                && IsDescendantKey(child.TargetRef, item.TargetRef))
            .OrderByDescending(item => item.TargetRef.Length)
            .FirstOrDefault();
    }

    private static bool IsNodeLevel(AssessmentItem item, string level)
    {
        var colon = item.AssessmentId.IndexOf(':');
        if (colon <= 0) return false;
        return item.AssessmentId.AsSpan(0, colon).Equals(level, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsDescendantKey(string childKey, string parentKey) =>
        childKey.StartsWith(parentKey + ".", StringComparison.OrdinalIgnoreCase);

    private static string? StripMasterySuffix(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            return null;
        }

        ReadOnlySpan<string> suffixes =
        [
            ": Tốt",
            ": Cần cải thiện",
            ": Một phần",
            ": Chưa đủ dữ liệu"
        ];

        foreach (var suffix in suffixes)
        {
            if (label.EndsWith(suffix, StringComparison.Ordinal))
            {
                return label[..^suffix.Length].TrimEnd();
            }
        }

        return label;
    }
}
