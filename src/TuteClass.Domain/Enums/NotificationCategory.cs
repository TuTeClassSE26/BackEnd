namespace TuteClass.Domain.Enums;

public static class NotificationCategory
{
    public const string Membership = "membership";
    public const string Schedule = "schedule";
    public const string Assignment = "assignment";
    public const string Submission = "submission";
    public const string Result = "result";
    public const string Chat = "chat";
    public const string Attendance = "attendance";
    public const string Material = "material";

    public static readonly IReadOnlyList<string> All =
    [
        Membership,
        Schedule,
        Assignment,
        Submission,
        Result,
        Chat,
        Attendance,
        Material
    ];

    public static bool IsKnown(string? value)
        => value is Membership or Schedule or Assignment or Submission or Result or Chat or Attendance or Material;
}
