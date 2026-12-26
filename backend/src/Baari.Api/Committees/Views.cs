using Baari.Domain;

namespace Baari.Api.Committees;

/// <summary>Everything a committee's pages show, already cut down to what this viewer may see.</summary>
public sealed record CommitteeView(
    Guid Id,
    string Name,
    string? Note,
    long Amount,
    long Pot,
    Frequency Frequency,
    DateOnly FirstDueDate,
    int GraceDays,
    int RemindDaysBefore,
    TurnMethod TurnMethod,
    CommitteeStatus Status,
    string OrganizerName,
    bool IsOrganizer,
    Guid? MyMemberId,
    DateOnly Today,
    int? CurrentRound,
    string? InviteCode,
    string? ShareToken,
    Guid? OpenDrawId,
    Guid? LastDrawId,
    IReadOnlyList<MemberView> Members,
    IReadOnlyList<SeatView> Seats,
    IReadOnlyList<RoundView> Rounds,
    IReadOnlyList<InstallmentView> Installments,
    IReadOnlyList<ReviewView> Reviews,
    IReadOnlyList<SwapView> Swaps,
    RecordView Record);

/// <param name="Phone">Only the organizer gets phone numbers and personal links.</param>
public sealed record MemberView(
    Guid Id,
    string Name,
    MemberStatus Status,
    bool HasAccount,
    bool IsOrganizer,
    int Shares,
    int PaidOnTime,
    int PaidLate,
    int LateNow,
    string? Phone,
    string? ClaimCode);

public sealed record SeatView(Guid Id, Guid MemberId, int Number, int? Turn);

public sealed record RoundView(int Number, DateOnly DueDate, Guid? ReceiverSeatId, long Collected, int PaidCount, PayoutView? Payout);

public sealed record PayoutView(
    long Amount,
    long Collected,
    PaymentMethod Method,
    string? Reference,
    DateOnly GivenOn,
    bool Confirmed,
    string? Problem);

/// <param name="SentBackReason">Only for the member themselves and the organizer.</param>
/// <param name="RemindedAt">Only for the organizer.</param>
public sealed record InstallmentView(
    Guid Id,
    int Round,
    Guid MemberId,
    long Amount,
    InstallmentState State,
    int DaysLate,
    DateOnly? PaidOn,
    PaymentMethod? Method,
    string? SentBackReason,
    DateTimeOffset? RemindedAt);

/// <summary>A proof waiting for the organizer, with anything about it worth a second look.</summary>
public sealed record ReviewView(
    Guid SubmissionId,
    Guid InstallmentId,
    Guid MemberId,
    int Round,
    long Amount,
    PaymentMethod Method,
    string? Reference,
    DateOnly PaidOn,
    string? Note,
    DateTimeOffset SentAt,
    string? ProofType,
    IReadOnlyList<RepeatView> Repeats);

/// <summary>The same screenshot or transaction number was already used for another payment.</summary>
public sealed record RepeatView(bool SameFile, Guid MemberId, int Round);

public sealed record SwapView(
    Guid Id,
    Guid FromSeatId,
    Guid ToSeatId,
    string? Note,
    SwapStatus Status,
    bool CanAccept,
    bool CanApprove,
    bool CanCancel);

public sealed record RecordView(long Entries, string? LastHash);

public sealed record SubmissionView(
    Guid Id,
    bool ByOrganizer,
    PaymentMethod Method,
    string? Reference,
    DateOnly PaidOn,
    string? Note,
    SubmissionStatus Status,
    string? Reason,
    string? ProofType,
    DateTimeOffset SentAt,
    DateTimeOffset? AnsweredAt);

public sealed record LedgerEntryView(long Sequence, string Body, string PreviousHash, string Hash);
