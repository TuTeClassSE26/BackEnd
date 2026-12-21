using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TuteClass.Infrastructure.Persistence.Configurations.LearningPaths;

public class LearningPathConfiguration : IEntityTypeConfiguration<LearningPath>
{
    public void Configure(EntityTypeBuilder<LearningPath> builder)
    {
        builder.ToTable("LearningPaths");
        builder.HasKey(p => p.LearningPathId);
        builder.Property(p => p.LearningPathId).ValueGeneratedNever();

        builder.Property(p => p.Title).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(2000);
        builder.Property(p => p.Goal).HasMaxLength(20).IsRequired();
        builder.Property(p => p.Status).HasMaxLength(20).IsRequired();
        builder.Property(p => p.LearnerTier).HasMaxLength(30).IsRequired();
        builder.Property(p => p.Weekdays).HasMaxLength(20).IsRequired();
        builder.Property(p => p.BaselineJson).HasColumnType("jsonb").IsRequired();
        builder.Property(p => p.InputHash).HasMaxLength(64).IsRequired();
        builder.Property(p => p.Rationale).HasMaxLength(4000);

        builder.HasIndex(p => new { p.ClassId, p.StudentId, p.Status })
            .HasDatabaseName("IX_LearningPaths_ClassId_StudentId_Status");
        builder.HasIndex(p => new { p.StudentId, p.Status })
            .HasDatabaseName("IX_LearningPaths_StudentId_Status");

        builder.HasOne<ClassEntity>()
            .WithMany()
            .HasForeignKey(p => p.ClassId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<StudentProfile>()
            .WithMany()
            .HasForeignKey(p => p.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(p => p.Stages)
            .WithOne(s => s.LearningPath)
            .HasForeignKey(s => s.LearningPathId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class LearningPathStageConfiguration : IEntityTypeConfiguration<LearningPathStage>
{
    public void Configure(EntityTypeBuilder<LearningPathStage> builder)
    {
        builder.ToTable("LearningPathStages");
        builder.HasKey(s => s.StageId);
        builder.Property(s => s.StageId).ValueGeneratedNever();

        builder.Property(s => s.Title).HasMaxLength(300).IsRequired();
        builder.Property(s => s.ChapterName).HasMaxLength(300);
        builder.Property(s => s.Strategy).HasMaxLength(20).IsRequired();
        builder.Property(s => s.BaselinePercent).HasPrecision(5, 2);
        builder.Property(s => s.PreTestPercent).HasPrecision(5, 2);
        builder.Property(s => s.StrategyReason).HasMaxLength(500);

        builder.HasIndex(s => new { s.LearningPathId, s.OrderIndex })
            .HasDatabaseName("IX_LearningPathStages_PathId_Order");

        builder.HasMany(s => s.Sessions)
            .WithOne(x => x.Stage)
            .HasForeignKey(x => x.StageId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class LearningPathSessionConfiguration : IEntityTypeConfiguration<LearningPathSession>
{
    public void Configure(EntityTypeBuilder<LearningPathSession> builder)
    {
        builder.ToTable("LearningPathSessions");
        builder.HasKey(s => s.SessionId);
        builder.Property(s => s.SessionId).ValueGeneratedNever();

        builder.Property(s => s.Title).HasMaxLength(300).IsRequired();
        builder.Property(s => s.Goal).HasMaxLength(1000);

        builder.HasMany(s => s.Activities)
            .WithOne(a => a.Session)
            .HasForeignKey(a => a.SessionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class LearningPathActivityConfiguration : IEntityTypeConfiguration<LearningPathActivity>
{
    public void Configure(EntityTypeBuilder<LearningPathActivity> builder)
    {
        builder.ToTable("LearningPathActivities");
        builder.HasKey(a => a.ActivityId);
        builder.Property(a => a.ActivityId).ValueGeneratedNever();

        builder.Property(a => a.Kind).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Title).HasMaxLength(300).IsRequired();
        builder.Property(a => a.Instructions).HasMaxLength(2000);
        builder.Property(a => a.TargetLevel).HasConversion<int?>();
        builder.Property(a => a.PassThresholdPercent).HasPrecision(5, 2);
        builder.Property(a => a.ContentJson).HasColumnType("jsonb").IsRequired();
        builder.Property(a => a.ContentSource).HasMaxLength(20).IsRequired();
        builder.Property(a => a.Status).HasMaxLength(20).IsRequired();
        builder.Property(a => a.BestScorePercent).HasPrecision(5, 2);
        builder.Property(a => a.LastScorePercent).HasPrecision(5, 2);
        builder.Property(a => a.LastResultJson).HasColumnType("jsonb");

        builder.HasIndex(a => new { a.LearningPathId, a.OrderIndex })
            .HasDatabaseName("IX_LearningPathActivities_PathId_Order");
    }
}

public class LearningKnowledgeCardConfiguration : IEntityTypeConfiguration<LearningKnowledgeCard>
{
    public void Configure(EntityTypeBuilder<LearningKnowledgeCard> builder)
    {
        builder.ToTable("LearningKnowledgeCards");
        builder.HasKey(c => c.CardId);
        builder.Property(c => c.CardId).ValueGeneratedNever();
        builder.Ignore(c => c.IsShared);

        builder.Property(c => c.Term).HasMaxLength(300).IsRequired();
        builder.Property(c => c.Definition).HasMaxLength(600).IsRequired();
        builder.Property(c => c.MatchText).HasMaxLength(200);
        builder.Property(c => c.BlankKeyword).HasMaxLength(100);
        builder.Property(c => c.Example).HasMaxLength(600);
        builder.Property(c => c.CommonMistake).HasMaxLength(600);
        builder.Property(c => c.Hint).HasMaxLength(300);
        builder.Property(c => c.Source).HasMaxLength(20).IsRequired();

        builder.HasIndex(c => new { c.TeacherId, c.KnowledgeNodeId })
            .HasDatabaseName("IX_LearningKnowledgeCards_TeacherId_KnowledgeNodeId");

        builder.HasOne<TeacherProfile>()
            .WithMany()
            .HasForeignKey(c => c.TeacherId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CurriculumNode>()
            .WithMany()
            .HasForeignKey(c => c.KnowledgeNodeId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class LearningSharedQuestionConfiguration : IEntityTypeConfiguration<LearningSharedQuestion>
{
    public void Configure(EntityTypeBuilder<LearningSharedQuestion> builder)
    {
        builder.ToTable("LearningSharedQuestions");
        builder.HasKey(q => q.QuestionId);
        builder.Property(q => q.QuestionId).ValueGeneratedNever();

        builder.Property(q => q.CognitiveLevel).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(q => q.QuestionType).HasMaxLength(30).IsRequired();
        builder.Property(q => q.Content).IsRequired();
        builder.Property(q => q.MatchingText).HasMaxLength(200);
        builder.Property(q => q.SourceTitle).HasMaxLength(300);
        builder.Property(q => q.SourceUrl).HasMaxLength(500);

        builder.HasIndex(q => q.KnowledgeNodeId)
            .HasDatabaseName("IX_LearningSharedQuestions_KnowledgeNodeId");

        builder.HasOne<CurriculumNode>()
            .WithMany()
            .HasForeignKey(q => q.KnowledgeNodeId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(q => q.Options)
            .WithOne(o => o.Question)
            .HasForeignKey(o => o.QuestionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class LearningSharedQuestionOptionConfiguration : IEntityTypeConfiguration<LearningSharedQuestionOption>
{
    public void Configure(EntityTypeBuilder<LearningSharedQuestionOption> builder)
    {
        builder.ToTable("LearningSharedQuestionOptions");
        builder.HasKey(o => o.OptionId);
        builder.Property(o => o.OptionId).ValueGeneratedNever();
        builder.Property(o => o.Content).IsRequired();
        builder.HasIndex(o => o.QuestionId).HasDatabaseName("IX_LearningSharedQuestionOptions_QuestionId");
    }
}

public class LearningFlashcardReviewConfiguration : IEntityTypeConfiguration<LearningFlashcardReview>
{
    public void Configure(EntityTypeBuilder<LearningFlashcardReview> builder)
    {
        builder.ToTable("LearningFlashcardReviews");
        builder.HasKey(r => r.ReviewId);
        builder.Property(r => r.ReviewId).ValueGeneratedNever();

        builder.HasIndex(r => new { r.LearningPathId, r.CardId })
            .IsUnique()
            .HasDatabaseName("UX_LearningFlashcardReviews_PathId_CardId");
        builder.HasIndex(r => new { r.LearningPathId, r.DueDate })
            .HasDatabaseName("IX_LearningFlashcardReviews_PathId_DueDate");

        builder.HasOne<LearningPath>()
            .WithMany()
            .HasForeignKey(r => r.LearningPathId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<LearningPathActivity>()
            .WithMany()
            .HasForeignKey(r => r.ActivityId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class LearningPathTemplateConfiguration : IEntityTypeConfiguration<LearningPathTemplate>
{
    public void Configure(EntityTypeBuilder<LearningPathTemplate> builder)
    {
        builder.ToTable("LearningPathTemplates");
        builder.HasKey(t => t.TemplateId);
        builder.Property(t => t.TemplateId).ValueGeneratedNever();

        builder.Property(t => t.GradeLevel).HasMaxLength(30).IsRequired();
        builder.Property(t => t.Name).HasMaxLength(200).IsRequired();
        builder.Property(t => t.Description).HasMaxLength(2000);
        builder.Property(t => t.Goal).HasMaxLength(20).IsRequired();
        builder.Property(t => t.Weekdays).HasMaxLength(20).IsRequired();
        builder.Property(t => t.SnapshotJson).HasColumnType("jsonb").IsRequired();

        builder.HasIndex(t => new { t.TeacherId, t.SubjectId })
            .HasDatabaseName("IX_LearningPathTemplates_TeacherId_SubjectId");
    }
}
