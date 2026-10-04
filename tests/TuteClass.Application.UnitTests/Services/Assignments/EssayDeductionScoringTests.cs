using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public class EssayDeductionScoringTests
{
    [Fact]
    public void Calculate_PreservesFractionalDeductionsAndZeroPenalties()
    {
        Assert.Equal(9.5m, EssayDeductionScoring.Calculate(10m, [0.5m, 0m]));
        Assert.Equal(10m, EssayDeductionScoring.Calculate(10m, []));
        Assert.Equal(0m, EssayDeductionScoring.Calculate(10m, [12m]));
    }

    [Fact]
    public void Calculate_RejectsNegativeDeductionEvenAfterScoreReachesZero()
    {
        Assert.Throws<BadRequestException>(() => EssayDeductionScoring.Calculate(10m, [12m, -0.5m]));
    }
}
