using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.LearningPaths;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Question bank of the demo teacher for learning paths: real MCQ / true-false questions of Toán 9 Kết nối tri thức
/// (VietJack lesson and chapter-review quizzes, reviewed by hand), one closed assignment per source page in class
/// Toán 9A, every question tagged with its knowledge node ("yêu cầu cần đạt") and cognitive level.
/// <list type="bullet">
/// <item>Status <c>Closed</c>: students never see these assignments, but they are not drafts, so the learning-path
/// bank picks them up (and they show in the teacher's question bank, folder "Kho lộ trình – Toán 9 KNTT").</item>
/// <item>Data: <c>LearningBank/data/kntt-toan-9.json</c> (questions) and <c>kntt-toan-9-cards.json</c> (approved
/// knowledge cards for flashcard / matching / fill-in-the-blank), built by <c>LearningBank/collect_vietjack_quiz.py</c>.</item>
/// <item>Idempotent on fixed ids: re-running updates text/options/tags in place, adds new questions and soft-deletes
/// questions removed from the file.</item>
/// </list>
/// </summary>
public sealed class LearningBankSeeder(ILogger<LearningBankSeeder> logger) : IDataSeeder
{
    public int Order => 67;

    private const string FolderName = "Kho lộ trình – Toán 9 KNTT";
    private const string DataFile = "kntt-toan-9.json";
    private const string CardsFile = "kntt-toan-9-cards.json";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private sealed record BankFile(List<BankSource> Sources);

    private sealed record BankSource(string Code, string Title, string Chapter, string Url, List<BankQuestion> Questions);

    private sealed record BankQuestion(
        string Key, string KnowledgeCode, string Level, string Type, string Content, List<BankOption> Options);

    private sealed record BankOption(string Label, string Content, bool IsCorrect);

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var path = LocateDataFile(DataFile);
        if (!File.Exists(path))
        {
            logger.LogWarning("LearningBankSeeder: {Path} not found, skipped.", path);
            return;
        }

        var file = JsonSerializer.Deserialize<BankFile>(await File.ReadAllTextAsync(path, cancellationToken), Json)
                   ?? throw new InvalidOperationException($"Cannot read {path}.");

        var classExists = await db.Classes.IgnoreQueryFilters()
            .AnyAsync(c => c.ClassId == SeedConstants.ClassToan9Id, cancellationToken);
        if (!classExists)
        {
            logger.LogWarning("LearningBankSeeder: class Toán 9A missing, skipped.");
            return;
        }

