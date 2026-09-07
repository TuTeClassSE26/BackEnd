using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Messaging;

namespace TuteClass.Infrastructure.Persistence.Configurations.Messaging;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages");

        builder.HasKey(m => m.Id);

        builder.Property(m => m.EventType).HasMaxLength(150).IsRequired();
        builder.Property(m => m.AggregateId).HasMaxLength(100).IsRequired();
        builder.Property(m => m.Payload).IsRequired();
        builder.Property(m => m.Status).HasMaxLength(30).IsRequired().HasConversion<string>();
        builder.Property(m => m.LastError).HasMaxLength(2000);
        builder.Property(m => m.ConcurrencyToken).IsRequired().IsConcurrencyToken();

        builder.HasIndex(m => new { m.Status, m.NextRetryAt })
            .HasDatabaseName("IX_OutboxMessages_Status_NextRetryAt");

        builder.HasIndex(m => m.CreatedAt)
            .HasDatabaseName("IX_OutboxMessages_CreatedAt");

        builder.HasIndex(m => new { m.Status, m.ClaimExpiresAt })
            .HasDatabaseName("IX_OutboxMessages_Status_ClaimExpiresAt");
    }
}
