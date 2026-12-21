namespace TuteClass.Application.Common.Interfaces;

/// <summary>What the API needs to know to decide whether an already-signed-in user may keep going.</summary>
public sealed record AccountAccessState(string Status, bool IsDeleted)
{
    public bool IsActive => !IsDeleted && string.Equals(Status, "Active", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Short-lived cache of each user's account status, so every authenticated request can be checked
/// without a database round trip. Status changes made through this API invalidate the entry at once.
/// </summary>
public interface IUserAccessCache
{
    /// <returns>The state, or null when the user no longer exists.</returns>
    Task<AccountAccessState?> GetAsync(Guid userId, CancellationToken cancellationToken = default);

    void Invalidate(Guid userId);
}
