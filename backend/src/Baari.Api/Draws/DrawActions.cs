using Baari.Api.Committees;
using Baari.Domain;
using Baari.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Draws;

public sealed record MarkView(Guid MemberId, string Value);

/// <param name="Secret">Null until the draw is completed.</param>
/// <param name="Revealed">The names that are out so far, in turn order. Never more than that.</param>
/// <param name="NextInMs">Milliseconds until the next name. Relative, so a phone with a wrong clock still counts down right.</param>
public sealed record DrawView(
    Guid Id,
    Guid CommitteeId,
    DrawScope Scope,
    int? Round,
    DrawStatus Status,
    string Seal,
    string? Secret,
    IReadOnlyList<Guid> Entrants,
    IReadOnlyList<MarkView> Marks,
    IReadOnlyList<Guid> Revealed,
    int Picks,
    int? NextInMs,
    int RevealMs,
    DateTimeOffset OpenedAt,
    DateTimeOffset? FinishedAt)
{
    public static DrawView From(Draw draw, DateTimeOffset now)
    {
        var revealed = draw.RevealedBy(now);
        var next = draw.Status == DrawStatus.Revealing && revealed < draw.Picks
            ? draw.StartedAt!.Value.AddMilliseconds(draw.CountdownMs + (double)draw.RevealMs * revealed) - now
            : (TimeSpan?)null;
        return new DrawView(draw.Id, draw.CommitteeId, draw.Scope, draw.RoundNumber, draw.Status, draw.Seal,
            draw.Status == DrawStatus.Completed ? draw.Secret : null,
            draw.Entrants,
            [.. draw.Marks.OrderBy(m => m.AddedAt).Select(m => new MarkView(m.MemberId, m.Value))],
            [.. draw.Order.Take(revealed)],
            draw.Picks,
            next is null ? null : (int)Math.Max(0, next.Value.TotalMilliseconds),
            draw.RevealMs, draw.OpenedAt, draw.FinishedAt);
    }
}

public sealed class DrawTiming
{
    /// <summary>From pressing start to the first name.</summary>
    public int CountdownMs { get; set; } = 5000;

    /// <summary>Between names. Without a value it depends on how many there are.</summary>
    public int? RevealMs { get; set; }

    /// <summary>A small group gets about 3 seconds per name; fifty people don't have to wait three minutes.</summary>
    public int RevealFor(int picks) => RevealMs ?? Math.Clamp(36_000 / Math.Max(1, picks), 1500, 3000);
}

public sealed class DrawActions(AppDb db, CommitteeWork work, DrawRunner runner, DrawTiming timing, TimeProvider time)
{
    public Task<Guid> OpenAsync(Guid id, Guid userId, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        var draw = change.Committee.OpenDraw(change.Now);
        db.Draws.Add(draw);
        // The seal goes into the permanent record before anyone adds a mark, which proves the secret was already chosen.
        change.Record("draw.opened", new
        {
            draw = draw.Id,
            round = draw.RoundNumber,
            seal = draw.Seal,
            entrants = draw.Entrants.Select(seat => new { seat, name = NameOf(change.Committee, seat) }),
        });
        change.TellEveryone("draw.open", ("round", draw.RoundNumber), ("drawId", draw.Id));
        return Task.FromResult(draw.Id);
    }, ct);

    public async Task MarkAsync(Guid id, Guid drawId, Guid userId, string value, CancellationToken ct)
    {
        await work.ChangeAsync(id, userId, async change =>
        {
            var draw = await FindAsync(id, drawId, ct);
            draw.AddMark(change.Me!.Id, value, change.Now);
        }, ct);
        await runner.BroadcastAsync(drawId, ct);
    }

    public async Task StartAsync(Guid id, Guid drawId, Guid userId, CancellationToken ct)
    {
        await work.ChangeAsync(id, userId, async change =>
        {
            change.RequireOrganizer();
            var draw = await FindAsync(id, drawId, ct);
            draw.Begin(timing.CountdownMs, timing.RevealFor(draw.Picks), change.Now);
        }, ct);
        runner.Follow(drawId);
    }

    public async Task CancelAsync(Guid id, Guid drawId, Guid userId, CancellationToken ct)
    {
        await work.ChangeAsync(id, userId, async change =>
        {
            change.RequireOrganizer();
            change.Committee.CancelDraw(await FindAsync(id, drawId, ct), change.Now);
            change.Record("draw.cancelled", new { draw = drawId });
        }, ct);
        await runner.BroadcastAsync(drawId, ct);
    }

    /// <summary>Runs once the last name is out: gives out the turns and publishes everything needed to check the draw.</summary>
    public async Task FinishAsync(Guid id, Guid drawId, CancellationToken ct) => await work.SystemAsync(id, async change =>
    {
        var draw = await FindAsync(id, drawId, ct);
        if (draw.Status != DrawStatus.Revealing) return false;
        draw.Complete(change.Now);
        change.Committee.ApplyDraw(draw, change.Now);

        change.Record("draw.completed", new
        {
            draw = draw.Id,
            round = draw.RoundNumber,
            secret = draw.Secret,
            marks = draw.Marks.OrderBy(m => m.MemberId).Select(m => new { member = m.MemberId, name = change.Committee.GetMember(m.MemberId).Name, value = m.Value }),
            order = draw.Order.Take(draw.Picks).Select(seat => new { seat, name = NameOf(change.Committee, seat) }),
        });

        if (draw.Scope == DrawScope.AllTurns)
        {
            CommitteeActions.Announce(change, settledRounds: 0);
        }
        else
        {
            var picked = change.Committee.HolderOf(change.Committee.GetSeat(draw.Order[0]));
            change.TellEveryone("draw.picked", ("round", draw.RoundNumber), ("member", picked.Name));
        }

        return true;
    }, ct);

    public async Task<DrawView> ViewAsync(Guid id, Guid drawId, CancellationToken ct) =>
        DrawView.From(await db.Draws.AsNoTracking().Include(d => d.Marks)
            .SingleOrDefaultAsync(d => d.Id == drawId && d.CommitteeId == id, ct) ?? throw Errors.NotFound(), time.GetUtcNow());

    private async Task<Draw> FindAsync(Guid id, Guid drawId, CancellationToken ct) =>
        await db.Draws.Include(d => d.Marks).SingleOrDefaultAsync(d => d.Id == drawId && d.CommitteeId == id, ct) ?? throw Errors.NotFound();

    private static string NameOf(Committee committee, Guid seatId) => committee.HolderOf(committee.GetSeat(seatId)).Name;
}
