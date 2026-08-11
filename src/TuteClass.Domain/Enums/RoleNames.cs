namespace TuteClass.Domain.Enums;

/// <summary>
/// Tên role hệ thống (bảng Roles vẫn là source of truth + HasData).
/// </summary>
public static class RoleNames
{
    public const string Admin = "Admin";
    public const string Teacher = "Teacher";
    public const string Student = "Student";

    public const int AdminRoleId = 1;
    public const int TeacherRoleId = 2;
    public const int StudentRoleId = 3;

    public static bool IsValid(string? roleName)
        => roleName is Admin or Teacher or Student;
}
