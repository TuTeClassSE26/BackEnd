using FluentAssertions;
using TuteClass.Application.Services.Tuition;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Tuition;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Services.Tuition;

public sealed class TuitionServiceCycleTests
{
    private static readonly DateTime Now = new(2026, 10, 20, 0, 0, 0, DateTimeKind.Utc);
    private static ClassEntity Classroom(int cycle = 8, int count = 14)
    {
        var student = new StudentProfile { User = new User { FullName = "Học sinh" } };
        var c = new ClassEntity { Status = "Active", FeeType = "PerSession", FeeAmount = 100000,
            ClassSettings = new ClassSettings { TuitionPerSessionPricing = true, TuitionCycleSessions = cycle } };
        c.ClassStudents.Add(new ClassStudent { StudentId = student.StudentId, Student = student, Status = "Active",
            JoinedAt = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc) });
        for (var day = 1; day <= count; day++) c.ClassSessions.Add(new ClassSession { Status = "Completed",
            StartDateTime = new DateTime(2026, 10, day, 1, 0, 0, DateTimeKind.Utc),
            EndDateTime = new DateTime(2026, 10, day, 2, 0, 0, DateTimeKind.Utc) });
        return c;
    }

    [Fact]
    public void LateJoin_CountsOwnEightSessions_IncludingWholeJoiningDate()
    {
        var c = Classroom(count: 10);
        c.ClassStudents.Single().JoinedAt = new DateTime(2026, 10, 3, 12, 0, 0, DateTimeKind.Utc);
        var i = TuitionService.SynchronizeCycles(c, [], Now).Added.Single();
        i.Units.Should().Be(8); i.Amount.Should().Be(800000);
        i.Sessions.Min(s => s.StartDateTime).Day.Should().Be(3);
        i.Status.Should().Be("Review"); i.ReviewDeadline.Should().Be(Now.AddHours(48));
    }

    [Fact]
    public void CancelledSession_IsExcluded_AbsenceDoesNotReduceBilling()
    {
        var c = Classroom(cycle: 5, count: 6);
        c.ClassSessions.Last().Status = "Cancelled";
        var i = TuitionService.SynchronizeCycles(c, [], Now).Added.Single();
        i.Units.Should().Be(5); i.Amount.Should().Be(500000);
    }

    [Fact]
    public void Review_PublishesAt48Hours_AndStartsNextCycleBeforePayment()
    {
        var c = Classroom(count: 10);
        var periods = TuitionService.SynchronizeCycles(c, [], Now).Added;
        periods.Should().HaveCount(2);
        periods[1].Status.Should().Be("Draft");
        TuitionService.SynchronizeCycles(c, periods, Now.AddHours(48).AddTicks(-1));
        periods[0].Status.Should().Be("Review");
        TuitionService.SynchronizeCycles(c, periods, Now.AddHours(48));
        periods[0].Status.Should().Be("Unpaid");
        periods[0].DueDate.Should().Be(Now.AddHours(48).AddDays(7));
        periods[1].Units.Should().Be(2);
    }

    [Fact]
    public void ChangeEightToSix_PreservesPublishedOneToEight_BillsNineToFourteen()
    {
        var c = Classroom(count: 8);
        var periods = TuitionService.SynchronizeCycles(c, [], Now).Added;
        TuitionService.SynchronizeCycles(c, periods, Now.AddHours(48));
        var original = periods.Single();
        foreach (var s in Classroom(count: 14).ClassSessions.Skip(8)) c.ClassSessions.Add(s);
        c.ClassSettings!.TuitionCycleSessions = 6;
        var next = TuitionService.SynchronizeCycles(c, periods, Now.AddHours(49)).Added.Single();
        next.Units.Should().Be(6); next.Sessions.Min(s => s.StartDateTime).Day.Should().Be(9);
        original.Amount.Should().Be(800000); original.Sessions.Should().HaveCount(8);
    }

    [Fact]
    public void RaisingCycleSize_ReturnsReviewToDraft_ThenRestarts48Hours()
    {
        var c = Classroom(cycle: 4, count: 4);
        var periods = TuitionService.SynchronizeCycles(c, [], Now).Added;
        c.ClassSettings!.TuitionCycleSessions = 6;
        TuitionService.SynchronizeCycles(c, periods, Now.AddHours(1));
        periods[0].Status.Should().Be("Draft"); periods[0].ReviewDeadline.Should().BeNull();
        foreach (var s in Classroom(count: 6).ClassSessions.Skip(4)) c.ClassSessions.Add(s);
        TuitionService.SynchronizeCycles(c, periods, Now.AddHours(2));
        periods[0].ReviewDeadline.Should().Be(Now.AddHours(50));
    }

    [Fact]
    public void PriceEdit_RepricesUnpublishedOnly_AndDoesNotExtendReview()
    {
        var c = Classroom(cycle: 4, count: 4);
        var periods = TuitionService.SynchronizeCycles(c, [], Now).Added;
        c.FeeAmount = 120000;
        TuitionService.SynchronizeCycles(c, periods, Now.AddHours(1));
        periods[0].Amount.Should().Be(480000); periods[0].ReviewDeadline.Should().Be(Now.AddHours(48));
        TuitionService.SynchronizeCycles(c, periods, Now.AddHours(48));
        c.FeeAmount = 150000;
        TuitionService.SynchronizeCycles(c, periods, Now.AddHours(49)).Added.Should().BeEmpty();
        periods[0].Amount.Should().Be(480000);
    }

    [Fact]
    public void Monthly_BillsSessionsAndPublishesAtVietnamMonthBoundary()
    {
        var c = Classroom(count: 5); c.FeeType = "Monthly";
        var periods = TuitionService.SynchronizeCycles(c, [], Now).Added;
        periods.Single().Status.Should().Be("Draft"); periods.Single().Amount.Should().Be(500000);
        TuitionService.SynchronizeCycles(c, periods, new DateTime(2026, 10, 31, 17, 0, 0, DateTimeKind.Utc));
        periods.Single().Status.Should().Be("Unpaid");
    }

    [Fact]
    public void LeavingClass_ClosesPartialCycle_IncludesLastDay()
    {
        var c = Classroom(count: 6);
        var member = c.ClassStudents.Single(); member.Status = "Left";
        member.TuitionEndDate = new DateOnly(2026, 10, 5);
        var i = TuitionService.SynchronizeCycles(c, [], Now).Added.Single();
        i.Units.Should().Be(5); i.Amount.Should().Be(500000); i.Status.Should().Be("Unpaid");
    }

    [Fact]
    public void Monthly_UsesConfiguredDateRangeAndCountsOnlyCompletedSessions()
    {
        var c = Classroom(count: 5);
        c.FeeType = "Monthly";
        c.ClassSettings!.TuitionPerSessionPricing = false;
        c.ClassSettings.TuitionStartDate = new DateOnly(2026, 10, 2);
        c.ClassSettings.TuitionEndDate = new DateOnly(2026, 10, 4);
        c.ClassSessions.ElementAt(2).Status = "Cancelled";

        var periods = TuitionService.SynchronizeMonthlyCycles(c, [], Now).Added;

        periods.Should().ContainSingle();
        var invoice = periods.Single();
        invoice.PeriodStart.Should().Be(new DateTime(2026, 10, 1, 17, 0, 0, DateTimeKind.Utc));
        invoice.PeriodEnd.Should().Be(new DateTime(2026, 10, 4, 17, 0, 0, DateTimeKind.Utc));
        invoice.Units.Should().Be(2);
        invoice.Amount.Should().Be(200000);
        invoice.Sessions.Should().HaveCount(2);
        invoice.Status.Should().Be("Unpaid");
    }

    [Fact]
    public void Monthly_ChargesThePeriodFeeOnce_AndKeepsPublishedAmount()
    {
        var c = Classroom(count: 4);
        c.FeeType = "Monthly";
        c.ClassSettings!.TuitionStartDate = new DateOnly(2026, 10, 1);
        c.ClassSettings.TuitionEndDate = new DateOnly(2026, 10, 31);
        var periods = TuitionService.SynchronizeMonthlyCycles(c, [], Now).Added;
        periods.Should().ContainSingle();
        periods[0].Status.Should().Be("Draft");
        periods[0].Units.Should().Be(4);
        periods[0].Amount.Should().Be(400000);
        TuitionService.SynchronizeMonthlyCycles(c, periods, new DateTime(2026, 10, 31, 0, 0, 0, DateTimeKind.Utc));
        periods[0].Status.Should().Be("Draft");
        TuitionService.SynchronizeMonthlyCycles(c, periods, new DateTime(2026, 10, 31, 17, 0, 0, DateTimeKind.Utc));
        periods[0].Status.Should().Be("Unpaid");
        c.FeeAmount = 250000;
        TuitionService.SynchronizeMonthlyCycles(c, periods, new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc));
        periods[0].Amount.Should().Be(400000);
    }
}
