using FluentAssertions;
using TuteClass.Application.Services.Subscriptions.Models;
using TuteClass.Application.Services.Subscriptions.Validators;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Subscriptions;

public sealed class SubscriptionRulesTests
{
    [Theory]
    [InlineData(2028, 1, 31, 1, 2028, 2, 29)]
    [InlineData(2028, 2, 29, 12, 2029, 2, 28)]
    public void CalendarPeriods_HandleMonthEndAndLeapYear(int y, int m, int d, int months, int ey, int em, int ed)
    {
        var period = TeacherSubscription.Grant(new SubscriptionOrder { DurationMonths = months }, new(y, m, d, 0, 0, 0, DateTimeKind.Utc));
        period.EndsAt.Should().Be(new DateTime(ey, em, ed, 0, 0, 0, DateTimeKind.Utc));
    }

    [Theory]
    [InlineData(ServicePlanCode.Free)]
    [InlineData((ServicePlanCode)99)]
    public void CannotPurchaseFreeOrUnknownPlan(ServicePlanCode code)
        => new CreateSubscriptionOrderValidator().Validate(new CreateSubscriptionOrderInput(code, Guid.NewGuid())).IsValid.Should().BeFalse();

    [Fact]
    public void CannotEnablePaidPlanWithoutPrice()
        => new UpdateServicePlanValidator().Validate(new UpdateServicePlanInput(ServicePlanCode.Monthly, 0, true)).IsValid.Should().BeFalse();
}
