using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules.Validators;

public static class SessionStatusNormalizer
{
    public static bool TryNormalize(string? value, out SessionStatus status)
    {
        status = default;
        var token = value?.Trim();
        if (string.IsNullOrEmpty(token) ||
            !Enum.TryParse(token, ignoreCase: true, out status) ||
            !Enum.IsDefined(status) ||
            !string.Equals(token, status.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            status = default;
            return false;
        }

        return true;
    }
}
