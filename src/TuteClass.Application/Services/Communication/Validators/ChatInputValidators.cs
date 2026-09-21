using FluentValidation;
using TuteClass.Application.Services.Communication.Helpers;
using TuteClass.Application.Services.Communication.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Communication.Validators;

public sealed class ListChatMessagesInputValidator : AbstractValidator<ListChatMessagesInput>
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 100;

    public ListChatMessagesInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.Limit)
            .GreaterThan(0)
            .When(x => x.Limit.HasValue)
            .WithMessage("Limit must be greater than 0.");
        RuleFor(x => x.Limit)
            .LessThanOrEqualTo(MaxLimit)
            .When(x => x.Limit.HasValue)
            .WithMessage($"Limit must be {MaxLimit} or fewer.");
        RuleFor(x => x.BeforeSequence)
            .GreaterThan(0)
            .When(x => x.BeforeSequence.HasValue);
        RuleFor(x => x.AfterSequence)
            .GreaterThanOrEqualTo(0)
            .When(x => x.AfterSequence.HasValue);
        RuleFor(x => x)
            .Must(x => !(x.BeforeSequence.HasValue && x.AfterSequence.HasValue))
            .WithMessage("Use either beforeSequence or afterSequence, not both.");
    }
}

public sealed class ListChatAttachmentsInputValidator : AbstractValidator<ListChatAttachmentsInput>
{
    public const int DefaultLimit = 40;
    public const int MaxLimit = 100;
    public const string ImageKind = "Image";
    public const string FileKind = "File";

    public ListChatAttachmentsInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.MediaKind)
            .Must(kind => IsSupportedKind(kind))
            .WithMessage("mediaKind must be Image or File.");
        RuleFor(x => x.Limit)
            .GreaterThan(0)
            .When(x => x.Limit.HasValue)
            .WithMessage("Limit must be greater than 0.");
        RuleFor(x => x.Limit)
            .LessThanOrEqualTo(MaxLimit)
            .When(x => x.Limit.HasValue)
            .WithMessage($"Limit must be {MaxLimit} or fewer.");
        RuleFor(x => x.BeforeSequence)
            .GreaterThan(0)
            .When(x => x.BeforeSequence.HasValue);
    }

    public static bool IsSupportedKind(string? kind)
        => string.Equals(kind, ImageKind, StringComparison.OrdinalIgnoreCase)
            || string.Equals(kind, FileKind, StringComparison.OrdinalIgnoreCase);
}

public sealed class ListChatLinksInputValidator : AbstractValidator<ListChatLinksInput>
{
    public const int DefaultLimit = 40;
    public const int MaxLimit = 100;
    public const int BackfillBatch = 50;

    public ListChatLinksInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.Limit)
            .GreaterThan(0)
            .When(x => x.Limit.HasValue)
            .WithMessage("Limit must be greater than 0.");
        RuleFor(x => x.Limit)
            .LessThanOrEqualTo(MaxLimit)
            .When(x => x.Limit.HasValue)
            .WithMessage($"Limit must be {MaxLimit} or fewer.");
        RuleFor(x => x.BeforeSequence)
            .GreaterThan(0)
            .When(x => x.BeforeSequence.HasValue);
    }
}

public sealed class SendChatMessageInputValidator : AbstractValidator<SendChatMessageInput>
{
    public const int MaxTextLength = 4000;
    public const int MaxPartCount = 100;
    public const int MaxMentions = 10;

    public SendChatMessageInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.ClientMessageId).NotEmpty();
        RuleFor(x => x.Text)
            .MaximumLength(MaxTextLength)
            .WithMessage($"Message text must be {MaxTextLength} characters or fewer.");
        RuleFor(x => x.AttachmentIds)
            .Must(ids => ids is null || ids.Count <= ChatAttachmentRules.MaxAttachmentsPerMessage)
            .WithMessage($"A message can include at most {ChatAttachmentRules.MaxAttachmentsPerMessage} files.");
        RuleFor(x => x.AttachmentIds)
            .Must(ids => ids is null || ids.Distinct().Count() == ids.Count)
            .WithMessage("Duplicate attachments are not allowed.");
        RuleFor(x => x.ContentParts)
            .Must(parts => parts is null || parts.Count <= MaxPartCount)
            .WithMessage($"A message can include at most {MaxPartCount} parts.");
        RuleFor(x => x.ContentParts)
            .Must(parts => parts is null
                || parts.Count(part => string.Equals(part.Type, ChatContentParts.MentionType, StringComparison.OrdinalIgnoreCase)
                    && part.UserId.HasValue) <= MaxMentions)
            .WithMessage($"A message can mention at most {MaxMentions} people.");
        RuleFor(x => x.ContentParts)
            .Must(parts => parts is null
                || parts.Count(part => string.Equals(part.Type, ChatContentParts.MentionAllType, StringComparison.OrdinalIgnoreCase)) <= 1)
            .WithMessage("A message can mention everyone at most once.");
        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.Text)
                || (x.AttachmentIds is { Count: > 0 })
                || (x.ContentParts is { Count: > 0 }))
            .WithMessage("Message text or attachments are required.");
    }
}

public sealed class ListChatMessagesAroundInputValidator : AbstractValidator<ListChatMessagesAroundInput>
{
    public ListChatMessagesAroundInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.MessageId).NotEmpty();
        RuleFor(x => x.Limit)
            .GreaterThan(0)
            .When(x => x.Limit.HasValue)
            .WithMessage("Limit must be greater than 0.");
        RuleFor(x => x.Limit)
            .LessThanOrEqualTo(ListChatMessagesInputValidator.MaxLimit)
            .When(x => x.Limit.HasValue)
            .WithMessage($"Limit must be {ListChatMessagesInputValidator.MaxLimit} or fewer.");
    }
}

public sealed class ListChatMentionCandidatesInputValidator : AbstractValidator<ListChatMentionCandidatesInput>
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 50;

    public ListChatMentionCandidatesInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.Query).MaximumLength(100);
        RuleFor(x => x.Limit)
            .GreaterThan(0)
            .When(x => x.Limit.HasValue)
            .WithMessage("Limit must be greater than 0.");
        RuleFor(x => x.Limit)
            .LessThanOrEqualTo(MaxLimit)
            .When(x => x.Limit.HasValue)
            .WithMessage($"Limit must be {MaxLimit} or fewer.");
    }
}

public sealed class ChatMessageActionInputValidator : AbstractValidator<ChatMessageActionInput>
{
    public ChatMessageActionInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.MessageId).NotEmpty();
    }
}

public sealed class SetChatReactionInputValidator : AbstractValidator<SetChatReactionInput>
{
    public SetChatReactionInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.MessageId).NotEmpty();
        RuleFor(x => x.EmojiCode)
            .NotEmpty()
            .Must(ChatReactionCodes.IsAllowed)
            .WithMessage("This reaction is not supported.");
    }
}

public sealed class ChatPinActionInputValidator : AbstractValidator<ChatPinActionInput>
{
    public ChatPinActionInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.PinId).NotEmpty();
    }
}

public sealed class UpdateChatReadStateInputValidator : AbstractValidator<UpdateChatReadStateInput>
{
    public UpdateChatReadStateInputValidator()
    {
        RuleFor(x => x.ConversationId).NotEmpty();
        RuleFor(x => x.LastReadSequence).GreaterThanOrEqualTo(0);
    }
}
