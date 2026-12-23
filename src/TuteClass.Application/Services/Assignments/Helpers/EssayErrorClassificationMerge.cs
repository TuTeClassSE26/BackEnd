using System.Text.Json;
using System.Text.Json.Nodes;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Merges teacher error intents into persisted AiFeedbackJson by errorId.
/// Backend owns verificationStatus (K1); missing client errorIds are kept (K2).
/// </summary>
public static class EssayErrorClassificationMerge
{
    public const string AiDetected = "AI_DETECTED";
    public const string TeacherVerified = "TEACHER_VERIFIED";
    public const string TeacherCorrected = "TEACHER_CORRECTED";
    public const string Rejected = "REJECTED";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Apply teacher patches from <paramref name="clientAiFeedbackJson"/> onto
    /// <paramref name="persistedAiFeedbackJson"/>. Returns persisted unchanged when client is empty.
    /// </summary>
    public static string? Merge(string? persistedAiFeedbackJson, string? clientAiFeedbackJson)
    {
        if (string.IsNullOrWhiteSpace(clientAiFeedbackJson))
            return persistedAiFeedbackJson;

        if (string.IsNullOrWhiteSpace(persistedAiFeedbackJson))
            return persistedAiFeedbackJson;

        JsonObject? persistedRoot;
        JsonObject? clientRoot;
        try
        {
            persistedRoot = JsonNode.Parse(persistedAiFeedbackJson) as JsonObject;
            clientRoot = JsonNode.Parse(clientAiFeedbackJson) as JsonObject;
        }
        catch (JsonException)
        {
            return persistedAiFeedbackJson;
        }

        if (persistedRoot is null || clientRoot is null)
            return persistedAiFeedbackJson;

        var clientById = IndexClientErrors(clientRoot);
        var changed = false;

        foreach (var steps in EssayErrorJsonPaths.EnumerateStepArrays(persistedRoot))
        {
            foreach (var stepNode in steps)
            {
                if (stepNode is not JsonObject step)
                    continue;
                var errors = step["errors"] as JsonArray ?? step["Errors"] as JsonArray;
                if (errors is null)
                    continue;

                foreach (var errorNode in errors)
                {
                    if (errorNode is not JsonObject error)
                        continue;
                    var errorId = EssayErrorJsonPaths.ReadString(error, "errorId", "ErrorId", "error_id");
                    if (string.IsNullOrWhiteSpace(errorId) || !clientById.TryGetValue(errorId, out var patch))
                        continue;

                    if (ApplyPatch(error, patch))
                        changed = true;
                }

                if (RefreshTeacherVerified(step))
                    changed = true;
            }
        }

        return changed ? persistedRoot.ToJsonString(JsonOptions) : persistedAiFeedbackJson;
    }

    /// <summary>Set step teacherVerified when any error is TEACHER_VERIFIED/CORRECTED (legacy K3).</summary>
    public static string? RefreshLegacyTeacherVerifiedFlags(string? aiFeedbackJson)
    {
        if (string.IsNullOrWhiteSpace(aiFeedbackJson))
            return aiFeedbackJson;

        JsonObject? root;
        try
        {
            root = JsonNode.Parse(aiFeedbackJson) as JsonObject;
        }
        catch (JsonException)
        {
            return aiFeedbackJson;
        }

        if (root is null)
            return aiFeedbackJson;

        var changed = false;
        foreach (var steps in EssayErrorJsonPaths.EnumerateStepArrays(root))
        {
            foreach (var stepNode in steps)
            {
                if (stepNode is not JsonObject step)
                    continue;
                if (RefreshTeacherVerified(step))
                    changed = true;
            }
        }

        return changed ? root.ToJsonString(JsonOptions) : aiFeedbackJson;
    }

