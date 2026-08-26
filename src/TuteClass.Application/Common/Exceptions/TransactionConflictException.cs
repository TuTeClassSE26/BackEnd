namespace TuteClass.Application.Common.Exceptions;

public sealed class TransactionConflictException : Exception
{
    public TransactionConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
