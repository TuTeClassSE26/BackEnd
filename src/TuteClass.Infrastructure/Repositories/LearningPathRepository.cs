using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class LearningPathRepository(ApplicationDbContext context) : ILearningPathRepository
{
    private const int MaxBankCandidates = 3000;

    public async Task AddAsync(LearningPath path, CancellationToken cancellationToken = default) =>
        await context.LearningPaths.AddAsync(path, cancellationToken);

    public Task<LearningPath?> GetTreeAsync(Guid learningPathId, CancellationToken cancellationToken = default) =>
        WithTree(context.LearningPaths)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.LearningPathId == learningPathId, cancellationToken);

    public async Task<Guid?> GetPathIdOfActivityAsync(Guid activityId, CancellationToken cancellationToken = default) =>
        await context.LearningPathActivities
            .AsNoTracking()
            .Where(a => a.ActivityId == activityId)
            .Select(a => (Guid?)a.LearningPathId)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<LearningFlashcardReview>> GetFlashcardReviewsAsync(
        Guid learningPathId, CancellationToken cancellationToken = default) =>
        await context.LearningFlashcardReviews
            .Where(r => r.LearningPathId == learningPathId)
            .OrderBy(r => r.DueDate)
            .ThenBy(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task AddFlashcardReviewsAsync(
        IEnumerable<LearningFlashcardReview> reviews, CancellationToken cancellationToken = default) =>
        context.LearningFlashcardReviews.AddRangeAsync(reviews, cancellationToken);

    public async Task AddTemplateAsync(LearningPathTemplate template, CancellationToken cancellationToken = default) =>
        await context.LearningPathTemplates.AddAsync(template, cancellationToken);

    public async Task<IReadOnlyList<LearningPathTemplate>> ListTemplatesAsync(
        Guid teacherId, Guid? subjectId, string? gradeLevel, CancellationToken cancellationToken = default) =>
        await context.LearningPathTemplates
            .AsNoTracking()
            .Where(t => t.TeacherId == teacherId
                        && (subjectId == null || t.SubjectId == subjectId)
                        && (gradeLevel == null || t.GradeLevel == "" || t.GradeLevel == gradeLevel))
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<LearningPathTemplate?> GetTemplateAsync(Guid templateId, CancellationToken cancellationToken = default) =>
        context.LearningPathTemplates.FirstOrDefaultAsync(t => t.TemplateId == templateId, cancellationToken);

    public async Task<IReadOnlyList<LearningPath>> ListForStudentInClassAsync(
        Guid classId, Guid studentId, CancellationToken cancellationToken = default) =>
        await WithTree(context.LearningPaths.AsNoTracking())
            .AsSplitQuery()
            .Where(p => p.ClassId == classId && p.StudentId == studentId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<LearningPath>> ListForStudentAsync(
        Guid studentId, IReadOnlyCollection<string> statuses, CancellationToken cancellationToken = default) =>
        await WithTree(context.LearningPaths.AsNoTracking())
            .AsSplitQuery()
            .Where(p => p.StudentId == studentId && statuses.Contains(p.Status))
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<LearningPath>> ListForTeacherAsync(
        Guid teacherId,
        Guid? classId,
        IReadOnlyCollection<string>? statuses,
        CancellationToken cancellationToken = default)
    {
        var query = WithTree(context.LearningPaths.AsNoTracking()).AsSplitQuery().Where(p => p.TeacherId == teacherId);
        if (classId.HasValue)
            query = query.Where(p => p.ClassId == classId.Value);
        if (statuses is { Count: > 0 })
            query = query.Where(p => statuses.Contains(p.Status));
        return await query.OrderByDescending(p => p.CreatedAt).ToListAsync(cancellationToken);
    }

    public async Task<LearningPathDisplayNames> GetDisplayNamesAsync(
        IReadOnlyCollection<Guid> classIds,
        IReadOnlyCollection<Guid> studentIds,
        CancellationToken cancellationToken = default)
    {
        var classIdList = classIds.ToList();
        var studentIdList = studentIds.ToList();
        var classes = await context.Classes
            .AsNoTracking()
            .Where(c => classIdList.Contains(c.ClassId))
            .Select(c => new { c.ClassId, c.ClassName })
            .ToDictionaryAsync(c => c.ClassId, c => c.ClassName, cancellationToken);
        var students = await context.StudentProfiles
            .AsNoTracking()
            .Where(s => studentIdList.Contains(s.StudentId))
            .Select(s => new { s.StudentId, s.User.FullName, s.User.AvatarUrl })
            .ToListAsync(cancellationToken);
        return new LearningPathDisplayNames(
            classes,
            students.ToDictionary(s => s.StudentId, s => (s.FullName, s.AvatarUrl)));
    }

    public async Task<IReadOnlyList<BankQuestionCandidate>> GetBankQuestionCandidatesAsync(
        Guid teacherId,
        IReadOnlyCollection<Guid> knowledgeNodeIds,
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        if (knowledgeNodeIds.Count == 0)
            return [];
        var ids = knowledgeNodeIds.ToList();

        var rows = await context.AssignmentQuestions
            .AsNoTracking()
            .Where(q => q.CurriculumNodeId != null
                        && ids.Contains(q.CurriculumNodeId.Value)
                        && q.TagConfirmed
                        && q.CognitiveLevel != null
                        && (q.QuestionType == "MCQ" || q.QuestionType == "TRUE_FALSE")
                        && !q.Assignment.IsDeleted
                        && q.Assignment.CreatedByTeacherId == teacherId
                        && q.Assignment.Status != AssignmentStatuses.Draft)
            .OrderBy(q => q.QuestionId)
            .Take(MaxBankCandidates)
            .Select(q => new
            {
                q.QuestionId,
                NodeId = q.CurriculumNodeId!.Value,
                Level = q.CognitiveLevel!.Value,
                q.QuestionType,
                q.Content,
                q.MatchingText,
                Options = q.Options
                    .Where(o => !o.IsDeleted)
                    .OrderBy(o => o.OrderIndex)
                    .Select(o => new { o.OptionId, o.Content, o.IsCorrect })
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        var questionIds = rows.Select(r => r.QuestionId).ToList();
        var seen = (await context.StudentAnswers
                .AsNoTracking()
                .Where(a => a.Attempt.StudentId == studentId && questionIds.Contains(a.QuestionId))
                .Select(a => a.QuestionId)
                .Distinct()
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var own = rows.Select(r => new BankQuestionCandidate(
                r.QuestionId,
                r.NodeId,
                r.Level,
                r.QuestionType,
                r.Content,
                r.Options.Select(o => new QuizOption(o.OptionId, o.Content, o.IsCorrect)).ToList(),
                seen.Contains(r.QuestionId),
                r.MatchingText))
            .ToList();

        // Shared bank: same shape, never answered in an assignment, so never "seen". Own questions win on an id clash.
        var ownIds = own.Select(c => c.QuestionId).ToHashSet();
        var shared = (await GetSharedQuestionCandidatesAsync(ids, cancellationToken))
            .Where(c => !ownIds.Contains(c.QuestionId));
        return own.Concat(shared).ToList();
    }

    private async Task<IReadOnlyList<BankQuestionCandidate>> GetSharedQuestionCandidatesAsync(
        List<Guid> knowledgeNodeIds, CancellationToken cancellationToken)
    {
        var rows = await context.LearningSharedQuestions
            .AsNoTracking()
            .Where(q => knowledgeNodeIds.Contains(q.KnowledgeNodeId)
                        && (q.QuestionType == "MCQ" || q.QuestionType == "TRUE_FALSE"))
            .OrderBy(q => q.QuestionId)
            .Take(MaxBankCandidates)
            .Select(q => new
            {
                q.QuestionId,
                q.KnowledgeNodeId,
                q.CognitiveLevel,
                q.QuestionType,
                q.Content,
                q.MatchingText,
                Options = q.Options
                    .Where(o => !o.IsDeleted)
                    .OrderBy(o => o.OrderIndex)
                    .Select(o => new { o.OptionId, o.Content, o.IsCorrect })
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        return rows.Select(r => new BankQuestionCandidate(
                r.QuestionId,
                r.KnowledgeNodeId,
                r.CognitiveLevel,
                r.QuestionType,
                r.Content,
                r.Options.Select(o => new QuizOption(o.OptionId, o.Content, o.IsCorrect)).ToList(),
                false,
                r.MatchingText,
                IsShared: true))
            .ToList();
    }

    public Task<AssignmentQuestion?> GetTeacherBankQuestionAsync(
        Guid teacherId, Guid questionId, CancellationToken cancellationToken = default) =>
        context.AssignmentQuestions
            .FirstOrDefaultAsync(q => q.QuestionId == questionId
                                      && !q.Assignment.IsDeleted
                                      && q.Assignment.CreatedByTeacherId == teacherId, cancellationToken);

    // ── Knowledge cards ─────────────────────────────────────────────────────

    public async Task<IReadOnlyList<KnowledgeCardCandidate>> GetApprovedKnowledgeCardsAsync(
        Guid teacherId, IReadOnlyCollection<Guid> knowledgeNodeIds, CancellationToken cancellationToken = default)
    {
        if (knowledgeNodeIds.Count == 0)
            return [];
        var ids = knowledgeNodeIds.ToList();
        return await context.LearningKnowledgeCards
            .AsNoTracking()
            .Where(c => (c.TeacherId == teacherId || c.TeacherId == null) && c.IsApproved && ids.Contains(c.KnowledgeNodeId))
            // The teacher's own cards first, then the shared bank.
            .OrderBy(c => c.TeacherId == null ? 1 : 0)
            .ThenBy(c => c.CreatedAt)
            .ThenBy(c => c.CardId)
            .Select(c => new KnowledgeCardCandidate(
                c.CardId, c.KnowledgeNodeId, c.Term, c.Definition, c.MatchText, c.BlankKeyword,
                c.Example, c.CommonMistake, c.Hint))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<LearningKnowledgeCard>> ListKnowledgeCardsAsync(
        Guid teacherId, IReadOnlyCollection<Guid> knowledgeNodeIds, CancellationToken cancellationToken = default)
    {
        if (knowledgeNodeIds.Count == 0)
            return [];
        var ids = knowledgeNodeIds.ToList();
        return await context.LearningKnowledgeCards
            .AsNoTracking()
            .Where(c => (c.TeacherId == teacherId || (c.TeacherId == null && c.IsApproved)) && ids.Contains(c.KnowledgeNodeId))
            .OrderBy(c => c.TeacherId == null ? 1 : 0)
            .ThenBy(c => c.CreatedAt)
            .ThenBy(c => c.CardId)
            .ToListAsync(cancellationToken);
    }

    public Task<LearningKnowledgeCard?> GetKnowledgeCardAsync(Guid cardId, CancellationToken cancellationToken = default) =>
        context.LearningKnowledgeCards.FirstOrDefaultAsync(c => c.CardId == cardId, cancellationToken);

    public Task AddKnowledgeCardsAsync(IEnumerable<LearningKnowledgeCard> cards, CancellationToken cancellationToken = default) =>
        context.LearningKnowledgeCards.AddRangeAsync(cards, cancellationToken);

    private static IQueryable<LearningPath> WithTree(IQueryable<LearningPath> query) =>
        query
            .Include(p => p.Stages)
            .ThenInclude(s => s.Sessions)
            .ThenInclude(x => x.Activities);
}
