namespace TuteClass.Application.Common.Exceptions;

public sealed class UnauthorizedException : Exception
{
    public const string DefaultCode = "Unauthorized";

    public UnauthorizedException()
        : base("Authentication is required.")
    {
        Code = DefaultCode;
    }

    public UnauthorizedException(string message)
        : base(message)
    {
        Code = DefaultCode;
    }

    public UnauthorizedException(string message, string code)
        : base(message)
    {
        Code = code;
    }

    /// <summary>Stable machine-readable code the frontend switches on (for example <c>AccountLocked</c>).</summary>
    public string Code { get; }
}
