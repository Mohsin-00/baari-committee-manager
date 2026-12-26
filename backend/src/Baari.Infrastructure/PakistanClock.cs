namespace Baari.Infrastructure;

/// <summary>
/// Due dates are calendar days in Pakistan, wherever the server runs. Pakistan is UTC+5 all year with
/// no daylight saving, so a fixed offset is right and doesn't depend on the server's time zone data.
/// </summary>
public sealed class PakistanClock(TimeProvider time)
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(5);

    public DateTimeOffset Now => time.GetUtcNow();

    public DateOnly Today => DateOnly.FromDateTime(Local.DateTime);

    public int Hour => Local.Hour;

    private DateTimeOffset Local => time.GetUtcNow().ToOffset(Offset);
}
