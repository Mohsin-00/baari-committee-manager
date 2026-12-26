namespace Baari.Domain;

public sealed class Round
{
    private readonly List<Installment> _installments = [];

    private Round() { }

    internal Round(Guid committeeId, int number, DateOnly dueDate)
    {
        Id = Guid.CreateVersion7();
        CommitteeId = committeeId;
        Number = number;
        DueDate = dueDate;
    }

    public Guid Id { get; private set; }
    public Guid CommitteeId { get; private set; }
    public int Number { get; private set; }
    public DateOnly DueDate { get; private set; }
    public IReadOnlyList<Installment> Installments => _installments;

    /// <summary>Set once the pot has been handed over.</summary>
    public Payout? Payout { get; private set; }

    internal void AddInstallment(Guid memberId, long amount) =>
        _installments.Add(new Installment(CommitteeId, Id, memberId, amount));

    internal void Give(Payout payout) => Payout = payout;

    /// <summary>Marks a round that was finished in the old notebook.</summary>
    internal void CarryOver(Seat seat, long pot, DateTimeOffset now)
    {
        foreach (var installment in _installments) installment.CarryOver(DueDate);
        Payout = Payout.CarriedOver(this, seat, pot, now);
    }

    public Payout? TakeBackPayout()
    {
        var payout = Payout;
        Payout = null;
        return payout;
    }
}

public sealed record Handover(PaymentMethod Method, string? Reference, DateOnly GivenOn);

/// <summary>The pot changing hands. The organizer records it, and the receiver says whether it arrived.</summary>
public sealed class Payout
{
    private Payout() { }

    internal Payout(Round round, Seat seat, long amount, long collected, Handover handover, DateTimeOffset now)
    {
        RoundId = round.Id;
        CommitteeId = round.CommitteeId;
        SeatId = seat.Id;
        MemberId = seat.MemberId;
        Amount = amount;
        Collected = collected;
        Method = handover.Method;
        Reference = handover.Reference;
        GivenOn = handover.GivenOn;
        RecordedAt = now;
    }

    public Guid RoundId { get; private set; }
    public Guid CommitteeId { get; private set; }
    public Guid SeatId { get; private set; }
    public Guid MemberId { get; private set; }
    public long Amount { get; private set; }

    /// <summary>What had been collected at that moment. Less than the amount when the organizer covered a gap.</summary>
    public long Collected { get; private set; }
    public PaymentMethod Method { get; private set; }
    public string? Reference { get; private set; }
    public DateOnly GivenOn { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }

    /// <summary>What the receiver said is wrong, for example that the money never arrived.</summary>
    public string? Problem { get; private set; }

    internal static Payout CarriedOver(Round round, Seat seat, long pot, DateTimeOffset now) =>
        new(round, seat, pot, pot, new Handover(PaymentMethod.CarriedOver, null, round.DueDate), now) { ConfirmedAt = now };

    public void Confirm(DateTimeOffset now)
    {
        if (ConfirmedAt is not null) throw Errors.AlreadyConfirmed();
        ConfirmedAt = now;
        Problem = null;
    }

    internal void ReportProblem(string problem)
    {
        if (ConfirmedAt is not null) throw Errors.AlreadyConfirmed();
        Problem = problem.Trim();
    }
}
