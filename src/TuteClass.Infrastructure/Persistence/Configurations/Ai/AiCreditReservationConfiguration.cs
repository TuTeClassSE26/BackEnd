using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Ai;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Infrastructure.Persistence.Configurations.Ai;

public sealed class AiCreditReservationConfiguration : IEntityTypeConfiguration<AiCreditReservation>
{
    public void Configure(EntityTypeBuilder<AiCreditReservation> b)
    {
        b.ToTable("AiCreditReservations", t => t.HasCheckConstraint(
            "CK_AiCreditReservations_Credits",
            "\"EstimatedCredits\" > 0 AND (\"ChargedCredits\" IS NULL OR \"ChargedCredits\" >= 0)"));
        b.HasKey(x => x.ReservationId);
        b.Property(x => x.Feature).HasMaxLength(50).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        b.Property(x => x.CostUsd).HasPrecision(12, 6);
        b.HasIndex(x => x.ReferenceId).IsUnique().HasFilter("\"ReferenceId\" IS NOT NULL");
        b.HasIndex(x => new { x.Status, x.ExpiresAt });
        b.HasIndex(x => new { x.TeacherId, x.CreatedAt });
        b.HasOne<TeacherProfile>().WithMany().HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TeacherSubscription>().WithMany().HasForeignKey(x => x.TeacherSubscriptionId).OnDelete(DeleteBehavior.Restrict);
    }
}
