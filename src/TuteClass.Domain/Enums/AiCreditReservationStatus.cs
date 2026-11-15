namespace TuteClass.Domain.Enums;

public enum AiCreditReservationStatus
{
    /// <summary>Credits are held; the AI call or job has not finished.</summary>
    Reserved,

    /// <summary>Finished; the real usage was charged and the hold removed.</summary>
    Settled,

    /// <summary>Failed or cancelled before any usage; the hold was returned.</summary>
    Released,

    /// <summary>Hold returned by the expiry job because no result arrived in time.</summary>
    Expired
}
