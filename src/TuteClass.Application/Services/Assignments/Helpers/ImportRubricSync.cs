using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Decides which rubric a linked draft/published question should hold when an import review is synced.
/// The review editor autosaves rubrics into <see cref="ExamImportQuestionCorrection"/>, while the assignment
/// question may also be saved directly (rubric API, restored editor). The most recent rubric edit wins,
/// so edits made after the first sync are not lost and a newer direct save is not overwritten.
/// </summary>
public static class ImportRubricSync
{
    public static bool ShouldReplaceRubric(AssignmentQuestion existing, ExamImportQuestionCorrection? correction, string? incomingRubric)
    {
        ArgumentNullException.ThrowIfNull(existing);
        if (string.IsNullOrWhiteSpace(incomingRubric)) return false;
        if (string.IsNullOrWhiteSpace(existing.Rubric)) return true;
        if (string.Equals(existing.Rubric, incomingRubric, StringComparison.Ordinal)) return false;
        // Without a correction the incoming rubric is the generated original, never newer than what exists.
        if (correction is null || string.IsNullOrWhiteSpace(correction.Rubric)) return false;

        // Every rubric edit (editor change, rubric API save, AI generation) stamps the rubric's own updatedAt.
        // The row timestamps are not reliable for this: any autosave of the question (content, tags...) bumps
        // the correction row, which used to let a stale or blank rubric overwrite a barem saved later.
        var incomingAt = RubricUpdatedAt(incomingRubric);
        var existingAt = RubricUpdatedAt(existing.Rubric);
        // Equal stamps mean both copies come from the same edit; let the row timestamps decide as before.
        if (incomingAt is not null && existingAt is not null && incomingAt != existingAt) return incomingAt > existingAt;

        var correctionAt = correction.UpdatedAt ?? correction.CreatedAt;
        var questionAt = existing.UpdatedAt ?? existing.CreatedAt;
        return correctionAt > questionAt;
    }

    /// <summary>Marks a rubric the server itself rewrote (e.g. rescaled to a new score) as a new edit.</summary>
    public static string? Touch(string? rubric, DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(rubric)) return rubric;
        try
        {
            if (JsonNode.Parse(rubric) is not JsonObject root) return rubric;
            foreach (var key in root.Select(p => p.Key)
                         .Where(k => string.Equals(k, "updatedAt", StringComparison.OrdinalIgnoreCase) || k == "updated_at")
                         .ToList())
                root.Remove(key);
            root["updatedAt"] = utcNow.ToString("O", CultureInfo.InvariantCulture);
            return root.ToJsonString();
        }
        catch (JsonException)
        {
            return rubric;
        }
    }

    private static DateTimeOffset? RubricUpdatedAt(string rubric)
    {
        try
        {
            using var document = JsonDocument.Parse(rubric);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!string.Equals(property.Name, "updatedAt", StringComparison.OrdinalIgnoreCase)
                    && property.Name != "updated_at") continue;
                return property.Value.ValueKind == JsonValueKind.String
                    && DateTimeOffset.TryParse(property.Value.GetString(), CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal, out var at)
                    ? at
                    : null;
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }
}
