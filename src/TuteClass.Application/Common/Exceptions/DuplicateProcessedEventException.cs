namespace TuteClass.Application.Common.Exceptions;

public sealed class DuplicateProcessedEventException : Exception
{
    public DuplicateProcessedEventException()
        : base("The integration event has already been processed.")
    {
    }
}
