using Microsoft.EntityFrameworkCore;
using Moq;
using Pgvector;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Domain.Entities.Ai;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Interceptors;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence;

public sealed class DocumentationComplianceTests
{
    [Fact]
    public async Task UpdateAttempt_AdvancesParentVersion_WhenOnlyAnswersChanged()
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var attempt = new AssignmentAttempt();
        db.Add(attempt);
        await db.SaveChangesAsync();
        var originalVersion = attempt.ConcurrencyToken;
        new AssignmentRepository(db).UpdateAttempt(attempt);
        await db.SaveChangesAsync();
        Assert.NotEqual(originalVersion, attempt.ConcurrencyToken);
    }

    [Fact]
    public async Task AuditInterceptor_StampsCreationAndUpdate_FromCurrentActorAndClock()
    {
        var actor = Guid.NewGuid();
        var clock = new Mock<IDateTime>();
        var currentUser = new Mock<ICurrentUser>();
        currentUser.SetupGet(x => x.UserId).Returns(actor);
        var created = new DateTime(2026, 10, 4, 1, 0, 0, DateTimeKind.Utc);
        clock.SetupGet(x => x.UtcNow).Returns(created);
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new AuditableEntityInterceptor(currentUser.Object, clock.Object)).Options);
        var question = new ClassEntity { ClassName = "Before" };
        db.Add(question);
        await db.SaveChangesAsync();
        Assert.Equal(created, question.CreatedAt);
        Assert.Equal(actor, question.CreatedByUserId);
        clock.SetupGet(x => x.UtcNow).Returns(created.AddMinutes(1));
        question.ClassName = "After";
        await db.SaveChangesAsync();
        Assert.Equal(created, question.CreatedAt);
        Assert.Equal(created.AddMinutes(1), question.UpdatedAt);
        Assert.Equal(actor, question.UpdatedByUserId);
    }

    [Fact]
    public async Task ClassNotes_FollowParentVisibility_WithAndWithoutInclude()
    {
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var visible = new ClassEntity { ClassName = "Visible" };
        var deleted = new ClassEntity { ClassName = "Deleted", IsDeleted = true };
        db.AddRange(visible, deleted);
        db.AddRange(new ClassNote { Class = visible, ClassId = visible.ClassId, Content = "Keep" },
            new ClassNote { Class = deleted, ClassId = deleted.ClassId, Content = "Hide" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal("Keep", (await db.ClassNotes.SingleAsync()).Content);
        Assert.Equal("Keep", (await db.ClassNotes.Include(x => x.Class).SingleAsync()).Content);
        Assert.Equal(2, await db.ClassNotes.IgnoreQueryFilters().CountAsync());
    }

    [Fact]
    public void Embedding_ConvertsToPgvector_AndDetectsInPlaceArrayChanges()
    {
        using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=model_only", options => options.UseVector()).Options);
        var embedding = new KnowledgeChunkEmbedding { Embedding = [1f, 2f] };
        var property = db.Model.FindEntityType(typeof(KnowledgeChunkEmbedding))!
            .FindProperty(nameof(KnowledgeChunkEmbedding.Embedding))!;
        var converter = property.GetTypeMapping().Converter!;
        var providerValue = Assert.IsType<Vector>(converter.ConvertToProvider(embedding.Embedding));
        Assert.Equal(embedding.Embedding, providerValue.ToArray());
        Assert.Equal(embedding.Embedding, Assert.IsType<float[]>(converter.ConvertFromProvider(providerValue)));
        db.Attach(embedding);
        embedding.Embedding[0] = 3f;
        db.ChangeTracker.DetectChanges();
        Assert.True(db.Entry(embedding).Property(x => x.Embedding).IsModified);
    }
}
