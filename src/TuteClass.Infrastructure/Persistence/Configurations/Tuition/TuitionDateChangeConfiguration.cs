using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Tuition;

namespace TuteClass.Infrastructure.Persistence.Configurations.Tuition;

public sealed class TuitionDateChangeConfiguration : IEntityTypeConfiguration<TuitionDateChange>
{
    public void Configure(EntityTypeBuilder<TuitionDateChange> builder)
    {
        builder.ToTable("TuitionDateChanges");
        builder.HasKey(x => x.ChangeId);
        builder.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.InvoiceChangesJson).HasColumnType("jsonb");
        builder.HasIndex(x => new { x.ClassId, x.StudentId, x.ChangedAt });
    }
}
