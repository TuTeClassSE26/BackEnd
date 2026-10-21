namespace TuteClass.Domain.Enums;

public static class TuitionInvoiceStatus
{
    public const string Draft = "Draft";
    public const string Review = "Review";
    public const string Unpaid = "Unpaid";
    public const string Pending = "Pending";
    public const string Paid = "Paid";
    public static bool IsUnpublished(string status) => status is Draft or Review;
}
