using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.LearningPaths.Content;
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

        return rows.Select(r => new BankQuestionCandidate(
                r.QuestionId,
                r.NodeId,
                r.Level,
                r.QuestionType,
                r.Content,
                r.Options.Select(o => new QuizOption(o.OptionId, o.Content, o.IsCorrect)).ToList(),
                seen.Contains(r.QuestionId)))
            .ToList();
    }

    private static IQueryable<LearningPath> WithTree(IQueryable<LearningPath> query) =>
        query
            .Include(p => p.Stages)
            .ThenInclude(s => s.Sessions)
            .ThenInclude(x => x.Activities);
}
