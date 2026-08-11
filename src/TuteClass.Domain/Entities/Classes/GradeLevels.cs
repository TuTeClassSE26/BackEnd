namespace TuteClass.Domain.Entities.Classes;

public static class GradeLevels
{
    public const string Grade6 = "Grade6";
    public const string Grade7 = "Grade7";
    public const string Grade8 = "Grade8";
    public const string Grade9 = "Grade9";
    public const string Grade10 = "Grade10";
    public const string Grade11 = "Grade11";
    public const string Grade12 = "Grade12";
    public const string University = "University";
    public const string College = "College";
    public const string Other = "Other";

    public static readonly IReadOnlySet<string> AllowedValues = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        Grade6,
        Grade7,
        Grade8,
        Grade9,
        Grade10,
        Grade11,
        Grade12,
        University,
        College,
        Other
    };

    public static bool IsValid(string? gradeLevel)
    {
        return !string.IsNullOrWhiteSpace(gradeLevel) && AllowedValues.Contains(gradeLevel);
    }
}
