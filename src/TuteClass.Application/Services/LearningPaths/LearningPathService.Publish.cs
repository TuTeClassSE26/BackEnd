using System.Diagnostics;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths;

/// <summary>
/// Publishing never stops on missing content. In order it:
/// <list type="number">
/// <item>rebuilds flashcards / matching from the teacher's approved knowledge cards;</item>
/// <item>fills the missing question slots from the bank (same rules as "Bổ sung từ kho");</item>
/// <item>asks the verified AI pipeline for what is still missing (best effort, a few calls at most);</item>
/// <item>drops activities that are still empty (a test without questions cannot be taken);</item>
/// <item>publishes and returns what it did plus a warning per activity that is still short.</item>
/// </list>
/// With <c>topUp = false</c> ("Công bố với câu hiện có") steps 2 and 3 are skipped: activities go out with the
/// questions they already have; empty ones are still dropped.
/// </summary>
public sealed partial class LearningPathService
{
    /// <summary>AI calls made while publishing (each is one pipeline run of up to 20 slots / 40 questions).</summary>
    private const int MaxPublishAiRounds = 3;

    /// <summary>No new AI call starts after this, so the publish request stays well under the client timeout.</summary>
    private static readonly TimeSpan PublishAiTimeBudget = TimeSpan.FromMinutes(4);

