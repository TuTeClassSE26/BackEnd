using System.Text.Json;
using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

public static class OfficialRubricIngestAiContract
{
    public const int SchemaVersion = 1;
    public const string EventType = "OfficialRubricIngestRequested";

    public static readonly JsonSerializerOptions JsonOptions = ExamImportAiContract.JsonOptions;

    public static string Serialize(OfficialRubricIngestCommand command)
        => JsonSerializer.Serialize(command, JsonOptions);

    public static OfficialRubricIngestCommand? Deserialize(string payload)
        => JsonSerializer.Deserialize<OfficialRubricIngestCommand>(payload, JsonOptions);
}

public sealed record OfficialRubricIngestCommand(
    [property: JsonPropertyName("schemaVersion")] int SchemaVersion,
    [property: JsonPropertyName("messageId")] Guid MessageId,
    [property: JsonPropertyName("assignmentId")] Guid AssignmentId,
    [property: JsonPropertyName("questionId")] string QuestionId,
    [property: JsonPropertyName("rawProblem")] string RawProblem,
    [property: JsonPropertyName("isOfficial")] bool IsOfficial,
    [property: JsonPropertyName("officialSolution")] string OfficialSolution,
    [property: JsonPropertyName("subject")] string? Subject,
    [property: JsonPropertyName("grade")] int? Grade,
    [property: JsonPropertyName("topic")] string Topic,
    [property: JsonPropertyName("rubric")] JsonElement Rubric,
    [property: JsonPropertyName("ownerTeacherId")] string? OwnerTeacherId = null);
