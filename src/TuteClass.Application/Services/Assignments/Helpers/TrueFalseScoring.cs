using System.Text.Json;

namespace TuteClass.Application.Services.Assignments.Helpers;

internal static class TrueFalseScoring
{
    public static decimal Score(int statementCount, int correctCount, decimal questionScore)
    {
        if (statementCount <= 0 || correctCount <= 0 || questionScore <= 0)
        {
            return 0m;
        }

        correctCount = Math.Min(correctCount, statementCount);
        if (statementCount == 4)
        {
            var ratio = correctCount switch
            {
                1 => 0.10m,
                2 => 0.25m,
                3 => 0.50m,
                _ => 1.00m
            };
            return Math.Round(questionScore * ratio, 2, MidpointRounding.AwayFromZero);
        }

        return Math.Round(
            questionScore * correctCount / statementCount,
            2,
            MidpointRounding.AwayFromZero);
    }

    public static IReadOnlyList<(Guid OptionId, bool Value)>? TryParse(string? answerText)
    {
        if (string.IsNullOrWhiteSpace(answerText))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(answerText);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var verdicts = new List<(Guid OptionId, bool Value)>();
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !item.TryGetProperty("optionId", out var optionIdElement)
                    || !item.TryGetProperty("value", out var valueElement)
                    || optionIdElement.ValueKind != JsonValueKind.String
                    || !Guid.TryParse(optionIdElement.GetString(), out var optionId)
                    || valueElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    return null;
                }

                verdicts.Add((optionId, valueElement.GetBoolean()));
            }

            return verdicts;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
