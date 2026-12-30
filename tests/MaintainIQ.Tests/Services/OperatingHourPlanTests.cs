using MaintainIQ.Domain.Common;
using MaintainIQ.Domain.Entities;
using MaintainIQ.Domain.Enums;

namespace MaintainIQ.Tests.Services;

public sealed class OperatingHourPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 9);
    private static MaintenancePlan Plan()
    {
        var plan = new MaintenancePlan(1, "500 saat bakımı", 500, MaintenancePeriodUnit.WorkingHour,
            Priority.Normal, 60, Today, Now);
        plan.ConfigureOperatingHours(1000, 1500);
        return plan;
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1000000001)]
    [InlineData(1000.001)]
    public void InvalidReadingsAreRejected(decimal hours)
    {
        Assert.Throws<DomainValidationException>(() => Plan().RecordOperatingHours(hours, Today, Now));
    }

    [Fact]
    public void ExistingCounterCannotBeReinitialized()
    {
        Assert.Throws<DomainValidationException>(() => Plan().ConfigureOperatingHours(0, 500));
    }

    [Fact]
    public void ReadingBelowThreshold_DoesNotBecomeDue()
    {
        var plan = Plan();
        plan.RecordOperatingHours(1499.99m, Today, Now);
        Assert.False(plan.IsDue(Today));
    }

    [Fact]
    public void ThresholdReached_SkipsMissedHours_AndPreventsSecondRunSameDay()
    {
        var plan = Plan();
        plan.RecordOperatingHours(2600, Today, Now);
        Assert.True(plan.IsDue(Today));
        Assert.Equal(2, plan.MarkOccurrenceGenerated(Today, Now));
        Assert.Equal(3000, plan.NextDueOperatingHours);
        Assert.False(plan.IsDue(Today));
        plan.RecordOperatingHours(3100, Today, Now);
        Assert.False(plan.IsDue(Today));
        Assert.True(plan.IsDue(Today.AddDays(1)));
    }

    [Fact]
    public void ReadingCannotGoBackwards_AndInactivePlanCannotGenerate()
    {
        var plan = Plan();
        Assert.Throws<DomainValidationException>(() => plan.RecordOperatingHours(999, Today, Now));
        plan.RecordOperatingHours(1500, Today, Now);
        plan.Deactivate();
        Assert.False(plan.IsDue(Today));
        Assert.Throws<BusinessRuleException>(() => plan.MarkOccurrenceGenerated(Today, Now));
    }

    [Fact]
    public void CompletionRecordsTimestamp_WithoutConsumingAnotherHourInterval()
    {
        var plan = Plan();
        plan.RecordOperatingHours(1500, Today, Now);
        plan.MarkOccurrenceGenerated(Today, Now);
        plan.RecordCompletion(Now.AddDays(3));
        Assert.Equal(Now.AddDays(3), plan.LastDoneAt);
        Assert.Equal(2000, plan.NextDueOperatingHours);
    }
}
