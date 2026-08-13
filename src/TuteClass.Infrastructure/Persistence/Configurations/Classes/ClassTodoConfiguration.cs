using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Infrastructure.Persistence.Configurations.Classes;

public class ClassTodoConfiguration : IEntityTypeConfiguration<ClassTodo>
{
    public void Configure(EntityTypeBuilder<ClassTodo> builder)
    {
        builder.ToTable("ClassTodos");

        builder.HasKey(t => t.ClassTodoId);

        builder.Property(t => t.Title).HasMaxLength(500).IsRequired();

        builder.HasIndex(t => new { t.ClassId, t.OwnerUserId, t.IsCompleted, t.CreatedAt })
            .HasDatabaseName("IX_ClassTodos_ClassId_OwnerUserId_IsCompleted_CreatedAt");

        builder.HasOne(t => t.Class)
            .WithMany(c => c.ClassTodos)
            .HasForeignKey(t => t.ClassId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(t => t.OwnerUser)
            .WithMany()
            .HasForeignKey(t => t.OwnerUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
