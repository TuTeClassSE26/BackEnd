using System.Text.Json;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Communication.Models;
using TuteClass.Application.Services.Communication.Validators;

namespace TuteClass.Application.Services.Communication.Helpers;

public static class ChatContentParts
{
    public const string TextType = "text";
    public const string MentionType = "mention";
    public const string MentionAllType = "mentionAll";
    public const string MentionAllDisplayName = "Tất cả";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<ChatContentPartDto> Normalize(
        IReadOnlyList<ChatContentPartDto>? parts,
        string? fallbackText)
    {
        if (parts is { Count: > 0 })
        {
            if (parts.Count > SendChatMessageInputValidator.MaxPartCount)
            {
                throw new ValidationException(
                [
                    new FluentValidation.Results.ValidationFailure(
                        nameof(SendChatMessageInput.ContentParts),
                        $"A message can include at most {SendChatMessageInputValidator.MaxPartCount} parts.")
                ]);
            }

            var normalized = new List<ChatContentPartDto>(parts.Count);
            var hasMentionAll = false;
            foreach (var part in parts)
            {
                if (string.Equals(part.Type, MentionAllType, StringComparison.OrdinalIgnoreCase))
                {
                    if (hasMentionAll)
                    {
                        throw new ValidationException(
                        [
                            new FluentValidation.Results.ValidationFailure(
                                nameof(SendChatMessageInput.ContentParts),
                                "A message can mention everyone at most once.")
                        ]);
                    }

                    hasMentionAll = true;
                    normalized.Add(new ChatContentPartDto(MentionAllType));
                    continue;
                }

                if (string.Equals(part.Type, MentionType, StringComparison.OrdinalIgnoreCase))
                {
                    if (part.UserId is not Guid mentionUserId || mentionUserId == Guid.Empty)
                    {
                        throw new ValidationException(
                        [
                            new FluentValidation.Results.ValidationFailure(
                                nameof(SendChatMessageInput.ContentParts),
                                "Mention parts must include a user id.")
                        ]);
                    }

                    normalized.Add(new ChatContentPartDto(MentionType, null, part.UserId));
                    continue;
                }

                if (!string.Equals(part.Type, TextType, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ValidationException(
                    [
                        new FluentValidation.Results.ValidationFailure(
                            nameof(SendChatMessageInput.ContentParts),
                            "Only text, mention, and mentionAll parts are supported.")
                    ]);
                }

                var text = part.Text ?? string.Empty;
                if (text.Length == 0)
                {
                    continue;
                }

                normalized.Add(new ChatContentPartDto(TextType, text, null));
            }

            return normalized;
        }

        var fallback = string.IsNullOrWhiteSpace(fallbackText) ? null : fallbackText.Trim();
        return fallback is null
            ? []
            : [new ChatContentPartDto(TextType, fallback, null)];
    }

    public static string? RenderPlainText(
        IReadOnlyList<ChatContentPartDto> parts,
        IReadOnlyDictionary<Guid, (string FullName, string RoleName)> directory)
    {
        if (parts.Count == 0)
        {
            return null;
        }

        var builder = new System.Text.StringBuilder();
        foreach (var part in parts)
        {
            if (string.Equals(part.Type, MentionAllType, StringComparison.Ordinal))
            {
                builder.Append('@');
                builder.Append(MentionAllDisplayName);
                continue;
            }

            if (string.Equals(part.Type, MentionType, StringComparison.Ordinal)
                && part.UserId is Guid userId)
            {
                var name = directory.TryGetValue(userId, out var info) && !string.IsNullOrWhiteSpace(info.FullName)
                    ? info.FullName
                    : "thành viên";
                builder.Append('@');
                builder.Append(name);
                continue;
            }

            builder.Append(part.Text);
        }

        var rendered = builder.ToString();
        return string.IsNullOrWhiteSpace(rendered) ? null : rendered;
    }

    public static bool HasMentionAll(IReadOnlyList<ChatContentPartDto> parts)
        => parts.Any(part => string.Equals(part.Type, MentionAllType, StringComparison.Ordinal));

    public static IReadOnlyList<Guid> MentionUserIds(IReadOnlyList<ChatContentPartDto> parts)
        => parts
            .Where(part => string.Equals(part.Type, MentionType, StringComparison.Ordinal) && part.UserId is Guid)
            .Select(part => part.UserId!.Value)
            .Distinct()
            .ToList();

    public static string? Serialize(IReadOnlyList<ChatContentPartDto> parts)
        => parts.Count == 0 ? null : JsonSerializer.Serialize(parts, JsonOptions);

    public static IReadOnlyList<ChatContentPartDto> Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        return JsonSerializer.Deserialize<List<ChatContentPartDto>>(json, JsonOptions) ?? [];
    }
}
