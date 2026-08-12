namespace TuteClass.Application.Common.Exceptions;

public sealed class ForbiddenException : Exception
{
    public ForbiddenException()
        : base("Access is forbidden.")
    {
    }

    public ForbiddenException(string message)
        : base(message)
    {
    }
}
