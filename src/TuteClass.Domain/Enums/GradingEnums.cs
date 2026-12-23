namespace TuteClass.Domain.Enums;

public static class GradingStatuses
{
    public const string Ungraded = "UNGRADED";
    public const string AiSuggested = "AI_SUGGESTED";
    public const string AiFailed = "AI_FAILED";
    public const string TeacherConfirmed = "TEACHER_CONFIRMED";
}

public static class GradedByTypes
{
    public const string TeacherManual = "TEACHER_MANUAL";
    public const string AiAssistedApproved = "AI_ASSISTED_APPROVED";
    public const string AiOverridden = "AI_OVERRIDDEN";
}
