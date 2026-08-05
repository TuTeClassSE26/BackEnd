using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Users;

public class RefreshToken : SoftDeletableEntity
{
    public Guid RefreshTokenId { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }

    public string? CreatedByIp { get; set; }

    public DateTime? RevokedAt { get; set; }

    public string? RevokedByIp { get; set; }

    public string? ReplacedByTokenHash { get; set; }

    public User User { get; set; } = null!;
}
