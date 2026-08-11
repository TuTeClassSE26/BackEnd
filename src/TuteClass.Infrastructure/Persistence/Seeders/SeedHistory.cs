namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Marker version của runtime seed. Không dùng soft-delete.
/// </summary>
public sealed class SeedHistory
{
    public int Id { get; set; } = 1;

    public string Version { get; set; } = string.Empty;

    public DateTime AppliedAtUtc { get; set; }
}
