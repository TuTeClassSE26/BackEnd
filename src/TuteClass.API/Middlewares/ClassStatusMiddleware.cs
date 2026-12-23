using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Middlewares;

/// <summary>
/// Rejects writes to a class an administrator has cancelled, so the user gets an explicit answer (with the
/// administrator's reason) instead of an action that silently does nothing. Only routes that carry a
/// <c>classId</c> are checked, and only non-GET requests: a cancelled class stays readable.
/// Administrators are exempt (they must be able to reopen the class) and a student may still leave.
/// Runs after routing and authentication, before authorization.
/// </summary>
public sealed class ClassStatusMiddleware(RequestDelegate next)
{
    public const string CancelledCode = "ClassCancelled";

    public async Task InvokeAsync(HttpContext context, IClassRepository classRepository)
    {
        if (IsGuardedWrite(context)
            && context.GetRouteValue("classId") is string raw
            && Guid.TryParse(raw, out var classId))
        {
            var state = await classRepository.GetStatusAsync(classId, context.RequestAborted);
            if (state is { } s && string.Equals(s.Status, nameof(ClassStatus.Cancelled), StringComparison.Ordinal))
            {
                var reason = string.IsNullOrWhiteSpace(s.CancelReason) ? "Không có lý do được ghi lại." : s.CancelReason;
                throw new ForbiddenException(
                    $"Lớp học này đã bị quản trị viên huỷ nên không thể thay đổi. Lý do: {reason}",
                    CancelledCode);
            }
        }

        await next(context);
    }

    private static bool IsGuardedWrite(HttpContext context)
    {
        if (HttpMethods.IsGet(context.Request.Method)
            || HttpMethods.IsHead(context.Request.Method)
            || HttpMethods.IsOptions(context.Request.Method))
        {
            return false;
        }

        if (context.User.Identity?.IsAuthenticated != true || context.User.IsInRole(RoleNames.Admin))
        {
            return false;
        }

        var path = context.Request.Path.Value ?? string.Empty;
        return !path.EndsWith("/leave", StringComparison.OrdinalIgnoreCase);
    }
}
