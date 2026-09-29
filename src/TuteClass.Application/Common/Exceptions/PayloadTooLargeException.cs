namespace TuteClass.Application.Common.Exceptions;

public sealed class PayloadTooLargeException : Exception
{
    public PayloadTooLargeException(string message, string code = "Chat.PayloadTooLarge")
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
