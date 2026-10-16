namespace TuteClass.Domain.Enums;

/// <summary>Persisted STEM visual states and their v2 wire values.</summary>
public static class StemVisualStatus
{
    public const string Pending = "PENDING";
    public const string Processing = "PROCESSING";
    public const string ReviewRequired = "REVIEW_REQUIRED";
    public const string Failed = "FAILED";
    public const string NotRequired = "NOT_REQUIRED";
    public const string Disabled = "DISABLED";
    public const string Unsupported = "UNSUPPORTED";
    public const string BlockedByQuestion = "BLOCKED_BY_QUESTION";
    public const string Stale = "STALE";
    public const string Approved = "APPROVED";
    public const string Removed = "REMOVED";
    public const string Rejected = "REJECTED";
}
