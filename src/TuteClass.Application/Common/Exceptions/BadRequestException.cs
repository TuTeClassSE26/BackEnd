namespace TuteClass.Application.Common.Exceptions;

public sealed class BadRequestException : Exception
{
    public BadRequestException(string message, string code = "BadRequest")
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
