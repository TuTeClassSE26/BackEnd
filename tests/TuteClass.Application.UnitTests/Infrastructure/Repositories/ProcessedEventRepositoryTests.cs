using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Repositories;

public sealed class ProcessedEventRepositoryTests
{
    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options);
    }

    [Fact]
    public async Task HasBeenProcessedAsync_ReturnsFalseWhenNotExists_ReturnsTrueWhenExists()
    {
        await using var context = CreateDbContext();
        var repository = new ProcessedEventRepository(context);

        var notProcessed = await repository.HasBeenProcessedAsync("evt-unknown");
        notProcessed.Should().BeFalse();

        var processed = new ProcessedEvent
        {
            EventId = "evt-123",
            JobId = Guid.NewGuid(),
            EventType = "PROGRESS",
            ProcessedAt = DateTime.UtcNow
        };

        await repository.AddAsync(processed);
        await context.SaveChangesAsync();

        var isProcessed = await repository.HasBeenProcessedAsync("evt-123");
        isProcessed.Should().BeTrue();
    }
}
