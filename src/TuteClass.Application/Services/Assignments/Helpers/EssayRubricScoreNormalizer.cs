using System.Text.Json;
using System.Text.Json.Nodes;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static class EssayRubricScoreNormalizer
{
    public static string? AlignToQuestionScore(string? rubric, decimal questionScore)
    {
        if (string.IsNullOrWhiteSpace(rubric) || questionScore <= 0) return rubric;
        JsonNode? node;
        try { node = JsonNode.Parse(rubric); }
        catch (JsonException) { return rubric; }
        if (node is not JsonObject root) return rubric;

        var found = false;
        if (root["methods"] is JsonArray methods)
        {
            foreach (var method in methods.OfType<JsonObject>())
                found |= AlignSteps(method["checkpoints"] as JsonArray ?? method["steps"] as JsonArray, questionScore);
        }
        found |= AlignSteps(root["checkpoints"] as JsonArray ?? root["steps"] as JsonArray, questionScore);
        if (!found) return rubric;
        if (root.ContainsKey("totalScore")) root["totalScore"] = questionScore;
        if (root.ContainsKey("total_score")) root["total_score"] = questionScore;
        return root.ToJsonString();
    }

    private static bool AlignSteps(JsonArray? steps, decimal target)
    {
        if (steps is null) return false;
        var entries = steps.OfType<JsonObject>().ToList();
        if (entries.Count == 0) return false;
        var weights = entries.Select(step => ReadScore(step, "maxScore", "max_score", "score")).ToArray();
        if (weights.Sum() <= 0)
            weights = entries.Select(step => ReadScore(step, "relativeWeight", "relative_weight")).ToArray();
        if (weights.Sum() <= 0) weights = Enumerable.Repeat(1m, entries.Count).ToArray();

        var totalWeight = weights.Sum();
        var totalCents = (int)Math.Round(target * 100, 0, MidpointRounding.AwayFromZero);
        var exactCents = weights.Select(weight => totalCents * weight / totalWeight).ToArray();
        var cents = exactCents.Select(value => (int)decimal.Floor(value)).ToArray();
        var remaining = totalCents - cents.Sum();
        foreach (var index in Enumerable.Range(0, cents.Length)
                     .OrderByDescending(i => exactCents[i] - decimal.Floor(exactCents[i]))
                     .ThenBy(i => i).Take(remaining))
            cents[index]++;
        for (var i = 0; i < entries.Count; i++)
        {
            var score = cents[i] / 100m;
            var key = entries[i].ContainsKey("max_score") && !entries[i].ContainsKey("maxScore")
                ? "max_score" : "maxScore";
            entries[i][key] = score;
            if (entries[i].ContainsKey("max_score") && key != "max_score") entries[i]["max_score"] = score;
        }
        return true;
    }

    private static decimal ReadScore(JsonObject step, params string[] keys)
    {
        foreach (var key in keys)
            if (step[key] is JsonValue value && decimal.TryParse(value.ToString(), out var score) && score > 0)
                return score;
        return 0;
    }
}
