using System.Security.Claims;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Auth;

namespace TuteClass.API.Middlewares;

/// <summary>
/// Stops a signed-in user whose account an administrator has since locked or removed. A JWT stays valid until it
/// expires, so without this check a locked user could keep calling the API (and reconnect SignalR) until then.
/// Runs after authentication so the token's user is known, and before authorization.
/// </summary>
public sealed class AccountStatusMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IUserAccessCache accessCache)
    {
        var userIdClaim = context.User.Identity?.IsAuthenticated == true
            ? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            : null;

        if (Guid.TryParse(userIdClaim, out var userId))
        {
            var state = await accessCache.GetAsync(userId, context.RequestAborted);
            if (state is null || !state.IsActive)
            {
                throw new UnauthorizedException(
                    AccountMessages.Locked(state?.Status),
                    AccountMessages.LockedCode);
            }
        }

        await next(context);
    }
}
