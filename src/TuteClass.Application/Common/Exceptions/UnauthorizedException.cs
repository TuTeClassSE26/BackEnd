namespace TuteClass.Application.Common.Exceptions;

public sealed class UnauthorizedException : Exception
{
    public UnauthorizedException()
        : base("Authentication is required.")
    {
    }

    public UnauthorizedException(string message)
        : base(message)
    {
    }
}
