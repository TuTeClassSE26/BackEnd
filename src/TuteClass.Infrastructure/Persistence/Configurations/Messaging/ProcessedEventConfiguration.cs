using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Messaging;

namespace TuteClass.Infrastructure.Persistence.Configurations.Messaging;

public sealed class ProcessedEventConfiguration : IEntityTypeConfiguration<ProcessedEvent>
{
    public void Configure(EntityTypeBuilder<ProcessedEvent> builder)
    {
        builder.ToTable("ProcessedEvents");

        builder.HasKey(e => e.EventId);

        builder.Property(e => e.EventId).HasMaxLength(150).IsRequired();
        builder.Property(e => e.EventType).HasMaxLength(100).IsRequired();

        builder.HasIndex(e => e.JobId)
            .HasDatabaseName("IX_ProcessedEvents_JobId");

        builder.HasIndex(e => e.ProcessedAt)
            .HasDatabaseName("IX_ProcessedEvents_ProcessedAt");
    }
}