    private static bool ApplyPatch(JsonObject persisted, JsonObject patch)
    {
        var changed = false;
        // Never trust client verificationStatus — derive from action / field deltas.
        var action = (EssayErrorJsonPaths.ReadString(patch, "teacherAction", "TeacherAction", "teacher_action")
            ?? string.Empty).Trim().ToUpperInvariant();

        var persistedCode = EssayErrorJsonPaths.ReadString(persisted, "errorCode", "ErrorCode", "error_code") ?? string.Empty;
        var persistedCategory = EssayErrorJsonPaths.ReadString(persisted, "category", "Category") ?? string.Empty;
        var patchCode = EssayErrorJsonPaths.ReadString(patch, "errorCode", "ErrorCode", "error_code");
        var patchCategory = EssayErrorJsonPaths.ReadString(patch, "category", "Category");
        var patchNote = EssayErrorJsonPaths.ReadString(patch, "teacherNote", "TeacherNote", "teacher_note");

        if (action is "REJECT" or "REJECTED")
        {
            SetStatus(persisted, Rejected);
            if (patchNote is not null)
            {
                persisted["teacherNote"] = patchNote;
                changed = true;
            }
            return true;
        }

        var codeChanged = !string.IsNullOrWhiteSpace(patchCode)
            && !string.Equals(patchCode.Trim(), persistedCode, StringComparison.OrdinalIgnoreCase);
        var categoryHint = !string.IsNullOrWhiteSpace(patchCategory) ? patchCategory : persistedCategory;

        if (codeChanged || action is "CORRECT" or "CORRECTED" or "TEACHER_CORRECTED")
        {
            var nextCode = codeChanged ? patchCode!.Trim() : persistedCode;
            if (!MathErrorTaxonomy.TryResolveCategory(nextCode, categoryHint, out var category)
                && !MathErrorTaxonomy.TryResolveCategory(nextCode, null, out category))
            {
                // Invalid whitelist — ignore classification change, still allow note.
            }
            else
            {
                persisted["errorCode"] = nextCode;
                persisted["category"] = category;
                if (persisted.ContainsKey("ErrorCode")) persisted["ErrorCode"] = nextCode;
                if (persisted.ContainsKey("Category")) persisted["Category"] = category;
                SetStatus(persisted, TeacherCorrected);
                changed = true;
            }
        }

        if (patchNote is not null
            && !string.Equals(patchNote, EssayErrorJsonPaths.ReadString(persisted, "teacherNote", "TeacherNote"), StringComparison.Ordinal))
        {
            persisted["teacherNote"] = patchNote;
            changed = true;
        }

        // Strip any client-forged verificationStatus by restoring derived/persisted value only via SetStatus paths.
        // If client sent TEACHER_VERIFIED without action/flag, leave prior status untouched (do not upgrade).
        var forged = EssayErrorJsonPaths.ReadString(patch, "verificationStatus", "VerificationStatus");
        if (!string.IsNullOrWhiteSpace(forged)
            && string.Equals(forged, TeacherVerified, StringComparison.OrdinalIgnoreCase)
            && action is not ("VERIFY" or "VERIFIED" or "TEACHER_VERIFIED"))
        {
            // Explicitly ignore forged verify — no status change from this alone.
        }

        return changed;
    }

    private static void SetStatus(JsonObject error, string status)
    {
        error["verificationStatus"] = status;
        if (error.ContainsKey("VerificationStatus"))
            error["VerificationStatus"] = status;
    }

    private static bool RefreshTeacherVerified(JsonObject step)
    {
        var errors = step["errors"] as JsonArray ?? step["Errors"] as JsonArray;
        var hasVerified = false;
        if (errors is not null)
        {
            foreach (var node in errors)
            {
                if (node is not JsonObject error)
                    continue;
                var status = EssayErrorJsonPaths.ReadString(error, "verificationStatus", "VerificationStatus") ?? string.Empty;
                if (string.Equals(status, TeacherVerified, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(status, TeacherCorrected, StringComparison.OrdinalIgnoreCase))
                {
                    hasVerified = true;
                    break;
                }
            }
        }

        var current = step["teacherVerified"] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
        if (current == hasVerified)
            return false;
        step["teacherVerified"] = hasVerified;
        if (step.ContainsKey("TeacherVerified"))
            step["TeacherVerified"] = hasVerified;
        return true;
    }

    private static Dictionary<string, JsonObject> IndexClientErrors(JsonObject clientRoot)
    {
        var map = new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);
        foreach (var steps in EssayErrorJsonPaths.EnumerateStepArrays(clientRoot))
        {
            foreach (var stepNode in steps)
            {
                if (stepNode is not JsonObject step)
                    continue;
                var errors = step["errors"] as JsonArray ?? step["Errors"] as JsonArray;
                if (errors is null)
                    continue;
                foreach (var errorNode in errors)
                {
                    if (errorNode is not JsonObject error)
                        continue;
                    var id = EssayErrorJsonPaths.ReadString(error, "errorId", "ErrorId", "error_id");
                    if (!string.IsNullOrWhiteSpace(id))
                        map[id] = error;
                }
            }
        }

        return map;
    }
}

internal static class EssayErrorJsonPaths
{
    public static IEnumerable<JsonArray> EnumerateStepArrays(JsonObject root)
    {
        foreach (var key in new[] { "step_evaluations", "stepEvaluations", "StepEvaluations", "stepResults", "StepResults" })
        {
            if (root[key] is JsonArray steps)
                yield return steps;
        }

        if (root["ai_result"] is JsonObject nested)
        {
            foreach (var key in new[] { "step_evaluations", "stepEvaluations", "StepEvaluations" })
            {
                if (nested[key] is JsonArray steps)
                    yield return steps;
            }
        }
    }

    public static string? ReadString(JsonObject obj, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (obj[key] is JsonValue value && value.TryGetValue<string>(out var text))
                return text;
        }

        return null;
    }
}
