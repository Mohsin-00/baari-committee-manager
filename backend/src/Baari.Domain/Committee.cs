namespace Baari.Domain;

/// <param name="Amount">Rupees per share per round. Whole rupees, because committees never use paisa.</param>
public sealed record CommitteeTerms(
    string Name,
    string? Note,
    long Amount,
    Frequency Frequency,
    DateOnly FirstDueDate,
    int GraceDays,
    int RemindDaysBefore,
    TurnMethod TurnMethod);

public sealed class Committee
{
    public const int MinSeats = 2;
    public const int MaxSeats = 50;

    private readonly List<Member> _members = [];
    private readonly List<Seat> _seats = [];
    private readonly List<Round> _rounds = [];

    private Committee() { }

    public Guid Id { get; private set; }
    public Guid OrganizerId { get; private set; }
    public string Name { get; private set; } = "";
    public string? Note { get; private set; }
    public long Amount { get; private set; }
    public Frequency Frequency { get; private set; }
    public DateOnly FirstDueDate { get; private set; }

    /// <summary>Days after the due date before a payment counts as late.</summary>
    public int GraceDays { get; private set; }
    public int RemindDaysBefore { get; private set; }
    public TurnMethod TurnMethod { get; private set; }
    public CommitteeStatus Status { get; private set; }

    /// <summary>Goes in the link for the family group. Opening it only asks to join.</summary>
    public string InviteCode { get; private set; } = "";

    /// <summary>Set while the read-only link is on. Anyone with it can see the record but change nothing.</summary>
    public string? ShareToken { get; private set; }

