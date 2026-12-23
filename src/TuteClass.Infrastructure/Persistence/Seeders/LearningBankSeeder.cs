using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Entities.LearningPaths;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Shared learning-path bank ("Kho chung"), used by every teacher's learning paths next to their own data: real MCQ /
/// true-false questions of Toán 9 Kết nối tri thức (VietJack lesson and chapter-review quizzes, reviewed by hand), every
/// question tagged with its knowledge node ("yêu cầu cần đạt") and cognitive level, plus approved knowledge cards.
/// <list type="bullet">
/// <item>Questions go to <c>LearningSharedQuestions</c>; cards are <c>LearningKnowledgeCards</c> with no owner
/// (<c>TeacherId</c> null).</item>
/// <item>Data: <c>LearningBank/data/kntt-toan-9.json</c> (questions) and <c>kntt-toan-9-cards.json</c> (cards), built by
/// <c>LearningBank/collect_vietjack_quiz.py</c>; <c>kntt-toan-9-vdc.json</c> adds Vận dụng cao questions written for
/// TuteClass (answers checked by <c>LearningBank/vdc_toan9.py</c>), which the VietJack pages hardly have.</item>
/// <item>Earlier versions put this data in the demo teacher's account (closed assignments of Toán 9A in folder
/// "Kho lộ trình – Toán 9 KNTT", cards owned by the teacher). Those assignments and the folder are soft-deleted and the
/// cards moved to the shared bank (same ids), so nothing shows twice.</item>
/// <item>Idempotent on fixed ids: re-running updates text/options/tags in place, adds new questions and soft-deletes
/// questions removed from the file. Ids are the ones the old assignment questions had, so existing paths still match.</item>
/// </list>
/// </summary>
public sealed class LearningBankSeeder(ILogger<LearningBankSeeder> logger) : IDataSeeder
{
    public int Order => 67;

    private const string DataFile = "kntt-toan-9.json";
    private const string CardsFile = "kntt-toan-9-cards.json";
    private const string ApplyHighFile = "kntt-toan-9-vdc.json";

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private sealed record BankFile(List<BankSource> Sources);

    private sealed record BankSource(string Code, string Title, string Chapter, string? Url, List<BankQuestion> Questions);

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

        await RemoveFromTeacherBankAsync(db, file, cancellationToken);

        // Read after the clean-up above: those sources never had teacher assignments.
        var applyHighPath = LocateDataFile(ApplyHighFile);
        if (File.Exists(applyHighPath))
        {
            var applyHigh = JsonSerializer.Deserialize<BankFile>(
                                await File.ReadAllTextAsync(applyHighPath, cancellationToken), Json)
                            ?? throw new InvalidOperationException($"Cannot read {applyHighPath}.");
            file = file with { Sources = [.. file.Sources, .. applyHigh.Sources] };
        }

