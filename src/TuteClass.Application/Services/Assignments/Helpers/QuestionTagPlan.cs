using System.Text.Json;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments.Helpers;

public sealed record QuestionTagSlot(int Sequence, Guid KnowledgeNodeId, CognitiveLevel CognitiveLevel);

public static class QuestionTagPlan
{
    public const decimal ConfirmThreshold = 0.7m;

    public const string TaggingFailedMessage =
        "Chưa gắn được thẻ kiến thức cho đề này. Giáo viên có thể chọn chương, bài, kiến thức và mức độ trước khi phát hành.";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string Serialize(IReadOnlyList<QuestionTagSlot> slots) =>
        JsonSerializer.Serialize(slots, JsonOptions);

    public static IReadOnlyList<QuestionTagSlot> Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<QuestionTagSlot>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string ToDifficulty(CognitiveLevel level) => level switch
    {
        CognitiveLevel.Recognize => "easy",
        CognitiveLevel.Understand => "medium",
        CognitiveLevel.Apply => "hard",
        CognitiveLevel.ApplyHigh => "very_hard",
        _ => "medium"
    };

    public static bool TryParseLevel(string? value, out CognitiveLevel level)
    {
        level = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = value.Trim();
        if (Enum.TryParse(text, ignoreCase: true, out level) && Enum.IsDefined(level))
        {
            return true;
        }

        switch (text.ToLowerInvariant())
        {
            case "easy":
            case "nhanbiet":
            case "nhan_biet":
                level = CognitiveLevel.Recognize;
                return true;
            case "medium":
            case "thonghieu":
            case "thong_hieu":
                level = CognitiveLevel.Understand;
                return true;
            case "hard":
            case "vandung":
            case "van_dung":
                level = CognitiveLevel.Apply;
                return true;
            case "very_hard":
            case "vandungcao":
            case "van_dung_cao":
            case "apply_high":
                level = CognitiveLevel.ApplyHigh;
                return true;
            default:
                level = default;
                return false;
        }
    }
}
