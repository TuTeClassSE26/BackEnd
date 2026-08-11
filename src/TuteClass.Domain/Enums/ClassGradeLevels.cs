namespace TuteClass.Domain.Enums;

/// <summary>
/// Helper cho <see cref="ClassGradeLevel"/> — storage value, label hiển thị, validate.
/// </summary>
public static class ClassGradeLevels
{
    public static IReadOnlyList<string> All { get; } =
    [
        "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12",
        "University",
        "College"
    ];

    public static string ToStorageValue(this ClassGradeLevel level) => level switch
    {
        ClassGradeLevel.Grade1 => "1",
        ClassGradeLevel.Grade2 => "2",
        ClassGradeLevel.Grade3 => "3",
        ClassGradeLevel.Grade4 => "4",
        ClassGradeLevel.Grade5 => "5",
        ClassGradeLevel.Grade6 => "6",
        ClassGradeLevel.Grade7 => "7",
        ClassGradeLevel.Grade8 => "8",
        ClassGradeLevel.Grade9 => "9",
        ClassGradeLevel.Grade10 => "10",
        ClassGradeLevel.Grade11 => "11",
        ClassGradeLevel.Grade12 => "12",
        ClassGradeLevel.University => "University",
        ClassGradeLevel.College => "College",
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Unsupported grade level.")
    };

    public static string ToDisplayName(string storageValue) => storageValue switch
    {
        "1" => "Lớp 1",
        "2" => "Lớp 2",
        "3" => "Lớp 3",
        "4" => "Lớp 4",
        "5" => "Lớp 5",
        "6" => "Lớp 6",
        "7" => "Lớp 7",
        "8" => "Lớp 8",
        "9" => "Lớp 9",
        "10" => "Lớp 10",
        "11" => "Lớp 11",
        "12" => "Lớp 12",
        "University" => "Đại học",
        "College" => "Cao đẳng",
        _ => storageValue
    };

    public static string ToDisplayName(this ClassGradeLevel level)
        => ToDisplayName(level.ToStorageValue());

    public static bool IsValid(string? storageValue)
        => !string.IsNullOrWhiteSpace(storageValue) && All.Contains(storageValue);

    public static bool TryParse(string? storageValue, out ClassGradeLevel level)
    {
        level = default;
        if (string.IsNullOrWhiteSpace(storageValue))
        {
            return false;
        }

        level = storageValue switch
        {
            "1" => ClassGradeLevel.Grade1,
            "2" => ClassGradeLevel.Grade2,
            "3" => ClassGradeLevel.Grade3,
            "4" => ClassGradeLevel.Grade4,
            "5" => ClassGradeLevel.Grade5,
            "6" => ClassGradeLevel.Grade6,
            "7" => ClassGradeLevel.Grade7,
            "8" => ClassGradeLevel.Grade8,
            "9" => ClassGradeLevel.Grade9,
            "10" => ClassGradeLevel.Grade10,
            "11" => ClassGradeLevel.Grade11,
            "12" => ClassGradeLevel.Grade12,
            "University" => ClassGradeLevel.University,
            "College" => ClassGradeLevel.College,
            _ => default
        };

        return IsValid(storageValue);
    }
}
