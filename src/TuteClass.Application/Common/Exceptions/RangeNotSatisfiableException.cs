namespace TuteClass.Application.Common.Exceptions;

public sealed class RangeNotSatisfiableException : Exception
{
    public RangeNotSatisfiableException(string message = "The requested range is not satisfiable.", string code = "Chat.InvalidRange")
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
