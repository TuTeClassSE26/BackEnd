namespace TuteClass.Application.Common.Exceptions;

public sealed class ConflictException : Exception
{
    public ConflictException(string message, string code = "Conflict")
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
    public object? CurrentBindings { get; init; }
}
