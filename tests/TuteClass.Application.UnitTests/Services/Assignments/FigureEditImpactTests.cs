using FluentAssertions;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class FigureEditImpactTests
{
    private const string Construction =
        "Cho đường tròn (O; 5 cm) và điểm A nằm ngoài đường tròn sao cho OA = 13 cm. "
        + "Kẻ các tiếp tuyến AB, AC với (O) (B, C là các tiếp điểm). Gọi H là giao điểm của OA và BC.";

    private const string Composite = Construction
        + " a) Chứng minh tứ giác $ABOC$ nội tiếp. b) Chứng minh $OA \\perp BC$. c) Tính $AH$.";

    [Fact]
    public void WordingAndAskedPartEditsKeepTheFigure()
    {
        FigureEditImpact.Assess(Composite, Composite.Replace("c) Tính $AH$", "c) Hãy tính độ dài $AH$"),
            Construction, Construction, "scaffold").Level.Should().Be(FigureEditImpact.LevelWording);
        FigureEditImpact.Assess(Composite, Composite.Replace("Tính $AH$", "Tính $\\widehat{BOC}$"),
            Construction, Construction, "scaffold").Level.Should().Be(FigureEditImpact.LevelWording);
    }

    [Fact]
    public void ChangedMeasurementNeedsANewFigure()
    {
        var result = FigureEditImpact.Assess(Composite, Composite.Replace("OA = 13", "OA = 10"), Construction, Construction, "scaffold");
        result.Level.Should().Be(FigureEditImpact.LevelFigure);
        result.Reasons.Should().ContainSingle(r => r.Contains("13") && r.Contains("10"));
    }

    [Fact]
    public void NewPointAndConstructionStepNeedANewFigure()
    {
        var result = FigureEditImpact.Assess(Composite, Composite + " d) Kẻ đường kính $BD$ của $(O)$. Chứng minh $CD \\parallel OA$.",
            Construction, Construction, "scaffold");
        result.Level.Should().Be(FigureEditImpact.LevelFigure);
        result.Reasons.Should().Contain(r => r.Contains("điểm D"));
        result.Reasons.Should().Contain(r => r.Contains("đường kính"));
    }

    [Fact]
    public void FigureDataQuestionIsFlaggedOnlyForWhatTheFigureCannotShow()
    {
        const string stem = "Cho hình vẽ bên (độ dài tính theo cm). Tính độ dài $AH$.";
        FigureEditImpact.Assess(stem, "Cho hình vẽ bên. Tính độ dài $BH$.", Construction, Construction, "data")
            .Level.Should().Be(FigureEditImpact.LevelWording);
        var flagged = FigureEditImpact.Assess(stem, "Cho hình vẽ bên. Tính $AK$ biết $OA = 10$ cm.", Construction, Construction, "data");
        flagged.Level.Should().Be(FigureEditImpact.LevelFigure);
        flagged.Reasons.Should().Contain(r => r.Contains("điểm K")).And.Contain(r => r.Contains("10"));
    }

    [Fact]
    public void UnchangedQuestionHasNoImpact() =>
        FigureEditImpact.Assess(Composite, Composite, Construction, Construction, "scaffold").Level.Should().Be(FigureEditImpact.LevelNone);

    [Theory]
    [InlineData("keep", false, "keep")]
    [InlineData("REDRAW", true, "redraw")]
    [InlineData(null, true, "redraw")]
    [InlineData(null, false, "none")]
    [InlineData("bogus", false, "none")]
    public void FigureActionIsNormalized(string? action, bool needsVisual, string expected) =>
        QuestionEditFigureActions.Normalize(action, needsVisual).Should().Be(expected);
}