        var nodeIds = file.Sources.SelectMany(s => s.Questions).Select(q => CurriculumSeeder.IdFromCode(q.KnowledgeCode))
            .Distinct().ToList();
        var existingNodes = (await db.CurriculumNodes.IgnoreQueryFilters()
                .Where(n => nodeIds.Contains(n.CurriculumNodeId) && !n.IsDeleted)
                .Select(n => n.CurriculumNodeId)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var folderId = await EnsureFolderAsync(db, cancellationToken);
        var now = DateTime.UtcNow;
        int added = 0, updated = 0, removed = 0, missingNodes = 0;

        // One query for every bank assignment and one save at the end: this runs before the API starts listening,
        // so it must stay fast (the deploy health check gives the container a few minutes only).
        var assignmentIds = file.Sources.Select(s => Id($"assignment:{s.Code}")).ToList();
        var existing = await db.Assignments.IgnoreQueryFilters()
            .Where(a => assignmentIds.Contains(a.AssignmentId))
            .Include(a => a.Questions).ThenInclude(q => q.Options)
            .AsSplitQuery()
            .ToDictionaryAsync(a => a.AssignmentId, cancellationToken);

        for (var index = 0; index < file.Sources.Count; index++)
        {
            var source = file.Sources[index];
            var assignmentId = assignmentIds[index];
            if (!existing.TryGetValue(assignmentId, out var assignment))
            {
                assignment = new Assignment
                {
                    AssignmentId = assignmentId,
                    ClassId = SeedConstants.ClassToan9Id,
                    CreatedByTeacherId = SeedConstants.TeacherProfileId,
                    CreatedByUserId = SeedConstants.TeacherUserId,
                    // Older sources first in the bank list: keep the curriculum order.
                    CreatedAt = now.Date.AddDays(-120).AddMinutes(index),
                    IsExam = false,
                    AssignmentType = "Homework",
                    AllowLateSubmission = false,
                    AIGenerated = false
                };
                db.Assignments.Add(assignment);
            }

            assignment.Title = source.Title;
            assignment.Description = $"{source.Chapter}. Câu hỏi trắc nghiệm có đáp án, nguồn: {source.Url}";
            assignment.Status = AssignmentStatuses.Closed;
            assignment.FolderId ??= folderId;
            assignment.IsDeleted = false;

            var keep = new HashSet<Guid>();
            var order = 0;
            foreach (var spec in source.Questions)
            {
                var nodeId = CurriculumSeeder.IdFromCode(spec.KnowledgeCode);
                if (!existingNodes.Contains(nodeId))
                {
                    missingNodes++;
                    continue;
                }

                var questionId = Id($"question:{spec.Key}");
                keep.Add(questionId);
                var question = assignment.Questions.FirstOrDefault(q => q.QuestionId == questionId);
                if (question is null)
                {
                    question = new AssignmentQuestion { QuestionId = questionId, AssignmentId = assignmentId, CreatedAt = assignment.CreatedAt };
                    assignment.Questions.Add(question);
                    added++;
                }
                else
                {
                    updated++;
                }

                question.QuestionType = spec.Type;
                question.Content = spec.Content;
                question.Score = 1m;
                question.OrderIndex = ++order;
                question.CurriculumNodeId = nodeId;
                question.CognitiveLevel = Enum.Parse<CognitiveLevel>(spec.Level);
                question.TagSource = QuestionTagSource.Teacher;
                question.TagConfidence = 1.0m;
                question.TagConfirmed = true;
                question.IsDeleted = false;

                var keepOptions = new HashSet<Guid>();
                for (var o = 0; o < spec.Options.Count; o++)
                {
                    var optionSpec = spec.Options[o];
                    var optionId = Id($"option:{spec.Key}:{optionSpec.Label}");
                    keepOptions.Add(optionId);
                    var option = question.Options.FirstOrDefault(x => x.OptionId == optionId);
                    if (option is null)
                    {
                        option = new AssignmentQuestionOption { OptionId = optionId, QuestionId = questionId, CreatedAt = assignment.CreatedAt };
                        question.Options.Add(option);
                    }

                    option.Content = optionSpec.Content;
                    option.IsCorrect = optionSpec.IsCorrect;
                    option.OrderIndex = o + 1;
                    option.IsDeleted = false;
                }

                foreach (var stale in question.Options.Where(x => !keepOptions.Contains(x.OptionId)))
                    stale.IsDeleted = true;
            }

            foreach (var stale in assignment.Questions.Where(q => !keep.Contains(q.QuestionId) && !q.IsDeleted))
            {
                stale.IsDeleted = true;
                removed++;
            }

            assignment.TotalScore = keep.Count;
        }

        await db.SaveChangesAsync(cancellationToken);

        if (missingNodes > 0)
            logger.LogWarning("LearningBankSeeder: {Count} questions skipped, knowledge node not in the curriculum.", missingNodes);
        logger.LogInformation(
            "LearningBankSeeder: {Sources} assignments ready (questions added {Added}, updated {Updated}, removed {Removed}).",
            file.Sources.Count, added, updated, removed);

        await SeedCardsAsync(db, cancellationToken);
    }

    private sealed record CardFile(List<CardSpec> Cards);

    private sealed record CardSpec(
        string Key, string KnowledgeCode, string Term, string Definition, string? MatchText, string? BlankKeyword,
        string? Example, string? Hint);

