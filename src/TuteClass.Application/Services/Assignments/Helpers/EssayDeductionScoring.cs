using TuteClass.Application.Common.Exceptions;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static class EssayDeductionScoring
{
    public static decimal Calculate(decimal maxPossibleScore, IEnumerable<decimal> deductions)
    {
        if (maxPossibleScore < 0)
            throw new BadRequestException("Essay maximum score must be non-negative.");

        decimal remaining = maxPossibleScore;
        foreach (var deduction in deductions)
        {
            if (deduction < 0)
                throw new BadRequestException("Essay step deduction must be non-negative.");
            // Subtract incrementally to avoid overflowing when deductions exceed the cap.
            remaining = Math.Max(0m, remaining - deduction);
        }
        return remaining;
    }
}
