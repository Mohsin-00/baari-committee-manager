using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baari.Api.Auth;
using Baari.Api.Committees;
using Baari.Domain;
using Baari.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using static Baari.Api.Committees.CommitteeEndpoints;

namespace Baari.Api.Swaps;

public sealed record SwapRequestBody(Guid FromSeatId, Guid ToSeatId, [StringLength(300, ErrorMessage = "too_long")] string? Note);

/// <summary>
/// Trading turns: one member asks, the other agrees, and the organizer approves. Someone without an
/// account can't press a button, so the organizer speaks for them and the record shows that.
/// </summary>
public sealed class SwapActions(AppDb db, CommitteeWork work)
{
    public Task AskAsync(Guid id, Guid userId, SwapRequestBody request, CancellationToken ct) => work.ChangeAsync(id, userId, async change =>
    {
        var committee = change.Committee;
        var (from, to) = (committee.GetSeat(request.FromSeatId), committee.GetSeat(request.ToSeatId));
        var (asker, other) = (committee.HolderOf(from), committee.HolderOf(to));
        if (asker.Id != change.Me!.Id && !(change.IsOrganizer && !asker.HasAccount)) throw Errors.NotYours();
        committee.RequireSwappable(from, to);

        Guid[] seats = [from.Id, to.Id];
        if (await db.Swaps.AnyAsync(s => s.CommitteeId == id && (s.Status == SwapStatus.AwaitingMember || s.Status == SwapStatus.AwaitingOrganizer)
                && (seats.Contains(s.FromSeatId) || seats.Contains(s.ToSeatId)), ct))
            throw Errors.SwapAlreadyAsked();

        var othersCall = other.HasAccount && other.Id != change.Me.Id;
        var swap = new SwapRequest(id, from, to, userId, request.Note, needsMember: othersCall, change.Now);
        db.Swaps.Add(swap);
        change.Record("swap.asked", Line(asker, from, other, to));
        if (othersCall) change.Tell(other, "swap.asked", ("member", asker.Name), ("theirTurn", from.Turn), ("yourTurn", to.Turn));
        else NextStep(change, swap, from, to);
    }, ct);

    public Task AcceptAsync(Guid id, Guid swapId, Guid userId, CancellationToken ct) => work.ChangeAsync(id, userId, async change =>
    {
        var (swap, from, to) = await FindAsync(change, swapId, ct);
        if (to.MemberId != change.Me!.Id) throw Errors.NotYours();
        change.Committee.RequireSwappable(from, to);
        swap.Accept(change.Now);
        change.Record("swap.accepted", Line(change.Committee.HolderOf(from), from, change.Committee.HolderOf(to), to));
        NextStep(change, swap, from, to);
    }, ct);

    public Task ApproveAsync(Guid id, Guid swapId, Guid userId, CancellationToken ct) => work.ChangeAsync(id, userId, async change =>
    {
        change.RequireOrganizer();
        var (swap, from, to) = await FindAsync(change, swapId, ct);
        Finish(change, swap, from, to);
    }, ct);

    /// <summary>The asker takes it back, the other member says no, or the organizer refuses.</summary>
    public Task CloseAsync(Guid id, Guid swapId, Guid userId, CancellationToken ct) => work.ChangeAsync(id, userId, async change =>
    {
        var (swap, from, to) = await FindAsync(change, swapId, ct);
        var (asker, other) = (change.Committee.HolderOf(from), change.Committee.HolderOf(to));
        if (asker.Id == change.Me!.Id || swap.RequestedByUserId == userId)
        {
            swap.Cancel(change.Now);
            change.Record("swap.cancelled", Line(asker, from, other, to));
            return;
        }

        if (other.Id != change.Me.Id && !change.IsOrganizer) throw Errors.NotYours();
        swap.Decline(change.Now);
        change.Record("swap.declined", Line(asker, from, other, to));
        change.Tell(asker, "swap.declined", ("member", change.Me.Name));
    }, ct);