    public async Task<LearningPathPublishResultDto> PublishAsync(
        Guid learningPathId, bool topUp = true, CancellationToken cancellationToken = default)
    {
        var path = await LoadForTeacherAsync(learningPathId, cancellationToken);
        if (path.Status != LearningPathStatuses.Draft)
            throw new BadRequestException("Chỉ công bố được lộ trình nháp.");

        var context = await LoadPlanningContextAsync(path, cancellationToken);
        var cardActivities = RefreshFromCards(path, context);

        var fromBank = 0;
        foreach (var activity in topUp ? QuestionActivitiesMissing(path) : [])
        {
            var added = FillFromBank(path, activity, context);
            if (added == 0)
                continue;
            fromBank += added;
            Touch(path, activity);
        }

        var (byAi, aiNote) = topUp ? await TopUpOnPublishAsync(path, context, cancellationToken) : (0, (string?)null);

        var now = DateTime.UtcNow;
        var dropped = DropEmptyActivities(path, now);
        if (dropped.Count > 0)
            LearningPathAdaptation.Renumber(path);
        if (LearningProgressEngine.OrderedActivities(path).Count == 0)
            throw new BadRequestException("Lộ trình chưa có hoạt động nào có nội dung, chưa công bố được.");
        path.HasPreTest = LearningProgressEngine.OrderedActivities(path).Any(a => a.Kind == LearningActivityKinds.PreTest);

        var warnings = PublishWarnings(path);
        path.Status = LearningPathStatuses.Published;
        path.PublishedAt = now;
        path.UpdatedAt = now;
        LearningProgressEngine.Refresh(path, now);

        var studentUserId = await GetStudentUserIdAsync(path, cancellationToken);
        if (studentUserId is Guid userId)
        {
            await NotifyAsync(
                NotificationEventTypes.LearningPathPublished,
                $"learning_path.published:{path.LearningPathId:D}",
                "Lộ trình học mới",
                $"Thầy/cô đã tạo lộ trình \"{path.Title}\" cho em, bắt đầu từ {path.StartDate:dd/MM/yyyy}.",
                path,
                [userId],
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Learning path published: PathId={PathId}, Cards={Cards}, Bank={Bank}, Ai={Ai}, Dropped={Dropped}, Warnings={Warnings}",
            path.LearningPathId, cardActivities, fromBank, byAi, dropped.Count, warnings.Count);
        return new LearningPathPublishResultDto(
            LearningPathMapping.ToDetail(path, forStudent: false), cardActivities, fromBank, byAi, aiNote, warnings, dropped);
    }

    /// <summary>"Cập nhật thẻ từ kho": rebuilds untouched flashcard / matching activities from the approved cards.</summary>
    public async Task<KnowledgeCardRefreshResultDto> RefreshCardsAsync(Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var path = await LoadForTeacherAsync(learningPathId, cancellationToken);
        if (path.Status is not (LearningPathStatuses.Draft or LearningPathStatuses.Published))
            throw new BadRequestException("Lộ trình đã kết thúc, không sửa được.");
        var context = await LoadPlanningContextAsync(path, cancellationToken);
        var updated = RefreshFromCards(path, context);
        if (updated > 0)
            await unitOfWork.SaveChangesAsync(cancellationToken);
        return new KnowledgeCardRefreshResultDto(updated, LearningPathMapping.ToDetail(path, forStudent: false));
    }

    /// <summary>
    /// Rebuilds untouched FLASHCARD / MATCHING activities the teacher did not write by hand. Cards win over curriculum and
    /// AI content; an activity built from cards falls back to the curriculum when its cards were removed.
    /// </summary>
    private static int RefreshFromCards(LearningPath path, PlanningContext context)
    {
        var updated = 0;
        foreach (var activity in LearningProgressEngine.OrderedActivities(path)
                     .Where(a => a.Kind is LearningActivityKinds.Flashcard or LearningActivityKinds.Matching
                                 && IsUntouched(a) && a.ContentSource != LearningContentSources.Teacher))
        {
            var lesson = LessonOf(path, activity, context);
            var size = Math.Max(1, activity.RequestedItemCount);
            string json;
            bool usesCards;
            int count;
            bool same;
            if (activity.Kind == LearningActivityKinds.Flashcard)
            {
                var content = LearningContentBuilder.BuildFlashcards(lesson, size, context.Cards);
                var old = LearningContentJson.Deserialize<FlashcardContent>(activity.ContentJson)?.Cards ?? [];
                (json, usesCards, count) = (LearningContentJson.Serialize(content), LearningContentBuilder.UsesCards(content), content.Cards.Count);
                // Item ids are new on every build, so compare what the student would see.
                same = old.Select(c => c with { Id = Guid.Empty }).SequenceEqual(content.Cards.Select(c => c with { Id = Guid.Empty }));
            }
            else
            {
                var content = LearningContentBuilder.BuildMatching(lesson, size, context.Cards);
                var old = LearningContentJson.Deserialize<MatchingContent>(activity.ContentJson)?.Pairs ?? [];
                (json, usesCards, count) = (LearningContentJson.Serialize(content), LearningContentBuilder.UsesCards(content), content.Pairs.Count);
                same = old.Select(p => p with { LeftId = Guid.Empty, RightId = Guid.Empty })
                    .SequenceEqual(content.Pairs.Select(p => p with { LeftId = Guid.Empty, RightId = Guid.Empty }));
            }

            // Nothing from the bank and it was not built from cards before: keep the curriculum / AI content as is.
            if (!usesCards && activity.ContentSource != LearningContentSources.KnowledgeCard)
                continue;
            if (same)
                continue;
            activity.ContentJson = json;
            activity.ContentSource = usesCards ? LearningContentSources.KnowledgeCard : LearningContentSources.Curriculum;
            activity.MissingItemCount = Math.Max(0, activity.RequestedItemCount - count);
            Touch(path, activity);
            updated++;
        }

        return updated;
    }

    private static List<LearningPathActivity> QuestionActivitiesMissing(LearningPath path) =>
        LearningProgressEngine.OrderedActivities(path)
            .Where(a => LearningActivityKinds.UsesQuestions(a.Kind) && a.MissingItemCount > 0 && IsUntouched(a))
            .ToList();

    /// <summary>AI rounds while publishing. Never throws for AI problems: returns a note for the teacher instead.</summary>
    private async Task<(int Added, string? Note)> TopUpOnPublishAsync(
        LearningPath path, PlanningContext context, CancellationToken cancellationToken)
    {
        if (QuestionActivitiesMissing(path).Count == 0)
            return (0, null);
        if (aiClient is null)
            return (0, "Dịch vụ AI chưa được cấu hình nên chưa sinh bù câu thiếu.");

        var classEntity = await classRepository.GetByIdWithDetailsAsync(path.ClassId, cancellationToken)
                          ?? throw new NotFoundException("Class", path.ClassId);
        if (AiGrade(classEntity.GradeLevel) is not int grade)
            return (0, "AI chỉ sinh câu hỏi cho lớp từ khối 1 đến 12.");

        var attempted = new HashSet<Guid>();
        var added = 0;
        var updated = 0;
        var clock = Stopwatch.StartNew();
        for (var round = 0; round < MaxPublishAiRounds && clock.Elapsed < PublishAiTimeBudget; round++)
        {
            var before = attempted.Count;
            try
            {
                var result = await TopUpQuestionsWithAiAsync(
                    path, context, aiClient, classEntity.Subject.SubjectName, grade, cancellationToken, attempted);
                added += result.Added;
                updated += result.Updated;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Learning path publish: AI top-up failed, PathId={PathId}", path.LearningPathId);
                // Credit / plan problems carry a message written for the teacher; anything else stays generic.
                var reason = ex is ForbiddenException or ConflictException or BadRequestException ? ex.Message : "dịch vụ AI đang lỗi";
                return (added, $"Chưa sinh bù hết bằng AI: {reason}");
            }

            if (attempted.Count == before)
                break;
        }

        if (updated > 0)
            path.AiEnriched = true;
        return (added, null);
    }

    /// <summary>
    /// Removes activities a student could not do: question activities without a single question and practice activities
    /// without cards / pairs; then sessions and stages left empty. Returns the titles dropped.
    /// <para>
    /// Rows already in the database are soft-deleted. Rows created in this request (ids not in
    /// <paramref name="existingIds"/>) are taken out of the tree instead, so they are never inserted: the auditable
    /// interceptor resets <c>IsDeleted</c> on added entities, so "add then soft-delete" would store them as live.
    /// </para>
    /// </summary>
    /// <param name="existingIds">Activity and session ids loaded from the database; null = every row is existing.</param>
    private static List<string> DropEmptyActivities(LearningPath path, DateTime nowUtc, IReadOnlySet<Guid>? existingIds = null)
    {
        bool IsNew(Guid id) => existingIds is not null && !existingIds.Contains(id);
        var dropped = new List<string>();
        foreach (var session in path.Stages.Where(s => !s.IsDeleted).SelectMany(s => s.Sessions).Where(x => !x.IsDeleted))
        {
            foreach (var activity in session.Activities.Where(a => !a.IsDeleted).ToList())
            {
                if (!IsEmpty(activity))
                    continue;
                dropped.Add(activity.Title);
                if (IsNew(activity.ActivityId))
                {
                    session.Activities.Remove(activity);
                    continue;
                }

                activity.IsDeleted = true;
                activity.DeletedAt = nowUtc;
            }
        }

        if (dropped.Count == 0)
            return dropped;

        foreach (var stage in path.Stages.Where(s => !s.IsDeleted))
        {
            foreach (var session in stage.Sessions.Where(x => !x.IsDeleted && x.Activities.All(a => a.IsDeleted)).ToList())
            {
                if (IsNew(session.SessionId))
                {
                    stage.Sessions.Remove(session);
                    continue;
                }

                session.IsDeleted = true;
                session.DeletedAt = nowUtc;
            }

            if (stage.Sessions.All(x => x.IsDeleted))
            {
                stage.IsDeleted = true;
                stage.DeletedAt = nowUtc;
            }
        }

        return dropped;
    }

    /// <summary>Activity ids and session ids of the tree as loaded, to tell rows created in this request apart.</summary>
    private static HashSet<Guid> TreeIds(LearningPath path) =>
        path.Stages.SelectMany(s => s.Sessions)
            .SelectMany(x => x.Activities.Select(a => a.ActivityId).Append(x.SessionId))
            .ToHashSet();

    private static bool IsEmpty(LearningPathActivity activity) => activity.Kind switch
    {
        LearningActivityKinds.Flashcard => (LearningContentJson.Deserialize<FlashcardContent>(activity.ContentJson)?.Cards.Count ?? 0) == 0,
        LearningActivityKinds.Matching => (LearningContentJson.Deserialize<MatchingContent>(activity.ContentJson)?.Pairs.Count ?? 0) == 0,
        _ when LearningActivityKinds.UsesQuestions(activity.Kind) =>
            (LearningContentJson.Deserialize<QuizContent>(activity.ContentJson)?.Questions.Count ?? 0) == 0,
        _ => false
    };

    /// <summary>One line per question activity that goes to the student with fewer questions than planned.</summary>
    public static IReadOnlyList<string> PublishWarnings(LearningPath path) =>
        LearningProgressEngine.OrderedActivities(path)
            .Where(a => LearningActivityKinds.UsesQuestions(a.Kind) && a.MissingItemCount > 0)
            .Select(a => $"\"{a.Title}\" còn thiếu {a.MissingItemCount}/{a.RequestedItemCount} câu")
            .ToList();
}
