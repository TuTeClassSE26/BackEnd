using System.Text.Json;
using System.Text.Json.Nodes;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Stamps remaining AI_DETECTED taxonomy errors as TEACHER_VERIFIED when the teacher opts in.
/// Does not overwrite TEACHER_CORRECTED / REJECTED.
/// </summary>
public static class EssayErrorClassificationStamp
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string? StampIfRequested(string? aiFeedbackJson, bool confirmErrorClassifications)
    {
        if (!confirmErrorClassifications || string.IsNullOrWhiteSpace(aiFeedbackJson))
            return aiFeedbackJson;

        JsonObject? rootObj;
        try
        {
            rootObj = JsonNode.Parse(aiFeedbackJson) as JsonObject;
        }
        catch (JsonException)
        {
            return aiFeedbackJson;
        }

        if (rootObj is null)
            return aiFeedbackJson;

        var stampedAny = false;
        foreach (var steps in EssayErrorJsonPaths.EnumerateStepArrays(rootObj))
        {
            foreach (var stepNode in steps)
            {
                if (stepNode is not JsonObject step)
                    continue;
                if (!TryStampStep(step))
                    continue;
                stampedAny = true;
            }
        }

        if (!stampedAny)
            return aiFeedbackJson;

        var json = rootObj.ToJsonString(JsonOptions);
        return EssayErrorClassificationMerge.RefreshLegacyTeacherVerifiedFlags(json);
    }

    private static bool TryStampStep(JsonObject step)
    {
        var errors = step["errors"] as JsonArray ?? step["Errors"] as JsonArray;
        if (errors is null || errors.Count == 0)
            return false;

        var stamped = false;
        foreach (var errorNode in errors)
        {
            if (errorNode is not JsonObject error)
                continue;

            var status = EssayErrorJsonPaths.ReadString(error, "verificationStatus", "VerificationStatus")
                ?? EssayErrorClassificationMerge.AiDetected;
            if (!string.Equals(status, EssayErrorClassificationMerge.AiDetected, StringComparison.OrdinalIgnoreCase))
                continue;

            var evidence = EssayErrorJsonPaths.ReadString(error, "evidence", "Evidence");
            if (string.IsNullOrWhiteSpace(evidence))
                continue;

            error["verificationStatus"] = EssayErrorClassificationMerge.TeacherVerified;
            if (error.ContainsKey("VerificationStatus"))
                error["VerificationStatus"] = EssayErrorClassificationMerge.TeacherVerified;
            stamped = true;
        }

        return stamped;
    }
}
