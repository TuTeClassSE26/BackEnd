namespace TuteClass.Application.Common.Exceptions;

public sealed class NotFoundException : Exception
{
    public NotFoundException(string message)
        : base(message)
    {
    }

    public NotFoundException(string name, object key)
        : base($"{FormatEntityName(name)} ({key}) was not found.")
    {
    }

    private static string FormatEntityName(string name)
    {
        if (name.EndsWith("Entity", StringComparison.OrdinalIgnoreCase) && name.Length > 6)
        {
            return name[..^6];
        }

        return name;
    }
}
