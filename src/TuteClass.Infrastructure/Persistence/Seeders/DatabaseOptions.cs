namespace TuteClass.Infrastructure.Persistence.Seeders;

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    public bool ApplyMigrationsOnStartup { get; set; }

    public bool SeedOnStartup { get; set; }

    public bool AllowReseed { get; set; }
}
