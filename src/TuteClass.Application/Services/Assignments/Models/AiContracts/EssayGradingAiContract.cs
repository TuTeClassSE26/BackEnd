using System.Text.Json;
using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

public static class EssayGradingAiContract
{
    public const int SchemaVersion = 1;
    public const string JobType = "ai.essay.grading";

    public const string RequestedRoutingKey = "essay.grading.requested.v1";
    public const string ProgressRoutingKey = "essay.grading.progressed.v1";
    public const string CompletedRoutingKey = "essay.grading.completed.v1";
    public const string FailedRoutingKey = "essay.grading.failed.v1";
    public const string EventBindingPattern = "essay.grading.*.v1";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };

    public static string Serialize<T>(T obj)
        => JsonSerializer.Serialize(obj, JsonOptions);

    public static T? Deserialize<T>(string json)
        => JsonSerializer.Deserialize<T>(json, JsonOptions);
}
