namespace Baari.Domain;

/// <param name="Key">Identifies the step. One installment gets each step at most once.</param>
/// <param name="DaysFromDue">Negative before the due date, 0 on it, positive after.</param>
public readonly record struct ReminderStep(string Key, int DaysFromDue)
{
    public bool IsLate => Key.StartsWith("late", StringComparison.Ordinal);
}

public static class ReminderPolicy
{
    /// <summary>
    /// The step that applies today, if any: once before the due date, once on it, then 1, 3 and 7 days
    /// after the grace period and weekly from there. If the server was off for a few days only the
    /// latest step is sent, so nobody gets a pile of old reminders.
    /// </summary>
    public static ReminderStep? StepFor(DateOnly today, DateOnly dueDate, int graceDays, int remindDaysBefore)
    {
        var days = today.DayNumber - dueDate.DayNumber;
        if (days < 0) return -days <= remindDaysBefore ? new ReminderStep("soon", days) : null;
        if (days == 0) return new ReminderStep("today", 0);

        var late = days - graceDays;
        if (late <= 0) return null;
        var step = late >= 7 ? late / 7 * 7 : late >= 3 ? 3 : 1;
        return new ReminderStep($"late-{step}", days);
    }
}
