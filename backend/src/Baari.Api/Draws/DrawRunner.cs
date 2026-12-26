using System.Threading.Channels;
using Baari.Api.Common;
using Baari.Domain;
using Baari.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Draws;

/// <summary>
/// Plays a started draw to everyone at once. The result is already saved, so this only decides when
/// each name is shown. After a restart it picks up any draw that was still running.
/// </summary>
public sealed class DrawRunner(IServiceScopeFactory scopes, LiveUpdates live, TimeProvider time, ILogger<DrawRunner> logger) : BackgroundService
{
    private readonly Channel<Guid> _started = Channel.CreateUnbounded<Guid>();

    public void Follow(Guid drawId) => _started.Writer.TryWrite(drawId);

    public async Task BroadcastAsync(Guid drawId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        if (await LoadAsync(scope, drawId, ct) is var (draw, accounts)) await live.DrawChangedAsync(accounts, DrawView.From(draw, time.GetUtcNow()));
    }

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        await using (var scope = scopes.CreateAsyncScope())
        {
            var unfinished = await scope.ServiceProvider.GetRequiredService<AppDb>().Draws
                .Where(d => d.Status == DrawStatus.Revealing).Select(d => d.Id).ToListAsync(stopping);
            foreach (var drawId in unfinished) Follow(drawId);
        }

        await foreach (var drawId in _started.Reader.ReadAllAsync(stopping)) _ = PlayAsync(drawId, stopping);
    }

    private async Task PlayAsync(Guid drawId, CancellationToken stopping)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (await LoadAsync(scope, drawId, stopping) is not var (draw, accounts)) return;

            var now = time.GetUtcNow();
            await live.DrawChangedAsync(accounts, DrawView.From(draw, now));
            for (var next = draw.RevealedBy(now); next < draw.Picks; next++)
            {
                await WaitUntilAsync(draw.StartedAt!.Value.AddMilliseconds(draw.CountdownMs + (double)draw.RevealMs * next), stopping);
                await live.DrawChangedAsync(accounts, DrawView.From(draw, time.GetUtcNow()));
            }

            // Let the last name sink in before the page moves on to the result.
            await Task.Delay(Math.Min(draw.RevealMs, 2000), stopping);
            await scope.ServiceProvider.GetRequiredService<DrawActions>().FinishAsync(draw.CommitteeId, drawId, stopping);
            await BroadcastAsync(drawId, stopping);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // The server is stopping. The next start continues from here.
        }
        catch (Exception e)
        {
            logger.LogError(e, "Draw {DrawId} stopped early. It continues at the next start.", drawId);
        }
    }

    private async Task WaitUntilAsync(DateTimeOffset moment, CancellationToken ct)
    {
        // A timer may fire a few milliseconds early, which would announce a name that isn't out yet.
        while (moment - time.GetUtcNow() is { Ticks: > 0 } left) await Task.Delay(left + TimeSpan.FromMilliseconds(5), ct);
    }

    private static async Task<(Draw, List<Guid>)?> LoadAsync(AsyncServiceScope scope, Guid drawId, CancellationToken ct)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var draw = await db.Draws.AsNoTracking().Include(d => d.Marks).SingleOrDefaultAsync(d => d.Id == drawId, ct);
        if (draw is null) return null;
        var accounts = await db.Members.Where(m => m.CommitteeId == draw.CommitteeId && m.UserId != null && m.Status == MemberStatus.Active)
            .Select(m => m.UserId!.Value).ToListAsync(ct);
        return (draw, accounts);
    }
}
