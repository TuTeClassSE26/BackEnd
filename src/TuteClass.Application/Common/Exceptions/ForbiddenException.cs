namespace TuteClass.Application.Common.Exceptions;

public sealed class ForbiddenException : Exception
{
    public ForbiddenException()
        : base("You do not have permission to perform this action.")
    {
    }

    public ForbiddenException(string message, string code = "Forbidden")
        : base(message)
    {
        Code = code;
    }

    public string Code { get; } = "Forbidden";
}
