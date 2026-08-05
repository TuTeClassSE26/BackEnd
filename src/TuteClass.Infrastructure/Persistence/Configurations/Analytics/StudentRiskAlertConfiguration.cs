using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Analytics;

namespace TuteClass.Infrastructure.Persistence.Configurations.Analytics;

public class StudentRiskAlertConfiguration : IEntityTypeConfiguration<StudentRiskAlert>
{
    public void Configure(EntityTypeBuilder<StudentRiskAlert> builder)
    {
        builder.ToTable("StudentRiskAlerts");

        builder.HasKey(a => a.AlertId);

        builder.Property(a => a.AlertType).HasMaxLength(50).IsRequired();
        builder.Property(a => a.Reason).IsRequired();
        builder.Property(a => a.RiskLevel).HasMaxLength(20).IsRequired();

        builder.HasIndex(a => new { a.ClassId, a.IsResolved })
            .HasDatabaseName("IX_StudentRiskAlerts_ClassId_IsResolved")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(a => a.StudentId)
            .HasDatabaseName("IX_StudentRiskAlerts_StudentId")
            .HasFilter("\"IsDeleted\" = false");
    }
}