    /// <summary>
    /// Approved knowledge cards of the demo teacher (flashcard, matching, fill-in-the-blank), from
    /// <c>LearningBank/data/kntt-toan-9-cards.json</c>. Same idempotency rules as the questions; a card the teacher
    /// soft-deleted stays deleted.
    /// </summary>
    private async Task SeedCardsAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var path = LocateDataFile(CardsFile);
        if (!File.Exists(path))
        {
            logger.LogWarning("LearningBankSeeder: {Path} not found, cards skipped.", path);
            return;
        }

        var file = JsonSerializer.Deserialize<CardFile>(await File.ReadAllTextAsync(path, cancellationToken), Json)
                   ?? throw new InvalidOperationException($"Cannot read {path}.");
        var nodeIds = file.Cards.Select(c => CurriculumSeeder.IdFromCode(c.KnowledgeCode)).Distinct().ToList();
        var existingNodes = (await db.CurriculumNodes.IgnoreQueryFilters()
                .Where(n => nodeIds.Contains(n.CurriculumNodeId) && !n.IsDeleted)
                .Select(n => n.CurriculumNodeId)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var cardIds = file.Cards.Select(c => Id($"card:{c.Key}")).ToList();
        var existing = await db.LearningKnowledgeCards.IgnoreQueryFilters()
            .Where(c => cardIds.Contains(c.CardId))
            .ToDictionaryAsync(c => c.CardId, cancellationToken);

        var anchor = DateTime.UtcNow.Date.AddDays(-120);
        int added = 0, updated = 0;
        for (var index = 0; index < file.Cards.Count; index++)
        {
            var spec = file.Cards[index];
            var nodeId = CurriculumSeeder.IdFromCode(spec.KnowledgeCode);
            if (!existingNodes.Contains(nodeId))
                continue;
            var cardId = Id($"card:{spec.Key}");
            if (!existing.TryGetValue(cardId, out var card))
            {
                card = new LearningKnowledgeCard
                {
                    CardId = cardId,
                    TeacherId = SeedConstants.TeacherProfileId,
                    // Cards are read in CreatedAt order: keep the order of the file.
                    CreatedAt = anchor.AddMinutes(index),
                    IsApproved = true
                };
                db.LearningKnowledgeCards.Add(card);
                added++;
            }
            else if (card.IsDeleted)
            {
                continue;
            }
            else
            {
                updated++;
            }

            card.KnowledgeNodeId = nodeId;
            card.Term = spec.Term;
            card.Definition = spec.Definition;
            card.MatchText = spec.MatchText;
            card.BlankKeyword = spec.BlankKeyword;
            card.Example = spec.Example;
            card.Hint = spec.Hint;
            card.Source = KnowledgeCardSources.Teacher;
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("LearningBankSeeder: knowledge cards ready (added {Added}, updated {Updated}).", added, updated);
    }

    private static async Task<Guid?> EnsureFolderAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var folderId = Id("folder:kntt-toan-9");
        var folder = await db.AssignmentFolders.IgnoreQueryFilters()
            .SingleOrDefaultAsync(f => f.FolderId == folderId, cancellationToken);
        if (folder is not null)
            return folder.IsDeleted ? null : folderId;

        var normalized = FolderName.Normalize(NormalizationForm.FormC).ToUpperInvariant();
        var nameTaken = await db.AssignmentFolders.AnyAsync(
            f => f.TeacherId == SeedConstants.TeacherProfileId && f.ParentFolderId == null && f.NormalizedName == normalized,
            cancellationToken);
        if (nameTaken)
            return null;

        db.AssignmentFolders.Add(new AssignmentFolder
        {
            FolderId = folderId,
            TeacherId = SeedConstants.TeacherProfileId,
            Name = FolderName,
            NormalizedName = normalized,
            CreatedByUserId = SeedConstants.TeacherUserId,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        return folderId;
    }

    private static string LocateDataFile(string name)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Persistence", "Seeders", "LearningBank", "data", name),
            Path.Combine(AppContext.BaseDirectory, "LearningBank", "data", name)
        };
        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }

    public static Guid Id(string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("tuteclass-learning-bank:" + key));
        var bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }
}
