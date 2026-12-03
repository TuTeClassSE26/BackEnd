using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.AiCredits;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths;

/// <summary>
/// The teacher's knowledge cards ("Kho thẻ kiến thức"): one card per concept of a knowledge node, reused by every
/// learning path for flashcards, matching and fill-in-the-blank. AI only drafts cards; a draft reaches a path once
/// the teacher approves it. Lessons also list the approved cards of the shared bank (<c>TeacherId</c> null,
/// <c>IsShared</c>), which every teacher uses and nobody edits here.
/// </summary>
public interface ILearningKnowledgeCardService
{
    Task<KnowledgeCardLessonDto> GetLessonAsync(Guid lessonNodeId, CancellationToken cancellationToken = default);

    Task<KnowledgeCardDto> CreateAsync(KnowledgeCardInput input, CancellationToken cancellationToken = default);

    Task<KnowledgeCardDto> UpdateAsync(Guid cardId, KnowledgeCardInput input, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid cardId, CancellationToken cancellationToken = default);

    /// <summary>Approves several cards at once (AI drafts). Returns how many changed.</summary>
    Task<int> ApproveAsync(IReadOnlyList<Guid> cardIds, CancellationToken cancellationToken = default);

    /// <summary>AI drafts cards (not approved) for the knowledge nodes of a lesson; existing terms are skipped.</summary>
    Task<KnowledgeCardDraftResultDto> DraftWithAiAsync(Guid lessonNodeId, CancellationToken cancellationToken = default);
}

