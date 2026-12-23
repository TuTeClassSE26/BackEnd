namespace TuteClass.Domain.Enums;

public static class AssignmentStatuses
{
    public const string Draft = "Draft";
    public const string Published = "Published";
    public const string Closed = "Closed";
}

public static class AttemptStatuses
{
    public const string InProgress = "InProgress";
    public const string Submitted = "Submitted";
    public const string Graded = "Graded";
    public const string Expired = "Expired";
    public const string Failed = "Failed";

    /// <summary>
    /// Whether the attempt has its final score: graded, or timed out with nothing left for the teacher
    /// (an attempt that times out with essays to grade becomes Submitted instead).
    /// </summary>
    public static bool HasFinalScore(string? status) => status is Graded or Expired;
}
