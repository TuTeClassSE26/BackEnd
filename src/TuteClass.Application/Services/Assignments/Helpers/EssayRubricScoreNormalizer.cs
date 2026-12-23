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

    public static decimal[] AllocateScores(IReadOnlyList<decimal> weights, decimal target)
    {
        if (weights.Count == 0) return [];
        if (target <= 0) return new decimal[weights.Count];

        var positiveIndices = Enumerable.Range(0, weights.Count).Where(i => weights[i] > 0).ToArray();
        decimal[] activeWeights;
        if (positiveIndices.Length == 0)
        {
            positiveIndices = Enumerable.Range(0, weights.Count).ToArray();
            activeWeights = Enumerable.Repeat(1m, weights.Count).ToArray();
        }
        else
        {
            activeWeights = positiveIndices.Select(i => weights[i]).ToArray();
        }

        var activeCount = activeWeights.Length;
        var totalWeight = activeWeights.Sum();

        // Preserve exact 2-decimal proportional splits (e.g. 2:5:3 on 1.0 -> 0.2, 0.5, 0.3)
        // without distorting them onto a coarser grid.
        var rawScores = activeWeights.Select(w => target * w / totalWeight).ToArray();
        if (rawScores.All(v => Math.Abs(v * 100m - Math.Round(v * 100m, 0, MidpointRounding.AwayFromZero)) <= 0.0001m))
        {
            var exact = rawScores.Select(v => Math.Round(v, 2, MidpointRounding.AwayFromZero)).ToArray();
            if (Math.Abs(exact.Sum() - target) <= 0.0001m)
            {
                var exactResult = new decimal[weights.Count];
                for (var i = 0; i < activeCount; i++) exactResult[positiveIndices[i]] = exact[i];
                return exactResult;
            }
        }

        var unit = PickUnit(target, activeCount);
        var totalUnits = (int)Math.Round(target / unit, 0, MidpointRounding.AwayFromZero);
        if (totalUnits <= 0) return new decimal[weights.Count];

        var exactUnits = activeWeights.Select(w => totalUnits * w / totalWeight).ToArray();
        var allocated = exactUnits.Select(v => (int)decimal.Floor(v)).ToArray();
        var remaining = totalUnits - allocated.Sum();
        foreach (var index in Enumerable.Range(0, activeCount)
                     .OrderByDescending(i => exactUnits[i] - decimal.Floor(exactUnits[i]))
                     .ThenByDescending(i => activeWeights[i])
                     .ThenBy(i => i).Take(remaining))
            allocated[index]++;

        if (totalUnits >= activeCount)
        {
            for (var i = 0; i < activeCount; i++)
            {
                if (allocated[i] != 0) continue;
                var donor = Enumerable.Range(0, activeCount)
                    .OrderByDescending(idx => allocated[idx])
                    .ThenBy(idx => idx)
                    .First();
                if (allocated[donor] > 1)
                {
                    allocated[donor]--;
                    allocated[i]++;
                }
            }
        }

        var activeScores = allocated.Select(u => Math.Round(u * unit, 2, MidpointRounding.AwayFromZero)).ToArray();
        var diff = Math.Round(target - activeScores.Sum(), 2, MidpointRounding.AwayFromZero);
        if (Math.Abs(diff) > 0.0001m)
        {
            var adjustIndex = activeScores[^1] + diff >= 0m
                ? activeCount - 1
                : Enumerable.Range(0, activeCount).OrderByDescending(i => activeScores[i]).First();
            activeScores[adjustIndex] = Math.Round(Math.Max(0m, activeScores[adjustIndex] + diff), 2, MidpointRounding.AwayFromZero);
        }

        var result = new decimal[weights.Count];
        for (var i = 0; i < activeCount; i++) result[positiveIndices[i]] = activeScores[i];
        return result;
    }

    private static decimal PickUnit(decimal target, int stepCount)
    {
        foreach (var unit in new[] { 0.25m, 0.1m })
        {
            var units = target / unit;
            var rounded = Math.Round(units, 0, MidpointRounding.AwayFromZero);
            if (Math.Abs(units - rounded) <= 0.0001m && rounded >= stepCount)
                return unit;
        }
        return 0.01m;
    }

    private static bool AlignSteps(JsonArray? steps, decimal target)
    {
        if (steps is null) return false;
        var entries = steps.OfType<JsonObject>().ToList();
        if (entries.Count == 0) return false;
        var existingScores = entries.Select(step => ReadScore(step, "maxScore", "max_score", "score")).ToArray();
        decimal[] allocatedScores;
        if (existingScores.Sum() > 0)
        {
            var totalWeight = existingScores.Sum();
            var totalCents = (int)Math.Round(target * 100, 0, MidpointRounding.AwayFromZero);
            var exactCents = existingScores.Select(weight => totalCents * weight / totalWeight).ToArray();
            var cents = exactCents.Select(value => (int)decimal.Floor(value)).ToArray();
            var remaining = totalCents - cents.Sum();
            foreach (var index in Enumerable.Range(0, cents.Length)
                         .OrderByDescending(i => exactCents[i] - decimal.Floor(exactCents[i]))
                         .ThenBy(i => i).Take(remaining))
                cents[index]++;
            allocatedScores = cents.Select(c => c / 100m).ToArray();
        }
        else
        {
            var weights = entries.Select(step => ReadScore(step, "relativeWeight", "relative_weight")).ToArray();
            if (weights.Sum() <= 0) weights = Enumerable.Repeat(1m, entries.Count).ToArray();
            allocatedScores = AllocateScores(weights, target);
        }

        for (var i = 0; i < entries.Count; i++)
        {
            var score = allocatedScores[i];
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
