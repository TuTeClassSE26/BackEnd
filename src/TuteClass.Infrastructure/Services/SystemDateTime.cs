using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.Services;

public sealed class SystemDateTime : IDateTime
{
    public DateTime UtcNow => DateTime.UtcNow;
}
