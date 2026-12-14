namespace TuteClass.Application.Services.EssayGrading;

/// <summary>
/// Common student mistakes of a rubric. They are sent to the AI grader, so every source
/// (AI generation, batch generation, teacher save) is cleaned the same way and the grading
/// prompt stays bounded. The AI service applies the same count limit.
/// </summary>
internal static class CommonPitfallRules
{
    public const int MaxCount = 5;
    public const int MaxLength = 500;

    public static IReadOnlyList<string>? Clean(IReadOnlyList<string>? pitfalls)
    {
        if (pitfalls is null) return null;
        var cleaned = pitfalls
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => n.Trim())
            .Select(n => n.Length > MaxLength ? n[..MaxLength] : n)
            .Take(MaxCount)
            .ToList();
        return cleaned.Count > 0 ? cleaned : null;
    }

    /// <summary>The AI's remaining self-check doubts about a generated draft, bounded the same way.</summary>
    public static IReadOnlyList<string>? CleanReviewWarnings(IReadOnlyList<string>? warnings) => Clean(warnings);
}
