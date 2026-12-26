namespace Baari.Domain;

/// <summary>Two members trading turns, for example because one has a wedding coming up.</summary>
public sealed class SwapRequest
{
    private SwapRequest() { }

    public SwapRequest(Guid committeeId, Seat from, Seat to, Guid requestedByUserId, string? note, bool needsMember, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7();
        CommitteeId = committeeId;
        FromSeatId = from.Id;
        ToSeatId = to.Id;
        RequestedByUserId = requestedByUserId;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        Status = needsMember ? SwapStatus.AwaitingMember : SwapStatus.AwaitingOrganizer;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }
    public Guid CommitteeId { get; private set; }
    public Guid FromSeatId { get; private set; }
    public Guid ToSeatId { get; private set; }
    public Guid RequestedByUserId { get; private set; }
    public string? Note { get; private set; }
    public SwapStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? AnsweredAt { get; private set; }

    public bool IsOpen => Status is SwapStatus.AwaitingMember or SwapStatus.AwaitingOrganizer;

    public void Accept(DateTimeOffset now) => Move(SwapStatus.AwaitingMember, SwapStatus.AwaitingOrganizer, now);

    public void Approve(DateTimeOffset now) => Move(SwapStatus.AwaitingOrganizer, SwapStatus.Done, now);

    public void Decline(DateTimeOffset now) => Close(SwapStatus.Declined, now);

    public void Cancel(DateTimeOffset now) => Close(SwapStatus.Cancelled, now);

    private void Move(SwapStatus from, SwapStatus to, DateTimeOffset now)
    {
        if (Status != from) throw Errors.SwapAnswered();
        Status = to;
        AnsweredAt = now;
    }

    private void Close(SwapStatus to, DateTimeOffset now)
    {
        if (!IsOpen) throw Errors.SwapAnswered();
        Status = to;
        AnsweredAt = now;
    }
}