    /// <summary>
    /// A swap can't happen any more once one of its pots is handed over or the committee is cancelled. Left open,
    /// it would offer a button that can only fail and keep both turns from being swapped with someone else.
    /// </summary>
    public static async Task DropImpossibleAsync(AppDb db, Change change, CancellationToken ct)
    {
        var committee = change.Committee;
        var open = await db.Swaps.Where(s => s.CommitteeId == committee.Id && (s.Status == SwapStatus.AwaitingMember || s.Status == SwapStatus.AwaitingOrganizer)).ToListAsync(ct);
        foreach (var swap in open)
        {
            var (from, to) = (committee.GetSeat(swap.FromSeatId), committee.GetSeat(swap.ToSeatId));
            if (committee.StillAhead(from) && committee.StillAhead(to)) continue;
            swap.Cancel(change.Now);
            if (committee.Status == CommitteeStatus.Cancelled) continue; // Everybody hears about that already.
            var (asker, other) = (committee.HolderOf(from), committee.HolderOf(to));
            change.Record("swap.dropped", Line(asker, from, other, to));
            change.Tell(asker, "swap.dropped", ("member", other.Name));
        }
    }

    /// <summary>When the organizer is one of the two, asking them to approve their own swap adds nothing.</summary>
    private static void NextStep(Change change, SwapRequest swap, Seat from, Seat to)
    {
        var (asker, other) = (change.Committee.HolderOf(from), change.Committee.HolderOf(to));
        var organizerId = change.Committee.OrganizerId;
        if (change.IsOrganizer || asker.UserId == organizerId || other.UserId == organizerId) Finish(change, swap, from, to);
        else change.TellOrganizer(other.HasAccount ? "swap.review" : "swap.review_for", ("from", asker.Name), ("to", other.Name));
    }

    private static void Finish(Change change, SwapRequest swap, Seat from, Seat to)
    {
        var (asker, other) = (change.Committee.HolderOf(from), change.Committee.HolderOf(to));
        var line = Line(asker, from, other, to);
        change.Committee.SwapTurns(from, to);
        swap.Approve(change.Now);
        change.Record("swap.done", line);
        foreach (var (member, seat) in new[] { (asker, from), (other, to) })
            change.Tell(member, "swap.done", ("turn", seat.Turn), ("date", change.Committee.Rounds.Single(r => r.Number == seat.Turn).DueDate));
    }

    private async Task<(SwapRequest, Seat, Seat)> FindAsync(Change change, Guid swapId, CancellationToken ct)
    {
        var swap = await db.Swaps.SingleOrDefaultAsync(s => s.Id == swapId && s.CommitteeId == change.Committee.Id, ct) ?? throw Errors.NotFound();
        if (!swap.IsOpen) throw Errors.SwapAnswered();
        return (swap, change.Committee.GetSeat(swap.FromSeatId), change.Committee.GetSeat(swap.ToSeatId));
    }

    private static object Line(Member asker, Seat from, Member other, Seat to) =>
        new { from = asker.Name, fromTurn = from.Turn, to = other.Name, toTurn = to.Turn };
}

public static class SwapEndpoints
{
    public static void MapSwaps(this IEndpointRouteBuilder api)
    {
        var swaps = api.MapGroup("/committees/{id:guid}/swaps").RequireAuthorization().WithTags("Swaps");

        swaps.MapPost("/", (Guid id, SwapRequestBody request, ClaimsPrincipal user, SwapActions actions, CancellationToken ct) =>
            Done(actions.AskAsync(id, user.Id(), request, ct)));

        swaps.MapPost("/{swapId:guid}/accept", (Guid id, Guid swapId, ClaimsPrincipal user, SwapActions actions, CancellationToken ct) =>
            Done(actions.AcceptAsync(id, swapId, user.Id(), ct)));

        swaps.MapPost("/{swapId:guid}/approve", (Guid id, Guid swapId, ClaimsPrincipal user, SwapActions actions, CancellationToken ct) =>
            Done(actions.ApproveAsync(id, swapId, user.Id(), ct)));

        swaps.MapPost("/{swapId:guid}/close", (Guid id, Guid swapId, ClaimsPrincipal user, SwapActions actions, CancellationToken ct) =>
            Done(actions.CloseAsync(id, swapId, user.Id(), ct)));
    }
}