        var nodeIds = file.Sources.SelectMany(s => s.Questions).Select(q => CurriculumSeeder.IdFromCode(q.KnowledgeCode))
            .Distinct().ToList();
        var existingNodes = (await db.CurriculumNodes.IgnoreQueryFilters()
                .Where(n => nodeIds.Contains(n.CurriculumNodeId) && !n.IsDeleted)
                .Select(n => n.CurriculumNodeId)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // One query and one save: this runs before the API starts listening, so it must stay fast (the deploy health
        // check gives the container a few minutes only).
        var existing = await db.LearningSharedQuestions.IgnoreQueryFilters()
            .Include(q => q.Options)
            .AsSplitQuery()
            .ToDictionaryAsync(q => q.QuestionId, cancellationToken);
        var anchor = DateTime.UtcNow.Date.AddDays(-120);
        var keep = new HashSet<Guid>();
        int added = 0, updated = 0, removed = 0, missingNodes = 0, order = 0;

        foreach (var source in file.Sources)
        {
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
                order++;
                if (!existing.TryGetValue(questionId, out var question))
                {
                    question = new LearningSharedQuestion { QuestionId = questionId, CreatedAt = anchor.AddMinutes(order) };
                    db.LearningSharedQuestions.Add(question);
                    added++;
                }
                else
                {
                    updated++;
                }

                question.KnowledgeNodeId = nodeId;
                question.CognitiveLevel = Enum.Parse<CognitiveLevel>(spec.Level);
                question.QuestionType = spec.Type;
                question.Content = spec.Content;
                question.SourceTitle = source.Title;
                question.SourceUrl = source.Url;
                question.OrderIndex = order;
                question.IsDeleted = false;
                question.DeletedAt = null;

                var keepOptions = new HashSet<Guid>();
                for (var o = 0; o < spec.Options.Count; o++)
                {
                    var optionSpec = spec.Options[o];
                    var optionId = Id($"option:{spec.Key}:{optionSpec.Label}");
                    keepOptions.Add(optionId);
                    var option = question.Options.FirstOrDefault(x => x.OptionId == optionId);
                    if (option is null)
                    {
                        option = new LearningSharedQuestionOption { OptionId = optionId, QuestionId = questionId, CreatedAt = question.CreatedAt };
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
        }

        foreach (var stale in existing.Values.Where(q => !keep.Contains(q.QuestionId) && !q.IsDeleted))
        {
            stale.IsDeleted = true;
            stale.DeletedAt = DateTime.UtcNow;
            removed++;
        }

        await db.SaveChangesAsync(cancellationToken);

        if (missingNodes > 0)
            logger.LogWarning("LearningBankSeeder: {Count} questions skipped, knowledge node not in the curriculum.", missingNodes);
        logger.LogInformation(
            "LearningBankSeeder: shared bank ready (questions added {Added}, updated {Updated}, removed {Removed}).",
            added, updated, removed);

        await SeedCardsAsync(db, cancellationToken);
    }

    /// <summary>
    /// Soft-deletes the closed Toán 9A assignments and the folder that earlier versions created in the demo teacher's
    /// account for this data (the shared bank holds it now). Only the seeded ids are touched.
    /// </summary>
    private async Task RemoveFromTeacherBankAsync(ApplicationDbContext db, BankFile file, CancellationToken cancellationToken)
    {
        var assignmentIds = file.Sources.Select(s => Id($"assignment:{s.Code}")).ToList();
        var assignments = await db.Assignments.IgnoreQueryFilters()
            .Where(a => assignmentIds.Contains(a.AssignmentId) && !a.IsDeleted)
            .Include(a => a.Questions).ThenInclude(q => q.Options)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        var folderId = Id("folder:kntt-toan-9");
        var folder = await db.AssignmentFolders.IgnoreQueryFilters()
            .SingleOrDefaultAsync(f => f.FolderId == folderId && !f.IsDeleted, cancellationToken);
        if (assignments.Count == 0 && folder is null)
            return;

        var now = DateTime.UtcNow;
        foreach (var assignment in assignments)
        {
            assignment.IsDeleted = true;
            assignment.DeletedAt = now;
            assignment.IsRemovedFromBank = true;
            assignment.BankRemovedAt = now;
            foreach (var question in assignment.Questions.Where(q => !q.IsDeleted))
            {
                question.IsDeleted = true;
                question.DeletedAt = now;
                foreach (var option in question.Options.Where(o => !o.IsDeleted))
                {
                    option.IsDeleted = true;
                    option.DeletedAt = now;
                }
            }
        }

        // The folder goes only when the teacher put nothing else in it.
        if (folder is not null && !await db.Assignments.AnyAsync(
                a => a.FolderId == folderId && !assignmentIds.Contains(a.AssignmentId), cancellationToken))
        {
            folder.IsDeleted = true;
            folder.DeletedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "LearningBankSeeder: moved {Count} bank assignments of the demo teacher to the shared bank.", assignments.Count);
    }

    private sealed record CardFile(List<CardSpec> Cards);

    private sealed record CardSpec(
        string Key, string KnowledgeCode, string Term, string Definition, string? MatchText, string? BlankKeyword,
        string? Example, string? Hint);

    /// <summary>
    /// Approved knowledge cards of the shared bank (flashcard, matching, fill-in-the-blank), from
    /// <c>LearningBank/data/kntt-toan-9-cards.json</c>. Same idempotency rules as the questions. Cards that earlier
    /// versions gave the demo teacher (same ids) move to the shared bank.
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
                    // Cards are read in CreatedAt order: keep the order of the file.
                    CreatedAt = anchor.AddMinutes(index)
                };
                db.LearningKnowledgeCards.Add(card);
                added++;
            }
            else
            {
                updated++;
            }

            card.TeacherId = null;
            card.IsApproved = true;
            card.IsDeleted = false;
            card.DeletedAt = null;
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
        logger.LogInformation("LearningBankSeeder: shared knowledge cards ready (added {Added}, updated {Updated}).", added, updated);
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
