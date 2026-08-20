using FluentAssertions;
using TuteClass.Application.Common.Time;

namespace TuteClass.Application.UnitTests.Common.Time;

public sealed class VietnamDateTimeTests
{
    [Fact]
    public void ToUtc_Saturday1930Vn_Returns1230Utc()
    {
        var vietnamDate = new DateTime(2026, 8, 22);
        var start = VietnamDateTime.ToUtc(vietnamDate, new TimeOnly(19, 30));
        var end = VietnamDateTime.ToUtc(vietnamDate, new TimeOnly(21, 0));

        start.Should().Be(new DateTime(2026, 8, 22, 12, 30, 0, DateTimeKind.Utc));
        end.Should().Be(new DateTime(2026, 8, 22, 14, 0, 0, DateTimeKind.Utc));
        start.Kind.Should().Be(DateTimeKind.Utc);
        end.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void ToLocalTimeOfDay_RoundTripsWithToUtc()
    {
        var utc = VietnamDateTime.ToUtc(new DateTime(2026, 8, 22), new TimeOnly(19, 30));

        VietnamDateTime.ToLocalTimeOfDay(utc).Should().Be(new TimeOnly(19, 30));
    }
}
