using TuteClass.Application.Common.Exceptions;

namespace TuteClass.Application.Services.Assignments.Validators;

/// <summary>
/// Exam-import scoring rules: total 10.00, increments of 0.10, max 100 questions.
/// </summary>
public static class ExamImportScoreRules
{
    public const decimal RequiredTotalScore = 10.00m;
    public const decimal ScoreIncrement = 0.10m;
    public const int MaxQuestionCount = 100;
    public const int TotalScoreUnits = 100;

    public static void EnsureQuestionCountWithinCapacity(int questionCount)
    {
        if (questionCount > MaxQuestionCount)
        {
            throw new BadRequestException(
                $"Đề thi có {questionCount} câu, vượt quá giới hạn {MaxQuestionCount} câu để giữ tổng điểm 10.00 với bước 0.10.",
                "QUESTION_COUNT_EXCEEDS_SCORE_CAPACITY");
        }
    }

    public static bool IsValidScoreIncrement(decimal score)
    {
        if (score <= 0m || score > RequiredTotalScore)
        {
            return false;
        }

        var units = score / ScoreIncrement;
        return units == decimal.Truncate(units);
    }

    public static void EnsureValidScoreIncrement(decimal score, int? orderIndex = null)
    {
        if (!IsValidScoreIncrement(score))
        {
            var prefix = orderIndex is > 0
                ? $"Điểm của câu hỏi thứ {orderIndex}"
                : "Điểm câu hỏi";
            throw new BadRequestException(
                $"{prefix} phải lớn hơn 0, không vượt quá {RequiredTotalScore:0.00} và là bội số của {ScoreIncrement:0.00}.",
                "INVALID_SCORE_INCREMENT");
        }
    }

    public static void EnsureTotalEqualsTen(decimal totalScore)
    {
        if (totalScore != RequiredTotalScore)
        {
            throw new BadRequestException(
                $"Tổng điểm đề thi phải bằng đúng {RequiredTotalScore:0.00}.",
                "TOTAL_SCORE_MUST_EQUAL_TEN");
        }
    }

    /// <summary>
    /// Distributes exactly 100 units of 0.10 across questions (largest remainder).
    /// Returns scores in the same order as <paramref name="items"/>.
    /// </summary>
    public static IReadOnlyList<decimal> NormalizeScoresToTen(
        IReadOnlyList<(Guid QuestionId, int OrderIndex, decimal RawScore)> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        EnsureQuestionCountWithinCapacity(items.Count);

        if (items.Count == 0)
        {
            return [];
        }

        var indexed = items
            .Select((item, index) => (item.QuestionId, item.OrderIndex, item.RawScore, index))
            .OrderBy(x => x.OrderIndex)
            .ThenBy(x => x.index)
            .ToList();

        var n = indexed.Count;
        var unitsBySortedIndex = new int[n];
        // Every question needs at least 0.10 so the remaining units are 100 - n.
        var remainingUnits = TotalScoreUnits - n;
        for (var i = 0; i < n; i++)
        {
            unitsBySortedIndex[i] = 1;
        }

        var positiveWeights = indexed.Select(x => x.RawScore > 0m ? x.RawScore : 0m).ToList();
        var weightSum = positiveWeights.Sum();

        if (remainingUnits > 0)
        {
            if (weightSum <= 0m)
            {
                var baseExtra = remainingUnits / n;
                var remainder = remainingUnits % n;
                for (var i = 0; i < n; i++)
                {
                    unitsBySortedIndex[i] += baseExtra + (i < remainder ? 1 : 0);
                }
            }
            else
            {
                var exactShares = positiveWeights
                    .Select(weight => weight / weightSum * remainingUnits)
                    .ToList();

                for (var i = 0; i < n; i++)
                {
                    unitsBySortedIndex[i] += (int)decimal.Floor(exactShares[i]);
                }

                var allocatedExtra = exactShares.Sum(exact => (int)decimal.Floor(exact));
                var leftover = remainingUnits - allocatedExtra;
                var remainderOrder = exactShares
                    .Select((exact, i) => (
                        Index: i,
                        Fraction: exact - decimal.Floor(exact),
                        OrderIndex: indexed[i].OrderIndex))
                    .OrderByDescending(x => x.Fraction)
                    .ThenBy(x => x.OrderIndex)
                    .ThenBy(x => x.Index)
                    .ToList();

                for (var r = 0; r < leftover; r++)
                {
                    unitsBySortedIndex[remainderOrder[r].Index]++;
                }
            }
        }

        var scoresByInputIndex = new decimal[items.Count];
        for (var sortedIndex = 0; sortedIndex < n; sortedIndex++)
        {
            scoresByInputIndex[indexed[sortedIndex].index] =
                unitsBySortedIndex[sortedIndex] * ScoreIncrement;
        }

        EnsureTotalEqualsTen(scoresByInputIndex.Sum());
        return scoresByInputIndex;
    }
}
