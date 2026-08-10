using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Users;

public class UserToken : AuditableEntity
{
    public Guid UserTokenId { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string TokenType { get; set; } = string.Empty;

    public string TokenHash { get; set; } = string.Empty;

    public DateTime ExpiresAt { get; set; }

    public DateTime? UsedAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    public User User { get; set; } = null!;

    public static UserToken Create(
        Guid userId,
        string tokenType,
        string tokenHash,
        DateTime expiresAt)
    {
        if (!UserTokenTypes.IsValid(tokenType))
        {
            throw new ArgumentException("Unsupported user token type.", nameof(tokenType));
        }

        return new UserToken
        {
            UserId = userId,
            TokenType = tokenType,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt
        };
    }

    public bool IsActive(DateTime utcNow)
    {
        return UsedAt is null && RevokedAt is null && ExpiresAt > utcNow;
    }
}
