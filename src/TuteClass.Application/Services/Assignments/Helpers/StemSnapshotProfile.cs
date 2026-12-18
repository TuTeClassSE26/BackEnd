using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Proposed cross-language profile, NOT the existing Python v1 hash helper.
/// Production producer stays disabled until shared golden vectors/profile are accepted.
/// </summary>
public static class StemSnapshotProfile
{
    public const string Id = "stem-snapshot-draft-1";
    public const string VisualRoleData = "data";
    public const string VisualRoleNone = "none";
    /// <summary>The stem states every datum (composite geometry problem); the figure only illustrates it.</summary>
    public const string VisualRoleScaffold = "scaffold";
    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    public static byte[] CanonicalBytes(JsonElement value)
    {
        var builder = new StringBuilder();
        Write(builder, value);
        return new UTF8Encoding(false, true).GetBytes(builder.ToString());
    }
    public static string CanonicalHash(JsonElement value) => Hash(CanonicalBytes(value));

    private static void Write(StringBuilder writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                var properties = value.EnumerateObject().ToArray();
                if (properties.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != properties.Length)
                    throw new ExamImportEventContractException("Duplicate JSON property in snapshot.");
                writer.Append('{');
                var first = true;
                foreach (var p in properties.OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    if (!first) writer.Append(',');
                    first = false;
                    WriteString(writer, p.Name);
                    writer.Append(':');
                    Write(writer, p.Value);
                }
                writer.Append('}');
                break;
            case JsonValueKind.Array:
                writer.Append('[');
                var firstItem = true;
                foreach (var item in value.EnumerateArray())
                {
                    if (!firstItem) writer.Append(',');
                    firstItem = false;
                    Write(writer, item);
                }
                writer.Append(']');
                break;
            case JsonValueKind.String: WriteString(writer, value.GetString()!); break;
            case JsonValueKind.Number:
                if (!value.TryGetDecimal(out var number) || number < -9007199254740991m || number > 9007199254740991m)
                    throw new ExamImportEventContractException("Snapshot number outside draft decimal/safe-integer range.");
                var formatted = number.ToString("0.############################", System.Globalization.CultureInfo.InvariantCulture);
                if (NormalizeNumber(value.GetRawText()) != formatted)
                    throw new ExamImportEventContractException("Snapshot number cannot be represented exactly as decimal.");
                writer.Append(formatted);
                break;
            case JsonValueKind.True: writer.Append("true"); break;
            case JsonValueKind.False: writer.Append("false"); break;
            case JsonValueKind.Null: writer.Append("null"); break;
            default: throw new ExamImportEventContractException("Unsupported snapshot JSON value.");
        }
    }

    private static string NormalizeNumber(string token)
    {
        var match = Regex.Match(token, @"^(?<sign>-?)(?<int>\d+)(?:\.(?<fraction>\d+))?(?:[eE](?<exponent>[+-]?\d+))?$", RegexOptions.CultureInvariant);
        if (!match.Success || token.Length > 100) throw new ExamImportEventContractException("Invalid snapshot number.");
        var digits = match.Groups["int"].Value + match.Groups["fraction"].Value;
        var exponent = 0;
        if (match.Groups["exponent"].Success && !int.TryParse(match.Groups["exponent"].Value, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out exponent)) throw new ExamImportEventContractException("Invalid snapshot exponent.");
        if (exponent < -100 || exponent > 100) throw new ExamImportEventContractException("Snapshot number exponent outside profile.");
        var point = match.Groups["int"].Length + exponent;
        var expanded = point <= 0 ? "0." + new string('0', -point) + digits
            : point >= digits.Length ? digits + new string('0', point - digits.Length) : digits.Insert(point, ".");
        var parts = expanded.Split('.');
        var integer = parts[0].TrimStart('0');
        if (integer.Length == 0) integer = "0";
        var fraction = parts.Length == 2 ? parts[1].TrimEnd('0') : "";
        var result = integer + (fraction.Length > 0 ? "." + fraction : "");
        return result != "0" ? match.Groups["sign"].Value + result : "0";
    }

    private static void WriteString(StringBuilder writer, string value)
    {
        writer.Append('"');
        foreach (var c in value)
        {
            writer.Append(c switch
            {
                '"' => "\\\"", '\\' => "\\\\", '\b' => "\\b", '\f' => "\\f", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t",
                < ' ' => "\\u" + ((int)c).ToString("x4"), _ => c.ToString()
            });
        }
        writer.Append('"');
    }

    public static void ValidateQuestions(IReadOnlyList<JsonElement> questions)
    {
        var sequences = new HashSet<int>();
        foreach (var q in questions)
        {
            if (q.ValueKind != JsonValueKind.Object || !q.TryGetProperty("sequence", out var sequence)
                || sequence.ValueKind != JsonValueKind.Number || !sequence.TryGetInt32(out var n) || n <= 0 || !sequences.Add(n))
                throw new ExamImportEventContractException("Generated questions require unique positive source sequence.");
            var type = String(q, "questionType");
            var verified = String(q, "verificationStatus") == "passed";
            if (type is not ("mcq" or "true_false" or "essay"))
                throw new ExamImportEventContractException("Unsupported generated question type.");
            if (string.IsNullOrWhiteSpace(String(q, "stem")))
                throw new ExamImportEventContractException("Generated question stem is required.");
            if (String(q, "verificationStatus") is not ("passed" or "needs_review"))
                throw new ExamImportEventContractException("Invalid question verification status.");
            if (q.TryGetProperty("visualRole", out var role) && role.ValueKind != JsonValueKind.Null
                && String(q, "visualRole") is not (VisualRoleData or VisualRoleNone or VisualRoleScaffold))
                throw new ExamImportEventContractException("Invalid question visualRole.");
            if (String(q, "visualRole") is VisualRoleData or VisualRoleScaffold && string.IsNullOrWhiteSpace(String(q, "figureSource")))
                throw new ExamImportEventContractException($"Question with visualRole {String(q, "visualRole")} requires figureSource.");
            if (!q.TryGetProperty("rejectReasons", out var reasons) || reasons.ValueKind != JsonValueKind.Array
                || reasons.EnumerateArray().Any(r => r.ValueKind != JsonValueKind.String))
                throw new ExamImportEventContractException("Generated question rejectReasons must be an array of strings.");
            if (type == "mcq")
            {
                var choices = RequiredArray(q, "choices", 2);
                var labels = choices.Select(c => RequiredString(c, "label")).ToArray();
                foreach (var c in choices) RequiredString(c, "content");
                if (labels.Distinct(StringComparer.Ordinal).Count() != labels.Length)
                    throw new ExamImportEventContractException("Duplicate MCQ labels.");
                foreach (var label in RequiredArray(q, "correctLabels", verified ? 1 : 0))
                    if (label.ValueKind != JsonValueKind.String || !labels.Contains(label.GetString()))
                        throw new ExamImportEventContractException("MCQ correct label has no choice.");
                if (verified) RequiredString(q, "solution");
            }
            if (type == "true_false")
            {
                var statements = RequiredArray(q, "statements", 1);
                var ids = statements.Select(s => RequiredString(s, "id")).ToArray();
                if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
                    throw new ExamImportEventContractException("Duplicate statement IDs.");
                foreach (var s in statements)
                {
                    RequiredString(s, "content");
                    if (!s.TryGetProperty("isCorrect", out var verdict) || verdict.ValueKind is not (JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null)
                        || verified && verdict.ValueKind == JsonValueKind.Null)
                        throw new ExamImportEventContractException("Statement verdict must be boolean.");
                }
                if (verified) RequiredString(q, "solution");
            }
            if (type == "essay")
            {
                if (!q.TryGetProperty("solutionMethod", out var method) || method.ValueKind != JsonValueKind.Object)
                    throw new ExamImportEventContractException("Essay solutionMethod required.");
                RequiredString(method, "methodName");
                // No checkpoints: generated without a rubric, the teacher creates it later in the editor.
                foreach (var checkpoint in RequiredArray(method, "checkpoints", 0))
                {
                    RequiredString(checkpoint, "name");
                    RequiredString(checkpoint, "expectedOutcome");
                }
                if (verified) RequiredString(q, "finalAnswer");
            }
            CanonicalBytes(q); // Validate numbers and duplicate object properties before storage.
        }
    }

    public static JsonElement Build(Guid jobId, Guid questionId, int version, JsonElement raw,
        Guid? teacherVerifiedByUserId = null, DateTime? teacherVerifiedAt = null)
    {
        // Reference is copied from raw generated data, never from mapper fallbacks.
        var snapshot = new JsonObject
        {
            ["jobId"] = jobId.ToString(), ["sequence"] = raw.GetProperty("sequence").GetInt32(),
            ["backendQuestionId"] = questionId.ToString(), ["questionVersion"] = version,
            ["questionType"] = String(raw, "questionType"), ["stem"] = String(raw, "stem"),
            ["choices"] = new JsonArray(), ["correctLabels"] = new JsonArray(),
            ["statements"] = new JsonArray(), ["solutionMethod"] = null,
            ["finalAnswer"] = "", ["solution"] = "",
            ["verificationStatus"] = String(raw, "verificationStatus"),
            ["rejectReasons"] = JsonNode.Parse(raw.GetProperty("rejectReasons").GetRawText())
        };
        foreach (var name in new[] { "choices", "correctLabels", "statements", "solutionMethod", "finalAnswer", "solution" })
            if (raw.TryGetProperty(name, out var property)) snapshot[name] = JsonNode.Parse(property.GetRawText());
        // Text-only questions keep the pre-figure snapshot shape so their hashes do not change.
        if (CarriesFigureData(raw) || DrawsScaffold(raw))
        {
            snapshot["figureSource"] = String(raw, "figureSource");
            snapshot["visualRole"] = String(raw, "visualRole");
        }
        if (teacherVerifiedByUserId is { } userId && teacherVerifiedAt is { } verifiedAt)
            snapshot["teacherVerification"] = new JsonObject
            {
                ["verifiedByUserId"] = userId.ToString(),
                ["verifiedAt"] = verifiedAt.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture)
            };
        snapshot["snapshotHash"] = CanonicalHash(JsonSerializer.SerializeToElement(snapshot));
        return JsonSerializer.SerializeToElement(snapshot);
    }

    public static bool CarriesFigureData(JsonElement raw) =>
        String(raw, "visualRole") == VisualRoleData && !string.IsNullOrWhiteSpace(String(raw, "figureSource"));

    /// <summary>A figure is drawn from figureSource, but the question text alone is complete.</summary>
    public static bool DrawsScaffold(JsonElement raw) =>
        String(raw, "visualRole") == VisualRoleScaffold && !string.IsNullOrWhiteSpace(String(raw, "figureSource"));

    public static string? String(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
    private static string RequiredString(JsonElement q, string name) =>
        !string.IsNullOrWhiteSpace(String(q, name)) ? String(q, name)! : throw new ExamImportEventContractException($"Missing {name}.");
    private static JsonElement[] RequiredArray(JsonElement q, string name, int min) =>
        q.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Array && p.GetArrayLength() >= min
        ? p.EnumerateArray().ToArray() : throw new ExamImportEventContractException($"Invalid {name}.");
}