    /// <summary>Set while a draw is open or revealing. Members and shares can't change under it.</summary>
    public Guid? OpenDrawId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }

    public IReadOnlyList<Member> Members => _members;
    public IReadOnlyList<Seat> Seats => _seats;
    public IReadOnlyList<Round> Rounds => _rounds;

    /// <summary>
    /// What the receiver gets. Everyone pays in every round, including the receiver,
    /// so it is always the full amount for every share.
    /// </summary>
    public long Pot => Amount * _seats.Count;

    /// <summary>The first round whose pot hasn't been handed over, or null when all are done.</summary>
    public Round? CurrentRound => _rounds.Where(r => r.Payout is null).MinBy(r => r.Number);

    public static Committee Create(User organizer, CommitteeTerms terms, int organizerShares, DateTimeOffset now)
    {
        var committee = new Committee
        {
            Id = Guid.CreateVersion7(),
            OrganizerId = organizer.Id,
            Status = CommitteeStatus.Forming,
            InviteCode = Hashing.RandomCode(8),
            CreatedAt = now,
        };
        committee.SetTerms(terms, now);
        var member = committee.AddMember(organizer.Name, organizer.Phone, organizerShares, now);
        member.LinkTo(organizer.Id, organizer.Phone);
        return committee;
    }

    public Member? MemberOf(Guid userId) =>
        _members.SingleOrDefault(m => m.UserId == userId && m.Status == MemberStatus.Active);

    public Member GetMember(Guid memberId) => _members.SingleOrDefault(m => m.Id == memberId) ?? throw Errors.NotFound();

    public Seat GetSeat(Guid seatId) => _seats.SingleOrDefault(s => s.Id == seatId) ?? throw Errors.NotFound();

    public Member HolderOf(Seat seat) => GetMember(seat.MemberId);

    public int SharesOf(Guid memberId) => _seats.Count(s => s.MemberId == memberId);

    public Seat? ReceiverOf(Round round) => _seats.SingleOrDefault(s => s.Turn == round.Number);

    // ── Before it starts ───────────────────────────────────────────────

    public void UpdateTerms(CommitteeTerms terms, DateTimeOffset now)
    {
        RequireForming();
        SetTerms(terms, now);
        Renumber();
    }

    /// <summary>The few things that can still change while the committee runs.</summary>
    public void UpdateDetails(string name, string? note, int remindDaysBefore)
    {
        RequireOpen();
        Name = name.Trim();
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RemindDaysBefore = remindDaysBefore;
    }

    public Member AddMember(string name, string? phone, int shares, DateTimeOffset now)
    {
        RequireForming();
        var member = Member.Listed(Id, name, phone, now);
        _members.Add(member);
        SetShares(member, shares);
        return member;
    }

    /// <summary>Whether the group link still leads anywhere. After the start only people on the list can use it.</summary>
    public bool TakesRequests => Status switch
    {
        CommitteeStatus.Forming => OpenDrawId is null,
        CommitteeStatus.Active => _members.Any(m => m is { Status: MemberStatus.Active, HasAccount: false }),
        _ => false,
    };

    /// <summary>Someone opened the group link. They hold no share until the organizer lets them in.</summary>
    public Member AskToJoin(User user, DateTimeOffset now)
    {
        if (!TakesRequests) RequireForming();
        if (_members.Any(m => m.UserId == user.Id)) throw Errors.AlreadyMember();
        var member = Member.Asking(Id, user, now);
        _members.Add(member);
        return member;
    }

    public void AcceptRequest(Member member, int shares)
    {
        RequireForming();
        if (member.Status != MemberStatus.Requested) throw Errors.NotRequested();
        member.Accept();
        SetShares(member, shares);
    }

    /// <summary>
    /// The organizer knows who is asking: somebody already on the list. They take over that place with its
    /// shares and payments, instead of being in the committee twice.
    /// </summary>
    public void MatchRequest(Member request, Member listed)
    {
        RequireOpen();
        if (request.Status != MemberStatus.Requested) throw Errors.NotRequested();
        if (listed.Status != MemberStatus.Active) throw Errors.NotFound();
        listed.LinkTo(request.UserId!.Value, request.Phone);
        _members.Remove(request);
    }

    /// <summary>
    /// A listed member takes over their own place with their personal link. Works at any time, because
    /// people often make an account only after the committee has started.
    /// </summary>
    public void Claim(Member member, User user)
    {
        RequireOpen();
        if (MemberOf(user.Id) is not null) throw Errors.AlreadyMember();
        member.LinkTo(user.Id, user.Phone);
        // They may have asked with the group link first. Their own link answers that.
        _members.RemoveAll(m => m.UserId == user.Id && m.Status == MemberStatus.Requested);
    }

    public void Unlink(Member member)
    {
        RequireOpen();
        if (member.UserId == OrganizerId) throw Errors.OrganizerStays();
        member.Unlink();
    }

    public void SetShares(Member member, int shares)
    {
        RequireForming();
        ArgumentOutOfRangeException.ThrowIfNegative(shares);

        var own = _seats.Where(s => s.MemberId == member.Id).OrderBy(s => s.Number).ToList();
        if (_seats.Count - own.Count + shares > MaxSeats) throw Errors.TooManySeats();

        foreach (var extra in own.Skip(shares)) _seats.Remove(extra);
        for (var i = own.Count; i < shares; i++) _seats.Add(new Seat(Id, member.Id, int.MaxValue));
        Renumber();
    }

    public void RemoveMember(Member member)
    {
        if (member.Status == MemberStatus.Requested) RequireOpen();
        else RequireForming();
        if (member.UserId == OrganizerId) throw Errors.OrganizerStays();
        _seats.RemoveAll(s => s.MemberId == member.Id);
        _members.Remove(member);
        Renumber();
    }

    public void SetOrder(IReadOnlyList<Guid> seatIds)
    {
        RequireForming();
        if (TurnMethod != TurnMethod.Fixed) throw Errors.DrawDecidesOrder();
        if (seatIds.Count != _seats.Count || !seatIds.ToHashSet().SetEquals(_seats.Select(s => s.Id))) throw Errors.OrderIncomplete();
        for (var i = 0; i < seatIds.Count; i++) GetSeat(seatIds[i]).Turn = i + 1;
    }

    // ── Starting ───────────────────────────────────────────────────────

    /// <param name="settledRounds">
    /// Rounds already finished in a notebook before moving here. They're marked as carried over,
    /// so a family can switch in the middle of a running committee.
    /// </param>
    public void Start(DateTimeOffset now, int settledRounds = 0)
    {
        RequireReadyToStart();
        if (TurnMethod == TurnMethod.DrawOnce && _seats.Any(s => s.Turn is null)) throw Errors.DrawDecidesOrder();
        if (settledRounds != 0 && (TurnMethod != TurnMethod.Fixed || settledRounds < 0 || settledRounds >= _seats.Count))
            throw Errors.SettledRoundsInvalid();

        var paying = _members.Where(m => SharesOf(m.Id) > 0).OrderBy(m => m.Id).ToList();
        for (var number = 1; number <= _seats.Count; number++)
        {
            var round = new Round(Id, number, Schedule.DueDate(FirstDueDate, Frequency, number));
            foreach (var member in paying) round.AddInstallment(member.Id, Amount * SharesOf(member.Id));
            if (number <= settledRounds) round.CarryOver(ReceiverOf(round)!, Pot, now);
            _rounds.Add(round);
        }

        Status = CommitteeStatus.Active;
        StartedAt = now;
    }

    // ── Draws ──────────────────────────────────────────────────────────

    /// <summary>What the next draw decides, or an error when no draw is due.</summary>
    public (DrawScope Scope, int? Round) NextDraw()
    {
        switch (TurnMethod)
        {
            case TurnMethod.DrawOnce:
                RequireReadyToStart();
                return (DrawScope.AllTurns, null);
            case TurnMethod.DrawEachRound:
                RequireRunning();
                var round = CurrentRound ?? throw Errors.NotRunning();
                return ReceiverOf(round) is null ? (DrawScope.OneTurn, round.Number) : throw Errors.DrawNotNeeded();
            default:
                throw Errors.DrawNotUsed();
        }
    }

    public Draw OpenDraw(DateTimeOffset now)
    {
        if (OpenDrawId is not null) throw Errors.DrawAlreadyOpen();
        var draw = Draw.Open(this, now);
        OpenDrawId = draw.Id;
        return draw;
    }

    public void CancelDraw(Draw draw, DateTimeOffset now)
    {
        draw.Cancel(now);
        OpenDrawId = null;
    }

    /// <summary>Gives out the turns a finished draw decided.</summary>
    public void ApplyDraw(Draw draw, DateTimeOffset now)
    {
        if (draw.Status != DrawStatus.Completed) throw Errors.DrawNotFinished();
        OpenDrawId = null;
        if (draw.Scope == DrawScope.AllTurns)
        {
            for (var i = 0; i < draw.Order.Length; i++) GetSeat(draw.Order[i]).Turn = i + 1;
            // Starting right away leaves no moment to throw away an order somebody doesn't like.
            Start(now);
            return;
        }

        GetSeat(draw.Order[0]).Turn = draw.RoundNumber;
        // The last share needs no draw: only one turn is left.
        var undecided = _seats.Where(s => s.Turn is null).ToList();
        if (undecided.Count == 1) undecided[0].Turn = _rounds.Count;
    }

    // ── While it runs ──────────────────────────────────────────────────

    public Payout GivePot(Round round, Handover handover, long collected, bool acceptShort, DateOnly today, DateTimeOffset now)
    {
        RequireRunning();
        if (CurrentRound != round) throw Errors.NotCurrentRound();
        var seat = ReceiverOf(round) ?? throw Errors.NoRecipient();
        if (handover.GivenOn > today) throw Errors.PaidInFuture();
        if (collected < Pot && !acceptShort) throw Errors.PotShort();

        var payout = new Payout(round, seat, Pot, collected, handover, now);
        round.Give(payout);
        return payout;
    }

    /// <summary>Undoes the latest handover if it was recorded by mistake and the receiver hasn't confirmed it.</summary>
    public Payout TakeBackPot(Round round)
    {
        RequireRunning();
        var latest = _rounds.Where(r => r.Payout is not null).MaxBy(r => r.Number);
        if (latest is null || latest != round) throw Errors.NotGiven();
        if (round.Payout!.ConfirmedAt is not null) throw Errors.AlreadyConfirmed();
        return round.TakeBackPayout()!;
    }

    public void RequireSwappable(Seat a, Seat b)
    {
        RequireRunning();
        if (a.MemberId == b.MemberId) throw Errors.SwapSameMember();
        if (!StillAhead(a) || !StillAhead(b)) throw Errors.SwapTurnGone();
    }

    /// <summary>Its turn is decided, and the pot of that round hasn't been handed over.</summary>
    public bool StillAhead(Seat seat) => Status == CommitteeStatus.Active && _rounds.Any(r => r.Number == seat.Turn && r.Payout is null);

    public void SwapTurns(Seat a, Seat b)
    {
        RequireSwappable(a, b);
        (a.Turn, b.Turn) = (b.Turn, a.Turn);
    }

    /// <summary>
    /// A receiver says the pot isn't right or never came. If that was the last pot, the committee had
    /// already closed, so it opens again until this is settled.
    /// </summary>
    public void ReportProblem(Payout payout, string problem)
    {
        if (Status == CommitteeStatus.Cancelled) throw Errors.Closed();
        payout.ReportProblem(problem);
        Status = CommitteeStatus.Active;
        ClosedAt = null;
    }

    /// <summary>Closes the committee once every pot is handed over without a complaint and every installment is paid.</summary>
    public bool TryComplete(bool everythingPaid, DateTimeOffset now)
    {
        if (Status != CommitteeStatus.Active || CurrentRound is not null || !everythingPaid) return false;
        if (_rounds.Any(r => r.Payout?.Problem is not null)) return false;
        Status = CommitteeStatus.Completed;
        ClosedAt = now;
        return true;
    }

    public void Cancel(DateTimeOffset now)
    {
        RequireOpen();
        if (OpenDrawId is not null) throw Errors.DrawInProgress();
        Status = CommitteeStatus.Cancelled;
        ClosedAt = now;
    }

    public void SetSharing(bool enabled) => ShareToken = enabled ? ShareToken ?? Hashing.RandomCode(24) : null;

    public void RequireRunning()
    {
        if (Status != CommitteeStatus.Active) throw Errors.NotRunning();
    }

    public void RequireOpen()
    {
        if (Status is CommitteeStatus.Completed or CommitteeStatus.Cancelled) throw Errors.Closed();
    }

    public void RequireForming()
    {
        RequireOpen();
        if (Status != CommitteeStatus.Forming) throw Errors.AlreadyStarted();
        if (OpenDrawId is not null) throw Errors.DrawInProgress();
    }

    private void RequireReadyToStart()
    {
        RequireForming();
        if (_members.Any(m => m.Status == MemberStatus.Requested)) throw Errors.RequestsPending();
        if (_seats.Count < MinSeats) throw Errors.TooFewSeats();
    }

    private void SetTerms(CommitteeTerms terms, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (terms.FirstDueDate < today.AddYears(-5) || terms.FirstDueDate > today.AddYears(2)) throw Errors.DateOutOfRange();
        Name = terms.Name.Trim();
        Note = string.IsNullOrWhiteSpace(terms.Note) ? null : terms.Note.Trim();
        Amount = terms.Amount;
        Frequency = terms.Frequency;
        FirstDueDate = terms.FirstDueDate;
        GraceDays = terms.GraceDays;
        RemindDaysBefore = terms.RemindDaysBefore;
        TurnMethod = terms.TurnMethod;
    }

    /// <summary>
    /// Closes gaps after a change to the shares. With a fixed order the turns follow the list;
    /// with a draw they stay empty until it runs.
    /// </summary>
    private void Renumber()
    {
        var number = 0;
        foreach (var seat in _seats.OrderBy(s => s.Number).ToList()) seat.Number = ++number;

        var turn = 0;
        foreach (var seat in _seats.OrderBy(s => s.Turn ?? int.MaxValue).ThenBy(s => s.Number).ToList())
            seat.Turn = TurnMethod == TurnMethod.Fixed ? ++turn : null;
    }
}
