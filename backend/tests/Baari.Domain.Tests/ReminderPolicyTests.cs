using Baari.Domain;

namespace Baari.Domain.Tests;

public class ReminderPolicyTests
{
    private static readonly DateOnly Due = new(2026, 3, 10);

    private static string? Step(int daysFromDue, int grace = 0, int before = 3) =>
        ReminderPolicy.StepFor(Due.AddDays(daysFromDue), Due, grace, before)?.Key;

    [Fact]
    public void Follows_the_payment_from_before_the_due_date_to_weeks_after()
    {
        Assert.Null(Step(-4));
        Assert.Equal("soon", Step(-3));
        Assert.Equal("soon", Step(-1));
        Assert.Equal("today", Step(0));
        Assert.Equal("late-1", Step(1));
        Assert.Equal("late-1", Step(2));
        Assert.Equal("late-3", Step(3));
        Assert.Equal("late-7", Step(7));
        Assert.Equal("late-7", Step(13));
        Assert.Equal("late-14", Step(14));
        Assert.Equal("late-21", Step(25));
    }

    [Fact]
    public void Nobody_is_called_late_during_the_grace_period()
    {
        Assert.Equal("today", Step(0, grace: 3));
        Assert.Null(Step(1, grace: 3));
        Assert.Null(Step(3, grace: 3));
        Assert.Equal("late-1", Step(4, grace: 3));
    }

    [Fact]
    public void Early_reminders_can_be_turned_off() => Assert.Null(Step(-1, before: 0));
}