public sealed class LearningKnowledgeCardService(
    ILearningPathRepository repository,
    ICurriculumRepository curriculumRepository,
    ISubjectRepository subjectRepository,
    IUserRepository userRepository,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    ILearningPathAiClient? aiClient,
    ILogger<LearningKnowledgeCardService> logger,
    IAiCreditService? aiCredits = null) : ILearningKnowledgeCardService
{
    public const int MaxTermLength = 300;
    public const int MaxDefinitionLength = 600;
    public const int MaxMatchTextLength = 200;
    public const int MaxKeywordLength = 100;
    public const int MaxNoteLength = 600;
    public const int MaxHintLength = 300;
    public const int MaxApprovePerCall = 200;

    /// <summary>Cards asked from AI per knowledge node (the AI-Services stage holds 30 at most).</summary>
    private const int AiCardsPerKnowledge = 2;
    private const int MaxAiCardsPerCall = 30;

    public async Task<KnowledgeCardLessonDto> GetLessonAsync(Guid lessonNodeId, CancellationToken cancellationToken = default)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        var (lesson, chapter, knowledge) = await LoadLessonAsync(lessonNodeId, cancellationToken);
        return await BuildLessonAsync(teacherId, lesson, chapter, knowledge, cancellationToken);
    }

    public async Task<KnowledgeCardDto> CreateAsync(KnowledgeCardInput input, CancellationToken cancellationToken = default)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        await RequireKnowledgeNodeAsync(input.KnowledgeNodeId, cancellationToken);
        var card = new LearningKnowledgeCard { TeacherId = teacherId, KnowledgeNodeId = input.KnowledgeNodeId };
        Apply(card, input);
        await repository.AddKnowledgeCardsAsync([card], cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(card);
    }

    public async Task<KnowledgeCardDto> UpdateAsync(Guid cardId, KnowledgeCardInput input, CancellationToken cancellationToken = default)
    {
        var card = await LoadOwnCardAsync(cardId, cancellationToken);
        if (input.KnowledgeNodeId != card.KnowledgeNodeId)
        {
            await RequireKnowledgeNodeAsync(input.KnowledgeNodeId, cancellationToken);
            card.KnowledgeNodeId = input.KnowledgeNodeId;
        }

        Apply(card, input);
        card.UpdatedAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(card);
    }

    public async Task DeleteAsync(Guid cardId, CancellationToken cancellationToken = default)
    {
        var card = await LoadOwnCardAsync(cardId, cancellationToken);
        card.IsDeleted = true;
        card.DeletedAt = DateTime.UtcNow;
        card.DeletedByUserId = currentUser.UserId;
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> ApproveAsync(IReadOnlyList<Guid> cardIds, CancellationToken cancellationToken = default)
    {
        if (cardIds is not { Count: > 0 })
            throw new BadRequestException("Chọn ít nhất một thẻ.");
        if (cardIds.Count > MaxApprovePerCall)
            throw new BadRequestException($"Mỗi lần duyệt tối đa {MaxApprovePerCall} thẻ.");
        var changed = 0;
        foreach (var id in cardIds.Distinct())
        {
            var card = await LoadOwnCardAsync(id, cancellationToken);
            if (card.IsApproved)
                continue;
            card.IsApproved = true;
            card.UpdatedAt = DateTime.UtcNow;
            changed++;
        }

        if (changed > 0)
            await unitOfWork.SaveChangesAsync(cancellationToken);
        return changed;
    }

    public async Task<KnowledgeCardDraftResultDto> DraftWithAiAsync(Guid lessonNodeId, CancellationToken cancellationToken = default)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        if (aiClient is null)
            throw new ServiceUnavailableException("Dịch vụ AI chưa được cấu hình.");
        var (lesson, chapter, knowledge) = await LoadLessonAsync(lessonNodeId, cancellationToken);
        if (knowledge.Count == 0)
            throw new BadRequestException("Bài này chưa có nút kiến thức nào để soạn thẻ.");
        var subject = await subjectRepository.GetByIdAsync(lesson.SubjectId, cancellationToken)
                      ?? throw new NotFoundException("Subject", lesson.SubjectId);

        var stageKey = lesson.CurriculumNodeId.ToString("D");
        var request = new LearningPathAiRequest(
            subject.SubjectName,
            GradeDisplay(lesson.GradeLevel),
            "AVERAGE",
            LearningPathGoals.Auto,
            [
                new LearningPathAiStage(
                    stageKey, lesson.Name, chapter?.Name, StageStrategies.Consolidate, null,
                    Math.Min(MaxAiCardsPerCall, knowledge.Count * AiCardsPerKnowledge),
                    knowledge.Select(k => new LearningPathAiKnowledge(k.CurriculumNodeId, k.Name, k.Requirement)).ToList())
            ],
            []);
        var response = aiCredits is null
            ? await aiClient.GenerateContentAsync(request, cancellationToken)
            : await aiCredits.RunAsync(teacherId, AiFeatures.LearningPathContent, 0,
                ct => aiClient.GenerateContentAsync(request, ct), cancellationToken);

        var allowed = knowledge.Select(k => k.CurriculumNodeId).ToHashSet();
        var existing = (await repository.ListKnowledgeCardsAsync(teacherId, allowed, cancellationToken))
            .Select(c => (c.KnowledgeNodeId, Term: Normalize(c.Term)))
            .ToHashSet();
        var drafts = new List<LearningKnowledgeCard>();
        foreach (var flashcard in (response.Stages ?? []).Where(s => s.StageKey == stageKey).SelectMany(s => s.Flashcards ?? []))
        {
            var term = Clip(flashcard.Front, MaxTermLength);
            var definition = Clip(flashcard.Back, MaxDefinitionLength);
            if (term is null || definition is null || !allowed.Contains(flashcard.KnowledgeNodeId)
                || !existing.Add((flashcard.KnowledgeNodeId, Normalize(term))))
                continue;
            drafts.Add(new LearningKnowledgeCard
            {
                TeacherId = teacherId,
                KnowledgeNodeId = flashcard.KnowledgeNodeId,
                Term = term,
                Definition = definition,
                Example = Clip(flashcard.Example, MaxNoteLength),
                CommonMistake = Clip(flashcard.CommonMistake, MaxNoteLength),
                Hint = Clip(flashcard.Hint, MaxHintLength),
                Source = KnowledgeCardSources.Ai,
                IsApproved = false
            });
        }

        if (drafts.Count > 0)
        {
            await repository.AddKnowledgeCardsAsync(drafts, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation(
            "Knowledge card AI drafts: LessonId={LessonId}, TeacherId={TeacherId}, Created={Created}",
            lessonNodeId, teacherId, drafts.Count);
        return new KnowledgeCardDraftResultDto(
            drafts.Count, await BuildLessonAsync(teacherId, lesson, chapter, knowledge, cancellationToken));
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    /// <summary>Validates the texts and copies them onto the card. Throws 400 with the field at fault.</summary>
    public static void Apply(LearningKnowledgeCard card, KnowledgeCardInput input)
    {
        var term = Clip(input.Term, int.MaxValue) ?? throw new BadRequestException("Thẻ cần có thuật ngữ.");
        var definition = Clip(input.Definition, int.MaxValue) ?? throw new BadRequestException("Thẻ cần có định nghĩa.");
        if (term.Length > MaxTermLength)
            throw new BadRequestException($"Thuật ngữ tối đa {MaxTermLength} ký tự.");
        if (definition.Length > MaxDefinitionLength)
            throw new BadRequestException($"Định nghĩa tối đa {MaxDefinitionLength} ký tự.");

        var matchText = Clip(input.MatchText, int.MaxValue);
        if (matchText is { Length: > MaxMatchTextLength })
            throw new BadRequestException($"Đáp án ngắn để nối tối đa {MaxMatchTextLength} ký tự.");

        var keyword = Clip(input.BlankKeyword, int.MaxValue);
        if (keyword is not null)
        {
            if (keyword.Length > MaxKeywordLength)
                throw new BadRequestException($"Từ khoá để điền tối đa {MaxKeywordLength} ký tự.");
            if (LearningContentBuilder.KeywordOf(definition, keyword) is null)
                throw new BadRequestException("Từ khoá để điền phải nằm trong định nghĩa (và ngắn hơn định nghĩa).");
        }

        var example = Clip(input.Example, int.MaxValue);
        var mistake = Clip(input.CommonMistake, int.MaxValue);
        var hint = Clip(input.Hint, int.MaxValue);
        if (example is { Length: > MaxNoteLength } || mistake is { Length: > MaxNoteLength })
            throw new BadRequestException($"Ví dụ và lỗi hay gặp tối đa {MaxNoteLength} ký tự.");
        if (hint is { Length: > MaxHintLength })
            throw new BadRequestException($"Gợi ý tối đa {MaxHintLength} ký tự.");

        card.Term = term;
        card.Definition = definition;
        card.MatchText = matchText;
        card.BlankKeyword = keyword;
        card.Example = example;
        card.CommonMistake = mistake;
        card.Hint = hint;
        card.IsApproved = input.IsApproved;
    }

    public static KnowledgeCardDto ToDto(LearningKnowledgeCard c) =>
        new(c.CardId, c.KnowledgeNodeId, c.Term, c.Definition, c.MatchText, c.BlankKeyword, c.Example, c.CommonMistake,
            c.Hint, c.Source, c.IsApproved, c.CreatedAt, c.UpdatedAt, c.IsShared);

    private async Task<KnowledgeCardLessonDto> BuildLessonAsync(
        Guid teacherId, CurriculumNode lesson, CurriculumNode? chapter, IReadOnlyList<CurriculumNode> knowledge,
        CancellationToken cancellationToken)
    {
        var cards = await repository.ListKnowledgeCardsAsync(
            teacherId, knowledge.Select(k => k.CurriculumNodeId).ToList(), cancellationToken);
        var byNode = cards.ToLookup(c => c.KnowledgeNodeId);
        return new KnowledgeCardLessonDto(
            lesson.CurriculumNodeId,
            lesson.Name,
            chapter?.Name,
            knowledge.Select(k => new KnowledgeCardNodeDto(
                k.CurriculumNodeId, k.Name, k.Requirement, byNode[k.CurriculumNodeId].Select(ToDto).ToList())).ToList());
    }

    private async Task<(CurriculumNode Lesson, CurriculumNode? Chapter, IReadOnlyList<CurriculumNode> Knowledge)> LoadLessonAsync(
        Guid lessonNodeId, CancellationToken cancellationToken)
    {
        var lesson = (await curriculumRepository.ListByIdsAsync([lessonNodeId], cancellationToken)).FirstOrDefault()
                     ?? throw new NotFoundException("CurriculumNode", lessonNodeId);
        if (lesson.NodeType != CurriculumNodeType.Lesson)
            throw new BadRequestException("Chọn một bài học để xem thẻ kiến thức.");
        var all = await curriculumRepository.ListNodesAsync(lesson.SubjectId, lesson.GradeLevel, lesson.TextbookSeriesId, cancellationToken);
        var chapter = lesson.ParentId is Guid parent ? all.FirstOrDefault(n => n.CurriculumNodeId == parent) : null;
        var knowledge = all
            .Where(n => n.ParentId == lesson.CurriculumNodeId && n.NodeType == CurriculumNodeType.Knowledge)
            .OrderBy(n => n.SortOrder)
            .ToList();
        return (lesson, chapter, knowledge);
    }

    private async Task RequireKnowledgeNodeAsync(Guid nodeId, CancellationToken cancellationToken)
    {
        var node = (await curriculumRepository.ListByIdsAsync([nodeId], cancellationToken)).FirstOrDefault()
                   ?? throw new NotFoundException("CurriculumNode", nodeId);
        if (node.NodeType != CurriculumNodeType.Knowledge)
            throw new BadRequestException("Thẻ phải gắn với một nút kiến thức.");
    }

    private async Task<LearningKnowledgeCard> LoadOwnCardAsync(Guid cardId, CancellationToken cancellationToken)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        var card = await repository.GetKnowledgeCardAsync(cardId, cancellationToken);
        if (card is { IsShared: true })
            throw new BadRequestException("Thẻ của kho chung chỉ để dùng, không sửa / xoá được. Hãy thêm thẻ riêng nếu cần.");
        // Another teacher's card is reported as missing, not forbidden.
        if (card is null || card.TeacherId != teacherId)
            throw new NotFoundException("LearningKnowledgeCard", cardId);
        return card;
    }

    private async Task<Guid> RequireTeacherIdAsync(CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            throw new UnauthorizedException();
        var user = await userRepository.GetByIdWithProfilesAsync(currentUser.UserId.Value, asNoTracking: true, cancellationToken)
                   ?? throw new NotFoundException("User", currentUser.UserId.Value);
        return user.TeacherProfile?.TeacherId
               ?? throw new ForbiddenException("Chỉ giáo viên mới quản lý được thẻ kiến thức.");
    }

    private static string GradeDisplay(string stored) =>
        ClassGradeLevels.TryParse(stored, out var g) && g is >= ClassGradeLevel.Grade1 and <= ClassGradeLevel.Grade12
            ? ((int)g).ToString(System.Globalization.CultureInfo.InvariantCulture)
            : stored;

    private static string Normalize(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    private static string? Clip(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var trimmed = text.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..(max - 1)].TrimEnd() + "…";
    }
}
