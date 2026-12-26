using Baari.Domain;
using Baari.Infrastructure;
using Baari.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Committees;

public sealed record DashboardView(IReadOnlyList<CommitteeCard> Committees, IReadOnlyList<Todo> Todos);

public sealed record CommitteeCard(
    Guid Id,
    string Name,
    CommitteeStatus Status,
    bool IsOrganizer,
    bool Waiting,
    long Amount,
    long Pot,
    Frequency Frequency,
    int People,
    int Rounds,
    int? Round,
    DateOnly? DueDate,
    string? Receiver,
    bool ReceiverIsMe,
    int Paid,
    int InReview,
    int Late,
    int Paying,
    InstallmentState? MyState,
    int? MyNextTurn,
    DateOnly? MyNextTurnDate);

/// <summary>One thing this person has to do, with enough detail to say it in a sentence and link to it.</summary>
public sealed record Todo(
    string Kind,
    Guid CommitteeId,
    string Committee,
    int? Round = null,
    long? Amount = null,
    string? Person = null,
    DateOnly? Date = null,
    int? Count = null,
    Guid? DrawId = null);

public sealed class Dashboard(AppDb db, PakistanClock clock)
{
    public async Task<DashboardView> ForAsync(Guid userId, CancellationToken ct)
    {
        var today = clock.Today;
        var committees = await db.CommitteesWithParts.AsNoTracking()
            .Where(c => c.Members.Any(m => m.UserId == userId))
            .ToListAsync(ct);
        var ids = committees.Select(c => c.Id).ToList();
        var installments = (await db.Installments.AsNoTracking().Where(i => ids.Contains(i.CommitteeId)).ToListAsync(ct)).ToLookup(i => i.CommitteeId);
        var sentBack = (await (
            from submission in db.Submissions
            join installment in db.Installments on submission.InstallmentId equals installment.Id
            join member in db.Members on installment.MemberId equals member.Id
            where ids.Contains(submission.CommitteeId) && member.UserId == userId
                && installment.Status == InstallmentStatus.Due && submission.Status == SubmissionStatus.SentBack
            select submission.InstallmentId).Distinct().ToListAsync(ct)).ToHashSet();
        var swaps = (await db.Swaps.AsNoTracking()
            .Where(s => ids.Contains(s.CommitteeId) && (s.Status == SwapStatus.AwaitingMember || s.Status == SwapStatus.AwaitingOrganizer))
            .ToListAsync(ct)).ToLookup(s => s.CommitteeId);

        var cards = new List<CommitteeCard>();
        var todos = new List<(int Order, DateOnly Date, Todo Todo)>();
        foreach (var committee in committees)
        {
            var me = committee.Members.Single(m => m.UserId == userId);
            // A request nobody answered means nothing any more once the committee is over.
            if (me.Status == MemberStatus.Requested && committee.Status is CommitteeStatus.Completed or CommitteeStatus.Cancelled) continue;
            var isOrganizer = committee.OrganizerId == userId;
            var current = committee.CurrentRound;
            var all = installments[committee.Id].ToList();
            cards.Add(Card(committee, me, isOrganizer, current, all, today));
            if (me.Status != MemberStatus.Active || committee.Status == CommitteeStatus.Cancelled) continue;

            var rounds = committee.Rounds.ToDictionary(r => r.Id);
            void Add(int order, string kind, Todo details, DateOnly? date = null) =>
                todos.Add((order, date ?? today, details with { Kind = kind, CommitteeId = committee.Id, Committee = committee.Name }));
            var blank = new Todo("", Guid.Empty, "");

            foreach (var mine in all.Where(i => i.MemberId == me.Id && i.Status == InstallmentStatus.Due))
            {
                var round = rounds[mine.RoundId];
                var state = mine.StateOn(today, round.DueDate, committee.GraceDays);
                var details = blank with { Round = round.Number, Amount = mine.Amount, Date = round.DueDate };
                if (sentBack.Contains(mine.Id)) Add(0, "resend", details, round.DueDate);
                else if (state == InstallmentState.Late) Add(0, "pay_late", details, round.DueDate);
                else if (state == InstallmentState.Due) Add(2, "pay", details, round.DueDate);
            }

            if (committee.OpenDrawId is { } drawId) Add(1, "join_draw", blank with { DrawId = drawId });
            // An organizer who gets the pot has already said so by recording it.
            foreach (var round in rounds.Values.Where(r => !isOrganizer && r.Payout is { ConfirmedAt: null, Problem: null } p && p.MemberId == me.Id))
                Add(1, "confirm_pot", blank with { Round = round.Number, Amount = round.Payout!.Amount });
            foreach (var swap in swaps[committee.Id].Where(s => s.Status == SwapStatus.AwaitingMember && committee.GetSeat(s.ToSeatId).MemberId == me.Id))
                Add(1, "answer_swap", blank with { Person = committee.HolderOf(committee.GetSeat(swap.FromSeatId)).Name });

            if (!isOrganizer) continue;

            var asking = committee.Members.Count(m => m.Status == MemberStatus.Requested);
            if (asking > 0) Add(1, "answer_requests", blank with { Count = asking });
            var toReview = all.Count(i => i.Status == InstallmentStatus.InReview);
            if (toReview > 0) Add(1, "review", blank with { Count = toReview });
            var late = all.Where(i => i.MemberId != me.Id && i.StateOn(today, rounds[i.RoundId].DueDate, committee.GraceDays) == InstallmentState.Late).ToList();
            if (late.Count > 0) Add(1, "chase_late", blank with { Count = late.Count, Round = late.Min(i => rounds[i.RoundId].Number) });
            foreach (var round in rounds.Values.Where(r => r.Payout is { ConfirmedAt: null, Problem: not null }))
                Add(0, "pot_problem", blank with { Round = round.Number, Person = committee.GetMember(round.Payout!.MemberId).Name });
            var toApprove = swaps[committee.Id].Count(s => s.Status == SwapStatus.AwaitingOrganizer);
            if (toApprove > 0) Add(1, "approve_swap", blank with { Count = toApprove });

            if (committee.Status != CommitteeStatus.Active || current is null) continue;
            var receiver = committee.ReceiverOf(current);
            if (receiver is null && committee.OpenDrawId is null && today >= current.DueDate.AddDays(-7))
                Add(2, "open_draw", blank with { Round = current.Number, Date = current.DueDate }, current.DueDate);
            if (receiver is not null && all.Where(i => i.RoundId == current.Id).All(i => i.Status == InstallmentStatus.Paid))
                Add(1, "give_pot", blank with { Round = current.Number, Amount = committee.Pot, Person = committee.HolderOf(receiver).Name });
        }

        return new DashboardView(
            [.. cards.OrderBy(c => c.Status switch { CommitteeStatus.Active => 0, CommitteeStatus.Forming => 1, _ => 2 }).ThenBy(c => c.DueDate).ThenBy(c => c.Name)],
            [.. todos.OrderBy(t => t.Order).ThenBy(t => t.Date).Select(t => t.Todo)]);
    }

