using System.Text;

namespace TuteClass.Domain.Entities.Classes;

public static class ClassNameNormalizer
{
    public static string Normalize(string className)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(className);

        var unicodeNormalizedName = className.Normalize(NormalizationForm.FormKC);
        var nameParts = unicodeNormalizedName.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return string.Join(' ', nameParts).ToUpperInvariant();
    }
}
