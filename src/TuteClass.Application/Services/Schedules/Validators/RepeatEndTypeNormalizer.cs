using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules.Validators;

public static class RepeatEndTypeNormalizer
{
    public static RepeatEndType Normalize(string? value)
    {
        if (string.Equals(value, "Occurrences", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, nameof(RepeatEndType.AfterOccurrences), StringComparison.OrdinalIgnoreCase))
        {
            return RepeatEndType.AfterOccurrences;
        }

        if (string.Equals(value, nameof(RepeatEndType.UntilDate), StringComparison.OrdinalIgnoreCase))
        {
            return RepeatEndType.UntilDate;
        }

        return RepeatEndType.None;
    }

    public static string ToStored(string? value)
    {
        var normalized = Normalize(value);
        return normalized == RepeatEndType.AfterOccurrences &&
               string.Equals(value, "Occurrences", StringComparison.OrdinalIgnoreCase)
            ? "Occurrences"
            : normalized.ToString();
    }

    /// <summary>
    /// Maps stored RepeatEndType back to API dialect (preserves "Occurrences" when stored that way).
    /// </summary>
    public static string ToApi(string? stored)
    {
        if (string.Equals(stored, "Occurrences", StringComparison.OrdinalIgnoreCase))
        {
            return "Occurrences";
        }

        var normalized = Normalize(stored);
        return normalized switch
        {
            RepeatEndType.AfterOccurrences => "AfterOccurrences",
            RepeatEndType.UntilDate => "UntilDate",
            _ => "None"
        };
    }
}
