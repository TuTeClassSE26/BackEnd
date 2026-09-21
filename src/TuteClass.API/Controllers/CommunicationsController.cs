using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Communication;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Communication;
using TuteClass.Application.Services.Communication.Models;
using TuteClass.Application.Services.Communication.Validators;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

/// <summary>
/// HTTP API for Communication, including class/direct chat.
/// </summary>
[Authorize(Roles = $"{RoleNames.Teacher},{RoleNames.Student}")]
[ApiController]
[Route("api/communications")]
public sealed class CommunicationsController(ICommunicationService service) : ControllerBase
{
    [HttpGet("classes/{classId:guid}/conversations")]
    [ProducesResponseType(typeof(IReadOnlyList<ChatConversationSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ChatConversationSummaryDto>>> ListConversations(
        Guid classId,
        CancellationToken cancellationToken)
    {
        return Ok(await service.ListClassConversationsAsync(classId, cancellationToken));
    }

    [HttpGet("conversations/{conversationId:guid}/messages")]
    [ProducesResponseType(typeof(ChatMessageListDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChatMessageListDto>> ListMessages(
        Guid conversationId,
        [FromQuery] long? beforeSequence,
        [FromQuery] long? afterSequence,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        return Ok(await service.ListMessagesAsync(
            new ListChatMessagesInput(conversationId, beforeSequence, afterSequence, limit),
            cancellationToken));
    }

    [HttpPost("conversations/{conversationId:guid}/messages")]
    [ProducesResponseType(typeof(ChatMessageDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ChatMessageDto>> SendMessage(
        Guid conversationId,
        [FromBody] SendChatMessageRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.SendMessageAsync(
            new SendChatMessageInput(
                conversationId,
                request.ClientMessageId,
                request.Text ?? string.Empty,
                request.AttachmentIds,
                request.ContentParts?
                    .Select(part => new ChatContentPartDto(part.Type, part.Text, part.UserId))
                    .ToList(),
                request.ReplyToMessageId),
            cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpGet("conversations/{conversationId:guid}/mention-candidates")]
    [ProducesResponseType(typeof(ChatMentionCandidateListDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChatMentionCandidateListDto>> ListMentionCandidates(
        Guid conversationId,
        [FromQuery] string? query,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        return Ok(await service.ListMentionCandidatesAsync(
            new ListChatMentionCandidatesInput(conversationId, query, limit),
            cancellationToken));
    }

    [HttpGet("conversations/{conversationId:guid}/messages/around/{messageId:guid}")]
    [ProducesResponseType(typeof(ChatMessageListDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChatMessageListDto>> ListMessagesAround(
        Guid conversationId,
        Guid messageId,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        return Ok(await service.ListMessagesAroundAsync(
            new ListChatMessagesAroundInput(conversationId, messageId, limit),
            cancellationToken));
    }

    [HttpPut("conversations/{conversationId:guid}/messages/{messageId:guid}/recall")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RecallMessage(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await service.RecallMessageAsync(new ChatMessageActionInput(conversationId, messageId), cancellationToken);
        return NoContent();
    }

    [HttpPut("conversations/{conversationId:guid}/messages/{messageId:guid}/hidden-for-me")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> HideMessageForMe(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await service.HideMessageForMeAsync(new ChatMessageActionInput(conversationId, messageId), cancellationToken);
        return NoContent();
    }

    [HttpPut("conversations/{conversationId:guid}/messages/{messageId:guid}/reaction")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetReaction(
        Guid conversationId,
        Guid messageId,
        [FromBody] SetChatReactionRequest request,
        CancellationToken cancellationToken)
    {
        await service.SetReactionAsync(
            new SetChatReactionInput(conversationId, messageId, request.EmojiCode),
            cancellationToken);
        return NoContent();
    }

    [HttpDelete("conversations/{conversationId:guid}/messages/{messageId:guid}/reaction")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ClearReaction(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await service.ClearReactionAsync(new ChatMessageActionInput(conversationId, messageId), cancellationToken);
        return NoContent();
    }

    [HttpGet("conversations/{conversationId:guid}/pins")]
    [ProducesResponseType(typeof(ChatPinnedMessageListDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChatPinnedMessageListDto>> ListPins(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        return Ok(await service.ListPinnedMessagesAsync(conversationId, cancellationToken));
    }

    [HttpPut("conversations/{conversationId:guid}/messages/{messageId:guid}/pin")]
    [ProducesResponseType(typeof(ChatPinnedMessageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ChatPinnedMessageDto>> PinMessage(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        return Ok(await service.PinMessageAsync(
            new ChatMessageActionInput(conversationId, messageId),
            cancellationToken));
    }

    [HttpDelete("conversations/{conversationId:guid}/pins/{pinId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UnpinMessage(
        Guid conversationId,
        Guid pinId,
        CancellationToken cancellationToken)
    {
        await service.UnpinMessageAsync(new ChatPinActionInput(conversationId, pinId), cancellationToken);
        return NoContent();
    }

    [HttpPost("conversations/{conversationId:guid}/attachments")]
    [RequestSizeLimit(ChatAttachmentRules.MaxMultipartBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = ChatAttachmentRules.MaxMultipartBytes)]
    [ProducesResponseType(typeof(ChatAttachmentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<ChatAttachmentDto>> UploadAttachment(
        Guid conversationId,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length <= 0)
        {
            throw new UnsupportedMediaTypeException("A file is required.");
        }

        await using var stream = file.OpenReadStream();
        var result = await service.UploadAttachmentAsync(
            new UploadChatAttachmentInput(
                conversationId,
                file.FileName,
                file.ContentType ?? string.Empty,
                stream,
                file.Length),
            cancellationToken);
        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpGet("conversations/{conversationId:guid}/attachments")]
    [ProducesResponseType(typeof(ChatAttachmentListDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChatAttachmentListDto>> ListAttachments(
        Guid conversationId,
        [FromQuery] string mediaKind,
        [FromQuery] long? beforeSequence,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        return Ok(await service.ListAttachmentsAsync(
            new ListChatAttachmentsInput(conversationId, mediaKind, beforeSequence, limit),
            cancellationToken));
    }

    [HttpGet("conversations/{conversationId:guid}/links")]
    [ProducesResponseType(typeof(ChatMessageLinkListDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChatMessageLinkListDto>> ListLinks(
        Guid conversationId,
        [FromQuery] long? beforeSequence,
        [FromQuery] int? limit,
        CancellationToken cancellationToken)
    {
        return Ok(await service.ListLinksAsync(
            new ListChatLinksInput(conversationId, beforeSequence, limit),
            cancellationToken));
    }

    [HttpGet("attachments/{attachmentId:guid}")]
    [ProducesResponseType(typeof(ChatAttachmentDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChatAttachmentDto>> GetAttachment(
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        return Ok(await service.GetAttachmentAsync(attachmentId, cancellationToken));
    }

    [HttpGet("attachments/{attachmentId:guid}/content")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status206PartialContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status416RangeNotSatisfiable)]
    public async Task<IActionResult> GetAttachmentContent(
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        long? rangeStart = null;
        long? rangeEnd = null;
        if (!string.IsNullOrWhiteSpace(Request.Headers.Range) && !TryParseRange(Request.Headers.Range!, out rangeStart, out rangeEnd))
        {
            throw new RangeNotSatisfiableException();
        }

        var content = await service.OpenAttachmentContentAsync(
            attachmentId,
            rangeStart,
            rangeEnd,
            cancellationToken);

        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.Pragma = "no-cache";
        Response.Headers.Append("X-Content-Type-Options", "nosniff");

        if (content.IsPartial)
        {
            Response.StatusCode = StatusCodes.Status206PartialContent;
            Response.Headers.ContentRange = $"bytes {content.RangeStart}-{content.RangeEnd}/{content.TotalLength}";
            Response.ContentLength = content.RangeEnd - content.RangeStart + 1;
        }
        else
        {
            Response.ContentLength = content.TotalLength;
        }

        var disposition = content.MediaKind is ChatMediaKind.Image or ChatMediaKind.Audio
            ? "inline"
            : "attachment";
        var safeName = content.FileName.Replace("\"", string.Empty, StringComparison.Ordinal);
        Response.Headers.ContentDisposition = $"{disposition}; filename=\"{safeName}\"";

        return File(content.Stream, content.ContentType);
    }

    [HttpPut("conversations/{conversationId:guid}/read-state")]
    [ProducesResponseType(typeof(ChatReadStateDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChatReadStateDto>> UpdateReadState(
        Guid conversationId,
        [FromBody] UpdateChatReadStateRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await service.UpdateReadStateAsync(
            new UpdateChatReadStateInput(conversationId, request.LastReadSequence),
            cancellationToken));
    }

    [HttpGet("unread-summary")]
    [ProducesResponseType(typeof(ChatUnreadSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ChatUnreadSummaryDto>> GetUnreadSummary(
        CancellationToken cancellationToken)
    {
        return Ok(await service.GetUnreadSummaryAsync(cancellationToken));
    }

    [HttpGet("preferences")]
    [ProducesResponseType(typeof(ChatUserPreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ChatUserPreferencesDto>> GetPreferences(
        CancellationToken cancellationToken)
    {
        return Ok(await service.GetUserPreferencesAsync(cancellationToken));
    }

    [HttpPut("preferences")]
    [ProducesResponseType(typeof(ChatUserPreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ChatUserPreferencesDto>> UpdatePreferences(
        [FromBody] UpdateChatUserPreferencesRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await service.UpdateUserPreferencesAsync(
            new UpdateChatUserPreferencesInput(request.SoundEnabled, request.DoNotDisturb),
            cancellationToken));
    }

    private static bool TryParseRange(string header, out long? start, out long? end)
    {
        start = null;
        end = null;
        if (!header.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var spec = header["bytes=".Length..].Trim();
        if (spec.Contains(',', StringComparison.Ordinal) || spec.Contains(" ", StringComparison.Ordinal))
        {
            return false;
        }

        var parts = spec.Split('-', 2);
        if (parts.Length != 2)
        {
            return false;
        }

        if (parts[0].Length > 0)
        {
            if (!long.TryParse(parts[0], out var parsedStart) || parsedStart < 0)
            {
                return false;
            }

            start = parsedStart;
        }

        if (parts[1].Length > 0)
        {
            if (!long.TryParse(parts[1], out var parsedEnd) || parsedEnd < 0)
            {
                return false;
            }

            end = parsedEnd;
        }

        return start.HasValue;
    }
}
