namespace Baari.Domain;

public static class Schedule
{
    /// <summary>
    /// The due date of a round, always counted from the first one. Counting from the previous round
    /// would drift: 31 Jan → 28 Feb → 28 Mar. Counting from the first gives 31 Jan → 28 Feb → 31 Mar.
    /// </summary>
    public static DateOnly DueDate(DateOnly first, Frequency frequency, int roundNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(roundNumber, 1);
        return frequency switch
        {
            Frequency.Weekly => first.AddDays(7 * (roundNumber - 1)),
            Frequency.Fortnightly => first.AddDays(14 * (roundNumber - 1)),
            Frequency.Monthly => first.AddMonths(roundNumber - 1),
            _ => throw new ArgumentOutOfRangeException(nameof(frequency)),
        };
    }
}
