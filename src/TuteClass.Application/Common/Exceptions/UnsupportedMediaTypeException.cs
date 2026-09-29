namespace TuteClass.Application.Common.Exceptions;

public sealed class UnsupportedMediaTypeException : Exception
{
    public UnsupportedMediaTypeException(string message, string code = "Chat.UnsupportedMedia")
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