    private static CommitteeCard Card(Committee committee, Member me, bool isOrganizer, Round? current, List<Installment> all, DateOnly today)
    {
        var active = me.Status == MemberStatus.Active;
        var inRound = current is null ? [] : all.Where(i => i.RoundId == current.Id).ToList();
        var mine = inRound.SingleOrDefault(i => i.MemberId == me.Id);
        var receiver = current is null ? null : committee.ReceiverOf(current);
        var myNext = committee.Rounds.Where(r => r.Payout is null)
            .Where(r => committee.ReceiverOf(r)?.MemberId == me.Id).MinBy(r => r.Number);
        return new CommitteeCard(
            committee.Id, committee.Name, committee.Status, isOrganizer, Waiting: !active,
            committee.Amount, committee.Pot, committee.Frequency,
            committee.Members.Count(m => m.Status == MemberStatus.Active && committee.SharesOf(m.Id) > 0),
            committee.Seats.Count, current?.Number, current?.DueDate ?? (committee.Status == CommitteeStatus.Forming ? committee.FirstDueDate : null),
            receiver is null ? null : committee.HolderOf(receiver).Name, receiver?.MemberId == me.Id,
            inRound.Count(i => i.Status == InstallmentStatus.Paid), inRound.Count(i => i.Status == InstallmentStatus.InReview),
            inRound.Count(i => StateOf(i) == InstallmentState.Late), inRound.Count,
            mine is null ? null : StateOf(mine), myNext?.Number, myNext?.DueDate);

        InstallmentState StateOf(Installment i) => i.StateOn(today, current!.DueDate, committee.GraceDays);
    }
}
