using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Subscriptions;

namespace TuteClass.Infrastructure.Persistence.Configurations.Subscriptions;

public sealed class TeacherSubscriptionConfiguration : IEntityTypeConfiguration<TeacherSubscription>
{
    public void Configure(EntityTypeBuilder<TeacherSubscription> b)
    {
        b.ToTable("TeacherSubscriptions", t => t.HasCheckConstraint("CK_TeacherSubscriptions_Period", "\"EndsAt\" > \"StartsAt\""));
        b.HasKey(x => x.TeacherSubscriptionId);
        b.Property(x => x.PlanCode).HasConversion<string>().HasMaxLength(16);
        b.HasIndex(x => x.SubscriptionOrderId).IsUnique();
        b.HasIndex(x => new { x.TeacherId, x.EndsAt }).HasFilter("\"IsDeleted\" = false");
        b.HasOne(x => x.Teacher).WithMany().HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Order).WithOne().HasForeignKey<TeacherSubscription>(x => x.SubscriptionOrderId).OnDelete(DeleteBehavior.Restrict);
    }
}
