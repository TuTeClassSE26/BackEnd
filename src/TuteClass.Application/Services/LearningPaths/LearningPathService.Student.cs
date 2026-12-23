using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths;

public sealed partial class LearningPathService
{
    public async Task<IReadOnlyList<LearningPathSummaryDto>> ListMineAsync(CancellationToken cancellationToken = default)
    {
        var studentId = await RequireStudentIdAsync(cancellationToken);
        var paths = await learningPathRepository.ListForStudentAsync(studentId, StudentVisibleStatuses, cancellationToken);
        return paths.Select(LearningPathMapping.ToSummary).ToList();
    }

    public async Task<LearningPathDetailDto> GetMineAsync(Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var path = await LoadForStudentAsync(learningPathId, cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: true);
    }

    /// <summary>
    /// Grades one attempt, then applies the adaptive rules in this order:
    /// PRE_TEST → re-plan untouched lessons; failed lesson checkpoint → remedial session (+ teacher notice);
    /// FLASHCARD → spaced-repetition rows; path completed → teacher notice.
    /// </summary>
    public async Task<SubmitActivityResultDto> SubmitActivityAsync(
        Guid activityId, ActivitySubmission submission, CancellationToken cancellationToken = default)
    {
        var pathId = await learningPathRepository.GetPathIdOfActivityAsync(activityId, cancellationToken)
                     ?? throw new NotFoundException("LearningPathActivity", activityId);
        var path = await LoadForStudentAsync(pathId, cancellationToken);
        var activity = LearningProgressEngine.OrderedActivities(path).FirstOrDefault(a => a.ActivityId == activityId)
                       ?? throw new NotFoundException("LearningPathActivity", activityId);
        if (activity.Status == LearningActivityStatuses.Locked)
            throw new BadRequestException("Hoạt động này chưa mở.");

        if (LearningActivityKinds.UsesQuestions(activity.Kind)
            && (LearningContentJson.Deserialize<QuizContent>(activity.ContentJson)?.Questions.Count ?? 0) == 0)
            throw new BadRequestException("Nhiệm vụ này chưa có câu hỏi. Em báo thầy/cô bổ sung rồi làm sau nhé.");

        var grade = LearningActivityGrader.Grade(activity.Kind, activity.ContentJson, submission);

        // A finished activity (or any activity of a finished path) is redone as practice: graded and shown with its
        // answers, but the recorded progress, scores, adaptation and the teacher's report stay as they were.
        // Only the attempt counter moves, so the student sees how many times the task was really done. The unlock
        // rules read AttemptCount only while an activity is AVAILABLE, so counting a finished one changes nothing else.
        if (path.Status != LearningPathStatuses.Published || LearningProgressEngine.IsFinished(activity))
        {
            if (LearningProgressEngine.IsFinished(activity))
            {
                activity.AttemptCount++;
                activity.UpdatedAt = DateTime.UtcNow;
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }
            return PracticeResult(path, activity, grade);
        }

        var now = DateTime.UtcNow;
        var existingIds = TreeIds(path);
        LearningProgressEngine.RecordAttempt(path, activity, grade.ScorePercent, LearningContentJson.Serialize(grade), now);
        path.UpdatedAt = now;

        var changes = new List<string>();
        var finished = LearningProgressEngine.IsFinished(activity);
        if (finished && activity.Kind == LearningActivityKinds.PreTest)
            changes.AddRange(await ApplyPreTestAsync(path, grade, cancellationToken));

        if (finished && activity.Kind == LearningActivityKinds.Checkpoint && !activity.CanTestOut && activity.Passed == false)
            changes.AddRange(await HandleFailedCheckpointAsync(path, activity, now, cancellationToken));

        if (activity.Kind == LearningActivityKinds.Flashcard)
            await SeedFlashcardReviewsAsync(path, activity, submission, cancellationToken);

        if (changes.Count > 0)
        {
            // A rebuilt lesson or a remedial session may find no unused bank question (each question is used once per
            // path): such activities cannot be taken, so they go, like at publish time, instead of blocking the student.
            var dropped = DropEmptyActivities(path, now, existingIds);
            if (dropped.Count > 0)
                changes.Add($"Bỏ qua {dropped.Count} nhiệm vụ mới vì kho chưa còn câu hỏi phù hợp.");
            LearningPathAdaptation.Renumber(path);
            LearningProgressEngine.Refresh(path, now);
        }

        if (path.Status == LearningPathStatuses.Completed)
            await NotifyTeacherAsync(
                path, NotificationEventTypes.LearningPathCompleted, $"learning_path.completed:{path.LearningPathId:D}",
                "Học sinh hoàn thành lộ trình", $"Học sinh đã hoàn thành lộ trình \"{path.Title}\". Xem báo cáo để so sánh trước và sau.",
                cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        var next = LearningProgressEngine.OrderedActivities(path)
            .FirstOrDefault(a => a.Status == LearningActivityStatuses.Available);
        return new SubmitActivityResultDto(
            activity.ActivityId,
            grade.ScorePercent,
            activity.Passed,
            activity.Status,
            activity.AttemptCount,
            Math.Max(0, activity.MaxAttempts - activity.AttemptCount),
            grade.Items.Select(i => new SubmitActivityItemResultDto(i.ItemId, i.Correct, i.Earned)).ToList(),
            next?.ActivityId,
            path.Status,
            finished ? LearningPathMapping.ProjectContent(activity, forStudent: false) : null,
            changes);
    }

    private static SubmitActivityResultDto PracticeResult(LearningPath path, LearningPathActivity activity, GradeResult grade)
    {
        var gated = activity.PassThresholdPercent > 0m;
        return new SubmitActivityResultDto(
            activity.ActivityId,
            grade.ScorePercent,
            gated ? grade.ScorePercent >= activity.PassThresholdPercent : null,
            activity.Status,
            activity.AttemptCount,
            0,
            grade.Items.Select(i => new SubmitActivityItemResultDto(i.ItemId, i.Correct, i.Earned)).ToList(),
            null,
            path.Status,
            LearningPathMapping.ProjectContent(activity, forStudent: false),
            [],
            IsPractice: true);
    }

    public async Task<IReadOnlyList<CheckedItem>> CheckActivityAsync(
        Guid activityId, ActivitySubmission submission, CancellationToken cancellationToken = default)
    {
        var pathId = await learningPathRepository.GetPathIdOfActivityAsync(activityId, cancellationToken)
                     ?? throw new NotFoundException("LearningPathActivity", activityId);
        var path = await LoadForStudentAsync(pathId, cancellationToken);
        var activity = LearningProgressEngine.OrderedActivities(path).FirstOrDefault(a => a.ActivityId == activityId)
                       ?? throw new NotFoundException("LearningPathActivity", activityId);
        if (!LearningActivityChecker.IsCheckable(activity.Kind))
            throw new BadRequestException("Bài kiểm tra chỉ có kết quả sau khi nộp.");
        if (activity.Status == LearningActivityStatuses.Locked)
            throw new BadRequestException("Hoạt động này chưa mở.");
        return LearningActivityChecker.Check(activity.Kind, activity.ContentJson, submission);
    }

    // ── Spaced repetition ───────────────────────────────────────────────────

    public async Task<FlashcardReviewQueueDto> GetDueFlashcardsAsync(
        Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var path = await LoadForStudentAsync(learningPathId, cancellationToken);
        var reviews = await learningPathRepository.GetFlashcardReviewsAsync(path.LearningPathId, cancellationToken);
        var today = VietnamToday();
        var cards = CardsById(path);

        var due = reviews
            .Where(r => r.DueDate <= today && cards.ContainsKey(r.CardId))
            .OrderBy(r => r.Box)
            .ThenBy(r => r.DueDate)
            .Select(r =>
            {
                var card = cards[r.CardId];
                return new FlashcardReviewItemDto(
                    r.CardId, r.ActivityId, r.KnowledgeNodeId, card.Front, card.Back, card.Example, card.CommonMistake,
                    card.Hint, r.Box, r.DueDate, r.ReviewCount);
            })
            .ToList();

        return new FlashcardReviewQueueDto(
            path.LearningPathId,
            today,
            due.Count,
            reviews.Count,
            reviews.GroupBy(r => r.Box).ToDictionary(g => g.Key, g => g.Count()),
            due);
    }

    public async Task<FlashcardReviewResultDto> ReviewFlashcardAsync(
        Guid learningPathId, Guid cardId, bool remembered, CancellationToken cancellationToken = default)
    {
        var path = await LoadForStudentAsync(learningPathId, cancellationToken);
        var reviews = await learningPathRepository.GetFlashcardReviewsAsync(path.LearningPathId, cancellationToken);
        var review = reviews.FirstOrDefault(r => r.CardId == cardId)
                     ?? throw new NotFoundException("LearningFlashcardReview", cardId);
        var today = VietnamToday();
        if (review.DueDate > today)
            throw new BadRequestException("Thẻ này chưa đến hạn ôn.");

        var (box, due) = LearningFlashcardScheduler.Next(review.Box, remembered, today);
        review.Box = box;
        review.DueDate = due;
        review.ReviewCount++;
        if (!remembered)
            review.LapseCount++;
        review.LastReviewedAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new FlashcardReviewResultDto(
            cardId, box, due, review.ReviewCount, reviews.Count(r => r.DueDate <= today));
    }

    private async Task SeedFlashcardReviewsAsync(
        LearningPath path, LearningPathActivity activity, ActivitySubmission submission, CancellationToken cancellationToken)
    {
        var content = LearningContentJson.Deserialize<FlashcardContent>(activity.ContentJson);
        if (content is null || content.Cards.Count == 0)
            return;
        var existing = (await learningPathRepository.GetFlashcardReviewsAsync(path.LearningPathId, cancellationToken))
            .Select(r => r.CardId)
            .ToHashSet();
        var known = (submission.KnownCardIds ?? []).ToHashSet();
        var today = VietnamToday();
        var rows = content.Cards
            .Where(c => !existing.Contains(c.Id))
            .Select(c =>
            {
                var (box, due) = LearningFlashcardScheduler.Initial(known.Contains(c.Id), today);
                return new LearningFlashcardReview
                {
                    LearningPathId = path.LearningPathId,
                    ActivityId = activity.ActivityId,
                    CardId = c.Id,
                    KnowledgeNodeId = c.KnowledgeNodeId,
                    Box = box,
                    DueDate = due
                };
            })
            .ToList();
        if (rows.Count > 0)
            await learningPathRepository.AddFlashcardReviewsAsync(rows, cancellationToken);
    }

    private static Dictionary<Guid, FlashcardItem> CardsById(LearningPath path) =>
        LearningProgressEngine.OrderedActivities(path)
            .Where(a => a.Kind == LearningActivityKinds.Flashcard)
            .SelectMany(a => LearningContentJson.Deserialize<FlashcardContent>(a.ContentJson)?.Cards ?? [])
            .GroupBy(c => c.Id)
            .ToDictionary(g => g.Key, g => g.First());
}
