using System.Text.Json;
using System.Text.Json.Nodes;
using TuteClass.Application.Common.Exceptions;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static class EssayRubricInput
{
    public sealed record Payload(string? Rubric, object? ReferenceMethod);

    public static Payload Build(string? json, Guid assignmentId, Guid questionId)
    {
        if (string.IsNullOrWhiteSpace(json)) return new(null, null);
        try
        {
            var root = JsonNode.Parse(json) as JsonObject
                ?? throw new JsonException("Rubric must be an object.");
            // The containing database entities own scope; imported JSON may retain source IDs.
            foreach (var key in root.Select(p => p.Key).Where(k =>
                         string.Equals(k, "assignmentId", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(k, "questionId", StringComparison.OrdinalIgnoreCase) ||
                         k is "assignment_id" or "question_id").ToList())
                root.Remove(key);
            root["assignmentId"] = assignmentId.ToString();
            root["questionId"] = questionId.ToString();

            var checkpoints = Find(root, "checkpoints") as JsonArray;
            if (checkpoints is { Count: > 0 }) return new(root.ToJsonString(), root.DeepClone());
            var steps = Find(root, "steps") as JsonArray;
            // Rubrics that keep their steps only inside methods (imported/AI shapes) grade by the primary method.
            if (steps is null or { Count: 0 } && checkpoints is null or { Count: 0 } && PrimaryMethod(root) is { } primary)
            {
                if (Find(primary, "checkpoints") is JsonArray { Count: > 0 } methodCheckpoints)
                    return new(root.ToJsonString(), new JsonObject { ["checkpoints"] = methodCheckpoints.DeepClone() });
                steps = Find(primary, "steps") as JsonArray;
            }
            // Blank skeleton saved by the editor (steps/checkpoints present but empty) means
            // "no rubric yet", same as null, so AI grading proceeds without a reference method.
            if (steps is { Count: 0 } && checkpoints is null or { Count: 0 }) return new(null, null);
            if (steps is not { Count: > 0 }) throw new JsonException("Rubric has no grading steps.");
            var reference = new JsonObject { ["checkpoints"] = MapSteps(steps) };
            return new(root.ToJsonString(), reference);
        }
        catch (JsonException)
        {
            throw new ServiceUnavailableException("Rubric lưu trữ không hợp lệ; không thể chấm bằng barem thay thế.");
        }
    }

    private static JsonNode? Find(JsonObject obj, string name) =>
        obj.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value;

    private static JsonObject? PrimaryMethod(JsonObject root)
    {
        if (Find(root, "methods") is not JsonArray methods) return null;
        var withSteps = methods.OfType<JsonObject>()
            .Where(m => Find(m, "steps") is JsonArray { Count: > 0 } || Find(m, "checkpoints") is JsonArray { Count: > 0 })
            .ToList();
        return withSteps.FirstOrDefault(m =>
                   (Find(m, "isPrimary") ?? Find(m, "is_primary")) is JsonValue v
                   && v.TryGetValue<bool>(out var isPrimary) && isPrimary)
               ?? withSteps.FirstOrDefault();
    }

    private static JsonArray MapSteps(JsonArray steps)
    {
        var result = new JsonArray();
        foreach (var node in steps)
        {
            var step = node as JsonObject ?? throw new JsonException("Invalid rubric step.");
            var description = Find(step, "description");
            result.Add(new JsonObject
            {
                ["step_order"] = Find(step, "stepNumber")?.DeepClone(),
                ["name"] = description?.DeepClone(),
                ["expected_outcome"] = (Find(step, "solutionKey") ?? description)?.DeepClone(),
                ["max_score"] = Find(step, "maxScore")?.DeepClone(),
                ["criteria"] = (Find(step, "criteria") ?? description)?.DeepClone()
            });
        }
        return result;
    }
}
