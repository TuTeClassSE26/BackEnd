using FluentAssertions;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class SchedulePatternGeneratorTests
{
    private readonly SchedulePatternGenerator _sut = new();

    [Fact]
    public void Generate_Occurrences_StopsAtRequestedCount()
    {
        var start = new DateTime(2026, 8, 24); // Monday

        var result = _sut.Generate(new GeneratePatternOccurrencesInput(
            [DayOfWeek.Monday, DayOfWeek.Wednesday],
            "08:00",
            "09:30",
            start,
            "Occurrences",
            4,
            null));

        result.Should().HaveCount(4);
        result[0].Date.Should().Be(start);
        result[1].Date.Should().Be(start.AddDays(2));
        result[2].Date.Should().Be(start.AddDays(7));
        result[3].Date.Should().Be(start.AddDays(9));
        result[0].StartDateTime.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void Generate_AfterOccurrencesAlias_MatchesOccurrences()
    {
        var inputStart = new DateTime(2026, 8, 24);

        var occurrences = _sut.Generate(new GeneratePatternOccurrencesInput(
            [DayOfWeek.Monday],
            "08:00",
            "09:30",
            inputStart,
            "Occurrences",
            3,
            null));
        var after = _sut.Generate(new GeneratePatternOccurrencesInput(
            [DayOfWeek.Monday],
            "08:00",
            "09:30",
            inputStart,
            "AfterOccurrences",
            3,
            null));

        after.Select(x => x.Date).Should().Equal(occurrences.Select(x => x.Date));
    }

    [Fact]
    public void Generate_UntilDate_StopsOnEndDate()
    {
        var start = new DateTime(2026, 8, 24);
        var end = new DateTime(2026, 9, 2);

        var result = _sut.Generate(new GeneratePatternOccurrencesInput(
            [DayOfWeek.Monday],
            "08:00",
            "09:30",
            start,
            "UntilDate",
            null,
            end));

        result.Should().HaveCount(2);
        result[^1].Date.Should().Be(new DateTime(2026, 8, 31));
    }
}
