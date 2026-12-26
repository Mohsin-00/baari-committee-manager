namespace Baari.Domain;

/// <summary>
/// One live draw. Opening it publishes the seal and freezes the entrants, members add their marks,
/// then the organizer starts it and the names come out one by one.
/// </summary>
public sealed class Draw
{
    private readonly List<DrawMark> _marks = [];

    private Draw() { }

    public Guid Id { get; private set; }
    public Guid CommitteeId { get; private set; }
    public DrawScope Scope { get; private set; }

    /// <summary>The round being drawn, when the draw picks a single name.</summary>
    public int? RoundNumber { get; private set; }
    public DrawStatus Status { get; private set; }

    /// <summary>SHA-256 of the secret, public from the start.</summary>
    public string Seal { get; private set; } = "";

    /// <summary>Must not leave the server until the draw is completed.</summary>
    public string Secret { get; private set; } = "";
    public Guid[] Entrants { get; private set; } = [];
    public Guid[] Order { get; private set; } = [];
    public IReadOnlyList<DrawMark> Marks => _marks;
    public DateTimeOffset OpenedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public int CountdownMs { get; private set; }
    public int RevealMs { get; private set; }

    public int Picks => Scope == DrawScope.AllTurns ? Entrants.Length : 1;

    internal static Draw Open(Committee committee, DateTimeOffset now)
    {
        var (scope, round) = committee.NextDraw();
        var secret = DrawAlgorithm.NewSecret();
        return new Draw
        {
            Id = Guid.CreateVersion7(),
            CommitteeId = committee.Id,
            Scope = scope,
            RoundNumber = round,
            Status = DrawStatus.Open,
            Secret = secret,
            Seal = DrawAlgorithm.Seal(secret),
            Entrants = [.. committee.Seats.Where(s => s.Turn is null).OrderBy(s => s.Number).Select(s => s.Id)],
            OpenedAt = now,
        };
    }

    /// <summary>A member's own randomness. Pressing again replaces it, until the draw starts.</summary>
    public void AddMark(Guid memberId, string value, DateTimeOffset now)
    {
        if (Status != DrawStatus.Open) throw Errors.DrawNotOpen();
        if (value.Length != 32 || !value.All(char.IsAsciiHexDigitLower)) throw Errors.MarkInvalid();

        var mark = _marks.SingleOrDefault(m => m.MemberId == memberId);
        if (mark is null) _marks.Add(new DrawMark(Id, memberId, value, now));
        else mark.Replace(value, now);
    }

    /// <summary>
    /// Fixes the result before the first name is shown, so a restart or a dropped connection
    /// in the middle can't change it.
    /// </summary>
    public void Begin(int countdownMs, int revealMs, DateTimeOffset now)
    {
        if (Status != DrawStatus.Open) throw Errors.DrawNotOpen();
        var mix = DrawAlgorithm.Mix(Id, Secret, Entrants, _marks.Select(m => new DrawTicketMark(m.MemberId, m.Value)));
        Order = DrawAlgorithm.Shuffle(mix, Entrants);
        Status = DrawStatus.Revealing;
        StartedAt = now;
        CountdownMs = countdownMs;
        RevealMs = revealMs;
    }

    /// <summary>
    /// How many names are out by now. Worked out from the clock, so anyone who joins late or
    /// reconnects sees the same as everyone else, and nobody can ask for a name early.
    /// </summary>
    public int RevealedBy(DateTimeOffset now)
    {
        if (Status == DrawStatus.Completed) return Picks;
        if (Status != DrawStatus.Revealing || StartedAt is null) return 0;
        var sinceFirst = (now - StartedAt.Value).TotalMilliseconds - CountdownMs;
        return sinceFirst < 0 ? 0 : (int)Math.Min(Picks, Math.Floor(sinceFirst / RevealMs) + 1);
    }

    public void Complete(DateTimeOffset now)
    {
        if (Status != DrawStatus.Revealing) throw Errors.DrawNotOpen();
        if (RevealedBy(now) < Picks) throw Errors.DrawNotFinished();
        Status = DrawStatus.Completed;
        FinishedAt = now;
    }

    /// <summary>Only before it starts. The organizer never saw the secret, so cancelling can't be used to re-roll.</summary>
    internal void Cancel(DateTimeOffset now)
    {
        if (Status != DrawStatus.Open) throw Errors.DrawNotOpen();
        Status = DrawStatus.Cancelled;
        FinishedAt = now;
    }
}

public sealed class DrawMark
{
    private DrawMark() { }

    internal DrawMark(Guid drawId, Guid memberId, string value, DateTimeOffset now)
    {
        DrawId = drawId;
        MemberId = memberId;
        Value = value;
        AddedAt = now;
    }

    public Guid DrawId { get; private set; }
    public Guid MemberId { get; private set; }
    public string Value { get; private set; } = "";
    public DateTimeOffset AddedAt { get; private set; }

    internal void Replace(string value, DateTimeOffset now)
    {
        Value = value;
        AddedAt = now;
    }
}
