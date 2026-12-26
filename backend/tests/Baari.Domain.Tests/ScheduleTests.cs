using Baari.Domain;

namespace Baari.Domain.Tests;

public class ScheduleTests
{
    [Theory]
    [InlineData(Frequency.Weekly, 3, "2026-01-19")]
    [InlineData(Frequency.Fortnightly, 3, "2026-02-02")]
    [InlineData(Frequency.Monthly, 3, "2026-03-05")]
    public void Counts_from_the_first_due_date(Frequency frequency, int round, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), Schedule.DueDate(new DateOnly(2026, 1, 5), frequency, round));

    [Fact]
    public void Month_ends_do_not_drift_after_february()
    {
        var first = new DateOnly(2026, 1, 31);
        Assert.Equal(new DateOnly(2026, 2, 28), Schedule.DueDate(first, Frequency.Monthly, 2));
        Assert.Equal(new DateOnly(2026, 3, 31), Schedule.DueDate(first, Frequency.Monthly, 3));
    }
}
