using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>What applying an AI edit does to the question figure.</summary>
public static class QuestionEditFigureActions
{
    public const string None = "none";
    public const string Keep = "keep";
    public const string Redraw = "redraw";
    public const string Remove = "remove";

    /// <summary>A known action; older AI results without one redraw whenever a figure is needed.</summary>
    public static string Normalize(string? action, bool needsVisual)
    {
        var value = action?.Trim().ToLowerInvariant();
        return value is None or Keep or Redraw or Remove ? value : needsVisual ? Redraw : None;
    }
}

/// <summary>
/// Does a teacher edit change what the question figure must show? A wording edit, a fix of the asked part or
/// a typo keeps the figure valid; a new/removed point, a changed measurement or a new construction step
/// (tangent, altitude...) needs a new figure. Mirrors <c>app/services/stem_visual/figure_edit_impact.py</c>.
/// </summary>
public static class FigureEditImpact
{
    public const string LevelNone = "none";
    public const string LevelWording = "wording";
    public const string LevelFigure = "figure";

    private static readonly Regex LatexCommand = new(@"\\[A-Za-z]+", RegexOptions.Compiled);
    private static readonly Regex PointRun = new(@"(?<![A-Za-zÀ-ỹđĐ])((?:[A-Z](?:'|_?\d)?)+)(?![a-zà-ỹđ])", RegexOptions.Compiled);
    private static readonly Regex Point = new(@"[A-Z](?:'|_?\d)?", RegexOptions.Compiled);
    private static readonly Regex Number = new(@"(?<![\w.,])\d+(?:[.,]\d+)?", RegexOptions.Compiled);
    private static readonly Regex Measurement = new(
        @"[A-Z]{2}\s*=\s*(\d+(?:[.,]\d+)?)|(\d+(?:[.,]\d+)?)\s*(?:cm|dm|mm|m\b|°|độ|\^\s*\{?\s*\\circ)", RegexOptions.Compiled);

    private static readonly string[] ConstructionKeywords =
    [
        "tiếp tuyến", "cát tuyến", "đường cao", "trung tuyến", "phân giác", "trung điểm", "đường kính",
        "vuông góc", "song song", "hình chiếu", "nội tiếp", "ngoại tiếp", "nửa đường tròn", "tia đối",
        "trực tâm", "trọng tâm", "hình vuông", "hình chữ nhật", "hình bình hành", "hình thoi", "hình thang",
        "tam giác đều", "tam giác cân", "tam giác vuông", "cung nhỏ", "cung lớn",
    ];

    public sealed record Result(string Level, IReadOnlyList<string> Reasons);

    /// <summary>Compare the stem the figure was drawn for with the current stem.</summary>
    public static Result Assess(string? drawnStem, string? currentStem, string? drawnSource, string? currentSource, string? visualRole)
    {
        if (Plain(drawnStem) == Plain(currentStem) && Plain(drawnSource) == Plain(currentSource))
            return new(LevelNone, []);
        var reasons = new List<string>();
        if (!string.IsNullOrWhiteSpace(drawnSource) && !string.IsNullOrWhiteSpace(currentSource)
            && Plain(drawnSource) != Plain(currentSource))
            reasons.Add("Dữ kiện dựng hình đã thay đổi.");
        reasons.AddRange(Reasons(drawnStem, currentStem, currentSource ?? drawnSource, visualRole));
        return new(reasons.Count > 0 ? LevelFigure : LevelWording, reasons);
    }

    internal static IReadOnlyList<string> Reasons(string? oldStem, string? newStem, string? figureSource, string? visualRole)
    {
        var source = figureSource?.Trim() ?? string.Empty;
        var oldPoints = Points(oldStem);
        var newPoints = Points(newStem);
        var figurePoints = Points(source);
        var reasons = new List<string>();
        if (visualRole == "data" && source.Length > 0)
        {
            // The student reads the data on the figure: only points or measurements it does not show make it wrong.
            var missing = newPoints.Except(figurePoints).Except(oldPoints).ToHashSet();
            if (missing.Count > 0) reasons.Add($"Đề nhắc tới điểm {Listed(missing)} chưa có trên hình.");
            var added = Measurements(newStem).Except(Measurements(oldStem)).Except(Numbers(source)).ToHashSet();
            if (added.Count > 0) reasons.Add($"Đề có số đo mới ({Listed(added)}) mà hình hiện tại không thể hiện.");
            return reasons;
        }

        var addedPoints = newPoints.Except(oldPoints).Except(figurePoints).ToHashSet();
        var removedPoints = (figurePoints.Count > 0 ? oldPoints.Intersect(figurePoints) : oldPoints).Except(newPoints).ToHashSet();
        if (addedPoints.Count > 0) reasons.Add($"Thêm điểm {Listed(addedPoints)}.");
        if (removedPoints.Count > 0) reasons.Add($"Bỏ điểm {Listed(removedPoints)}.");
        var oldNumbers = Numbers(oldStem);
        var newNumbers = Numbers(newStem);
        HashSet<string> changed;
        if (source.Length > 0)
        {
            var figureNumbers = Numbers(source);
            changed = figureNumbers.Intersect(oldNumbers).Except(newNumbers).ToHashSet();
            changed.UnionWith(newNumbers.Except(oldNumbers).Except(figureNumbers));
        }
        else
        {
            changed = oldNumbers.ToHashSet();
            changed.SymmetricExceptWith(newNumbers);
        }
        if (changed.Count > 0) reasons.Add($"Đổi số liệu ({Listed(changed)}).");
        var oldKeywords = Keywords(oldStem);
        var newKeywords = Keywords(newStem);
        var addedSteps = newKeywords.Except(oldKeywords).Select(step => "+" + step);
        var removedSteps = (source.Length > 0 ? oldKeywords.Intersect(Keywords(source)) : oldKeywords)
            .Except(newKeywords).Select(step => "-" + step);
        var steps = addedSteps.Concat(removedSteps).ToHashSet();
        if (steps.Count > 0) reasons.Add($"Đổi bước dựng hình ({Listed(steps)}).");
        return reasons;
    }

    private static string Plain(string? text)
    {
        var clean = (text ?? string.Empty).Normalize(NormalizationForm.FormC).Replace("$", " ");
        clean = LatexCommand.Replace(clean, " ");
        return Regex.Replace(clean, @"\s+", " ").Trim();
    }

    internal static HashSet<string> Points(string? text)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match run in PointRun.Matches(Plain(text)))
            foreach (Match point in Point.Matches(run.Groups[1].Value))
                found.Add(point.Value);
        return found;
    }

    private static HashSet<string> Numbers(string? text) =>
        Number.Matches(Plain(text)).Select(m => m.Value.Replace(',', '.')).ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> Measurements(string? text) =>
        Measurement.Matches(Plain(text))
            .Select(m => (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Replace(',', '.'))
            .ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> Keywords(string? text)
    {
        var folded = Plain(text).ToLower(CultureInfo.GetCultureInfo("vi-VN"));
        return ConstructionKeywords.Where(folded.Contains).ToHashSet(StringComparer.Ordinal);
    }

    private static string Listed(IEnumerable<string> items) => string.Join(", ", items.OrderBy(x => x, StringComparer.Ordinal));
}
