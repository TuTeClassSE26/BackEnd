namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>MVP math-error-taxonomy-v1 whitelist: errorCode → category.</summary>
public static class MathErrorTaxonomy
{
    public static readonly IReadOnlyDictionary<string, string> ErrorCodeToCategory =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["ARITHMETIC_BASIC_ERROR"] = "CALCULATION_ERROR",
            ["SIGN_ARITHMETIC_ERROR"] = "CALCULATION_ERROR",
            ["FRACTION_ARITHMETIC_ERROR"] = "CALCULATION_ERROR",
            ["DECIMAL_PERCENT_ERROR"] = "CALCULATION_ERROR",
            ["DISTRIBUTIVE_PROPERTY_ERROR"] = "ALGEBRAIC_ERROR",
            ["TRANSPOSE_SIGN_ERROR"] = "ALGEBRAIC_ERROR",
            ["LIKE_TERMS_ERROR"] = "ALGEBRAIC_ERROR",
            ["COMMON_DENOMINATOR_ERROR"] = "ALGEBRAIC_ERROR",
            ["FRACTION_SIMPLIFICATION_ERROR"] = "ALGEBRAIC_ERROR",
            ["FACTORISATION_ERROR"] = "ALGEBRAIC_ERROR",
            ["EQUIVALENCE_TRANSFORM_ERROR"] = "ALGEBRAIC_ERROR",
            ["FORMULA_RECALL_ERROR"] = "FORMULA_ERROR",
            ["FORMULA_SUBSTITUTION_ERROR"] = "FORMULA_ERROR",
            ["FORMULA_SCOPE_ERROR"] = "FORMULA_ERROR",
            ["MISSING_FORMULA_COMPONENT"] = "FORMULA_ERROR",
            ["MISSING_DOMAIN_CONDITION"] = "CONDITION_ERROR",
            ["IGNORED_GIVEN_CONSTRAINT"] = "CONDITION_ERROR",
            ["CONDITION_CHECK_FAILURE"] = "CONDITION_ERROR",
            ["UNJUSTIFIED_CONCLUSION"] = "LOGICAL_ERROR",
            ["INVALID_INFERENCE"] = "LOGICAL_ERROR",
            ["MISSING_PROOF_STEP"] = "LOGICAL_ERROR",
            ["CIRCULAR_REASONING"] = "LOGICAL_ERROR",
            ["CONTRADICTORY_REASONING"] = "LOGICAL_ERROR",
        };

    public static bool TryResolveCategory(string? errorCode, string? claimedCategory, out string category)
    {
        category = string.Empty;
        if (string.IsNullOrWhiteSpace(errorCode)
            || !ErrorCodeToCategory.TryGetValue(errorCode.Trim(), out var expected))
            return false;
        if (!string.IsNullOrWhiteSpace(claimedCategory)
            && !string.Equals(claimedCategory.Trim(), expected, StringComparison.OrdinalIgnoreCase))
            return false;
        category = expected;
        return true;
    }

    public static IReadOnlyList<(string ErrorCode, string Category)> CodesForCategory(string category) =>
        ErrorCodeToCategory
            .Where(kv => string.Equals(kv.Value, category, StringComparison.OrdinalIgnoreCase))
            .Select(kv => (kv.Key, kv.Value))
            .ToList();
}
