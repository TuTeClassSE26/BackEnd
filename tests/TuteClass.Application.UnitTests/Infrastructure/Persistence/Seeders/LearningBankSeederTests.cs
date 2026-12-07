using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Entities.LearningPaths;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Persistence.Seeders;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Infrastructure.Persistence.Seeders;

public sealed class LearningBankSeederTests
{
    private static readonly string DataPath = Path.Combine(
        AppContext.BaseDirectory, "Persistence", "Seeders", "LearningBank", "data", "kntt-toan-9.json");

    [Fact]
    public async Task SeedAsync_fills_the_shared_bank_that_every_teachers_learning_paths_use()
    {
        File.Exists(DataPath).Should().BeTrue("the data file is copied to the output");
        using var file = JsonDocument.Parse(await File.ReadAllTextAsync(DataPath));
        var sources = file.RootElement.GetProperty("sources").EnumerateArray().ToList();
        using var applyHighFile = JsonDocument.Parse(await File.ReadAllTextAsync(ApplyHighPath));
        var applyHighQuestions = applyHighFile.RootElement.GetProperty("sources").EnumerateArray()
            .SelectMany(s => s.GetProperty("questions").EnumerateArray()).ToList();
        var questions = sources.SelectMany(s => s.GetProperty("questions").EnumerateArray()).Concat(applyHighQuestions).ToList();
        var questionCodes = questions.Select(q => q.GetProperty("knowledgeCode").GetString()!).Distinct().ToList();
        using var cardFile = JsonDocument.Parse(await File.ReadAllTextAsync(CardsPath));
        var cardSpecs = cardFile.RootElement.GetProperty("cards").EnumerateArray().ToList();
        var codes = questionCodes.Concat(cardSpecs.Select(c => c.GetProperty("knowledgeCode").GetString()!)).Distinct().ToList();
        questions.Should().HaveCountGreaterThan(300);
        cardSpecs.Should().HaveCountGreaterThan(150);

        await using var db = CreateDbContext();
        db.Classes.Add(new ClassEntity
        {
            ClassId = SeedConstants.ClassToan9Id, TeacherId = SeedConstants.TeacherProfileId, SubjectId = SeedConstants.SubjectToanId,
            ClassName = "Toán 9A", GradeLevel = ClassGradeLevels.Grade9
        });
        foreach (var code in codes)
        {
            db.CurriculumNodes.Add(new CurriculumNode
            {
                CurriculumNodeId = CurriculumSeeder.IdFromCode(code), TextbookSeriesId = SeedConstants.TextbookSeriesKnttId,
                SubjectId = SeedConstants.SubjectToanId, GradeLevel = ClassGradeLevels.Grade9, NodeType = CurriculumNodeType.Knowledge,
                Code = code, Name = code, SortOrder = 1, CreatedAt = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();

        // What earlier versions seeded into the demo teacher's own bank: a closed assignment in a bank folder and a card.
        var firstSource = sources[0];
        var firstQuestion = firstSource.GetProperty("questions")[0];
        var oldFolderId = LearningBankSeeder.Id("folder:kntt-toan-9");
        var oldAssignmentId = LearningBankSeeder.Id($"assignment:{firstSource.GetProperty("code").GetString()}");
        db.AssignmentFolders.Add(new AssignmentFolder
        {
            FolderId = oldFolderId, TeacherId = SeedConstants.TeacherProfileId, Name = "Kho lộ trình – Toán 9 KNTT", NormalizedName = "KHO"
        });
        db.Assignments.Add(new Assignment
        {
            AssignmentId = oldAssignmentId, ClassId = SeedConstants.ClassToan9Id, CreatedByTeacherId = SeedConstants.TeacherProfileId,
            Title = "old", Status = AssignmentStatuses.Closed, FolderId = oldFolderId,
            Questions =
            [
                new AssignmentQuestion
                {
                    QuestionId = LearningBankSeeder.Id($"question:{firstQuestion.GetProperty("key").GetString()}"),
                    AssignmentId = oldAssignmentId, QuestionType = "MCQ", Content = "old",
                    CurriculumNodeId = CurriculumSeeder.IdFromCode(firstQuestion.GetProperty("knowledgeCode").GetString()!),
                    CognitiveLevel = CognitiveLevel.Recognize, TagConfirmed = true
                }
            ]
        });
        var oldCardId = LearningBankSeeder.Id($"card:{cardSpecs[0].GetProperty("key").GetString()}");
        db.LearningKnowledgeCards.Add(new LearningKnowledgeCard
        {
            CardId = oldCardId, TeacherId = SeedConstants.TeacherProfileId, IsApproved = true, Term = "old", Definition = "old",
            KnowledgeNodeId = CurriculumSeeder.IdFromCode(cardSpecs[0].GetProperty("knowledgeCode").GetString()!)
        });
        await db.SaveChangesAsync();

        var sut = new LearningBankSeeder(NullLogger<LearningBankSeeder>.Instance);
        await sut.SeedAsync(db, CancellationToken.None);
        await sut.SeedAsync(db, CancellationToken.None); // idempotent

        // Nothing is left in the teacher's own bank.
        (await db.Assignments.CountAsync(a => a.CreatedByTeacherId == SeedConstants.TeacherProfileId)).Should().Be(0);
        (await db.AssignmentFolders.CountAsync()).Should().Be(0);
        (await db.LearningKnowledgeCards.CountAsync(c => c.TeacherId != null)).Should().Be(0);

        var seeded = await db.LearningSharedQuestions.Include(q => q.Options).ToListAsync();
        seeded.Should().HaveCount(questions.Count);
        seeded.Where(q => q.QuestionType == "MCQ").Should().OnlyContain(q => q.Options.Count(o => o.IsCorrect) == 1);
        // Vận dụng cao: the reviewed VietJack ones (decisions.json "level") and the ones written for TuteClass.
        applyHighQuestions.Should().HaveCountGreaterThanOrEqualTo(60);
        seeded.Count(q => q.CognitiveLevel == CognitiveLevel.ApplyHigh).Should().Be(10 + applyHighQuestions.Count);
        seeded.Where(q => q.SourceTitle!.StartsWith("Vận dụng cao", StringComparison.Ordinal))
            .Should().HaveCount(applyHighQuestions.Count).And.OnlyContain(q => q.SourceUrl == null);

        // Any teacher's learning-path bank sees every shared question, and every one is playable.
        var otherTeacher = Guid.NewGuid();
        var candidates = await new LearningPathRepository(db).GetBankQuestionCandidatesAsync(
            otherTeacher, questionCodes.Select(CurriculumSeeder.IdFromCode).ToList(), Guid.NewGuid());
        candidates.Should().HaveCount(questions.Count);
        candidates.Should().OnlyContain(c => c.IsShared && LearningContentBuilder.IsUsable(c));
        candidates.Select(c => c.QuestionId).Should().Contain(seeded[0].QuestionId);

        // Knowledge cards: shared, approved (the old teacher card moved, same id), read back by any teacher's path.
        (await db.LearningKnowledgeCards.CountAsync(c => c.IsApproved && c.TeacherId == null)).Should().Be(cardSpecs.Count);
        (await db.LearningKnowledgeCards.SingleAsync(c => c.CardId == oldCardId)).Term.Should().NotBe("old");

        var lessonNodes = cardSpecs.Select(c => c.GetProperty("knowledgeCode").GetString()!)
            .Where(code => code.StartsWith("kntt.toan.9.ch01.b01.", StringComparison.Ordinal)).Distinct().ToList();
        var lesson = new PlannerLesson(Guid.NewGuid(), "Bài 1", "Chương 1",
            lessonNodes.Select(code => new PlannerKnowledge(CurriculumSeeder.IdFromCode(code), code, null)).ToList());
        var cards = await new LearningPathRepository(db).GetApprovedKnowledgeCardsAsync(
            otherTeacher, lesson.Knowledge.Select(k => k.NodeId).ToList());
        cards.Should().NotBeEmpty();

        var deck = LearningContentBuilder.BuildFlashcards(lesson, 6, cards);
        LearningContentBuilder.UsesCards(deck).Should().BeTrue();
        deck.Cards.Should().OnlyContain(c => c.SourceCardId.HasValue && c.Keyword != null);
        LearningContentBuilder.BuildMatching(lesson, 6, cards).Pairs.Should().HaveCountGreaterThanOrEqualTo(4);
    }

    private static readonly string ApplyHighPath = Path.Combine(
        AppContext.BaseDirectory, "Persistence", "Seeders", "LearningBank", "data", "kntt-toan-9-vdc.json");

    private static readonly string CardsPath = Path.Combine(
        AppContext.BaseDirectory, "Persistence", "Seeders", "LearningBank", "data", "kntt-toan-9-cards.json");

    private static ApplicationDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
}
