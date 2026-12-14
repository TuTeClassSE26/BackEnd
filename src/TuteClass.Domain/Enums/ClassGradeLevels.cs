namespace TuteClass.Domain.Enums;

/// <summary>
/// Helper cho <see cref="ClassGradeLevel"/> — storage value, label hiển thị, validate.
/// </summary>
public static class ClassGradeLevels
{
    public const string Grade1 = "Grade1";
    public const string Grade2 = "Grade2";
    public const string Grade3 = "Grade3";
    public const string Grade4 = "Grade4";
    public const string Grade5 = "Grade5";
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

    public static IReadOnlyList<string> All { get; } =
    [
        Grade6, Grade7, Grade8, Grade9, Grade10, Grade11, Grade12,
        University, College, Other
    ];

    public static IReadOnlyList<ClassGradeLevel> CreateClassOptions { get; } =
    [
        ClassGradeLevel.Grade6,
        ClassGradeLevel.Grade7,
        ClassGradeLevel.Grade8,
        ClassGradeLevel.Grade9,
        ClassGradeLevel.Grade10,
        ClassGradeLevel.Grade11,
        ClassGradeLevel.Grade12,
        ClassGradeLevel.University,
        ClassGradeLevel.College,
        ClassGradeLevel.Other
    ];

    public static string ToStorageValue(this ClassGradeLevel level) => level switch
    {
        ClassGradeLevel.Grade1 => Grade1,
        ClassGradeLevel.Grade2 => Grade2,
        ClassGradeLevel.Grade3 => Grade3,
        ClassGradeLevel.Grade4 => Grade4,
        ClassGradeLevel.Grade5 => Grade5,
        ClassGradeLevel.Grade6 => Grade6,
        ClassGradeLevel.Grade7 => Grade7,
        ClassGradeLevel.Grade8 => Grade8,
        ClassGradeLevel.Grade9 => Grade9,
        ClassGradeLevel.Grade10 => Grade10,
        ClassGradeLevel.Grade11 => Grade11,
        ClassGradeLevel.Grade12 => Grade12,
        ClassGradeLevel.University => University,
        ClassGradeLevel.College => College,
        ClassGradeLevel.Other => Other,
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Unsupported grade level.")
    };

    public static string ToDisplayName(string storageValue) => storageValue switch
    {
        Grade1 => "Lớp 1",
        Grade2 => "Lớp 2",
        Grade3 => "Lớp 3",
        Grade4 => "Lớp 4",
        Grade5 => "Lớp 5",
        Grade6 => "Lớp 6",
        Grade7 => "Lớp 7",
        Grade8 => "Lớp 8",
        Grade9 => "Lớp 9",
        Grade10 => "Lớp 10",
        Grade11 => "Lớp 11",
        Grade12 => "Lớp 12",
        University => "Đại học",
        College => "Cao đẳng",
        Other => "Khác",
        _ => storageValue
    };

    public static string ToDisplayName(this ClassGradeLevel level)
        => ToDisplayName(level.ToStorageValue());

    public static string ToContractValue(this ClassGradeLevel level)
        => level.ToString();

    public static string ToCreateOptionLabel(this ClassGradeLevel level) => level switch
    {
        >= ClassGradeLevel.Grade1 and <= ClassGradeLevel.Grade12 => ((int)level).ToString(),
        ClassGradeLevel.University => "Đại học",
        ClassGradeLevel.College => "Cao đẳng",
        ClassGradeLevel.Other => "Khác",
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Unsupported grade level.")
    };

    /// <summary>School grade 1–12 of a stored level ("Grade9" → 9); null for University/College/Other or unknown values.</summary>
    public static int? ToSchoolGrade(string? storageValue)
    {
        if (string.IsNullOrWhiteSpace(storageValue)
            || !storageValue.StartsWith("Grade", StringComparison.OrdinalIgnoreCase)) return null;
        return int.TryParse(storageValue.AsSpan(5), out var grade) && grade is >= 1 and <= 12 ? grade : null;
    }

    public static bool IsValid(string? storageValue)
        => !string.IsNullOrWhiteSpace(storageValue) && All.Contains(storageValue);

    public static bool TryParse(string? value, out ClassGradeLevel level)
    {
        level = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        level = value switch
        {
            Grade1 => ClassGradeLevel.Grade1,
            Grade2 => ClassGradeLevel.Grade2,
            Grade3 => ClassGradeLevel.Grade3,
            Grade4 => ClassGradeLevel.Grade4,
            Grade5 => ClassGradeLevel.Grade5,
            Grade6 => ClassGradeLevel.Grade6,
            Grade7 => ClassGradeLevel.Grade7,
            Grade8 => ClassGradeLevel.Grade8,
            Grade9 => ClassGradeLevel.Grade9,
            Grade10 => ClassGradeLevel.Grade10,
            Grade11 => ClassGradeLevel.Grade11,
            Grade12 => ClassGradeLevel.Grade12,
            University => ClassGradeLevel.University,
            College => ClassGradeLevel.College,
            Other => ClassGradeLevel.Other,
            _ when Enum.TryParse<ClassGradeLevel>(value, ignoreCase: false, out var contractLevel) &&
                   Enum.IsDefined(contractLevel) => contractLevel,
            _ => default
        };

        return IsValid(value);
    }
}
