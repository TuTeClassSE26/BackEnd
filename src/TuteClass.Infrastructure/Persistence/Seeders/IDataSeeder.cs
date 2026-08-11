namespace TuteClass.Infrastructure.Persistence.Seeders;

public interface IDataSeeder
{
    int Order { get; }

    Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken);
}
