using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Subjects;

namespace TuteClass.Infrastructure.Persistence.Configurations.Subjects;

public class TeacherSubjectConfiguration : IEntityTypeConfiguration<TeacherSubject>
{
    public void Configure(EntityTypeBuilder<TeacherSubject> builder)
    {
        builder.ToTable("TeacherSubjects");

        builder.HasKey(ts => ts.TeacherSubjectId);

        builder.HasIndex(ts => new { ts.TeacherId, ts.SubjectId })
            .IsUnique()
            .HasDatabaseName("UX_TeacherSubjects_TeacherId_SubjectId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(ts => ts.SubjectId)
            .HasDatabaseName("IX_TeacherSubjects_SubjectId")
            .HasFilter("\"IsDeleted\" = false");
    }
}
