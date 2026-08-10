using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.Services;

/// <summary>
/// Placeholder until Identity/JWT is wired. Always reports unauthenticated.
/// </summary>
public sealed class CurrentUserStub : ICurrentUser
{
    public Guid? UserId => null;

    public string? Email => null;

    public bool IsAuthenticated => false;

    public string? IpAddress => null;
}
