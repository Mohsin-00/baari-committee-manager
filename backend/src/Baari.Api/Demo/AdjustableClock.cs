namespace Baari.Api.Demo;

/// <summary>
/// A clock that can be moved. The demo data uses it to live through a few past months, and the tests
/// use it to get to next month. The real app runs on the system clock.
/// </summary>
public sealed class AdjustableClock(TimeProvider real) : TimeProvider
{
    private TimeSpan _shift;

    public override DateTimeOffset GetUtcNow() => real.GetUtcNow() + _shift;

    public void MoveTo(DateTimeOffset moment) => _shift = moment - real.GetUtcNow();

    public void Advance(TimeSpan by) => _shift += by;

    public void Reset() => _shift = TimeSpan.Zero;
}
