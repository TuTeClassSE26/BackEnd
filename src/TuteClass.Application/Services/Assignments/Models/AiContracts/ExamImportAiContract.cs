using System.Text.Json;
using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

public static class ExamImportAiContract
{
    public const int SchemaVersion = 1;
    public const string JobType = "ai.exam.import";

    public const string RequestedRoutingKey = "exam.import.requested.v1";
    public const string ProgressRoutingKey = "exam.import.progressed.v1";
    public const string CompletedRoutingKey = "exam.import.completed.v1";
    public const string FailedRoutingKey = "exam.import.failed.v1";
    public const string EventBindingPattern = "exam.import.*.v1";

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = false
    };

    public static string Serialize(ExamImportAiCommand command)
        => JsonSerializer.Serialize(command, JsonOptions);
}
