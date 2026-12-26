using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Baari.Api.Auth;
using Baari.Api.Committees;
using Baari.Api.Common;
using Baari.Api.Draws;
using Baari.Domain;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Baari.Api.Tests;

public class DrawTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly string[] Names = ["Ayesha", "Bilal", "Fatima", "Usman", "Hira"];

    private sealed class Watcher(HubConnection connection) : IAsyncDisposable
    {
        private readonly TaskCompletionSource<DrawView> _finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public HubConnection Connection => connection;
        public ConcurrentQueue<DrawView> Seen { get; } = new();
        public Task<DrawView> Finished => _finished.Task.WaitAsync(TimeSpan.FromSeconds(20));

        public void On(DrawView draw)
        {
            Seen.Enqueue(draw);
            if (draw.Status == DrawStatus.Completed) _finished.TrySetResult(draw);
        }

        public ValueTask DisposeAsync() => connection.DisposeAsync();
    }

    private async Task<Watcher> WatchAsync(Person person)
    {
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(app.Server.BaseAddress, "/hubs/live"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => app.Server.CreateHandler();
                options.AccessTokenProvider = () => Task.FromResult<string?>(person.Token);
            })
            .AddJsonProtocol(options => ApiJson.Configure(options.PayloadSerializerOptions))
            .Build();
        var watcher = new Watcher(connection);
        connection.On<DrawView>(nameof(ILiveClient.DrawChanged), watcher.On);
        await connection.StartAsync();
        return watcher;
    }

    private static string Mark() => Hashing.RandomHex(16);

    [Fact]
    public async Task Everyone_watches_the_same_draw_and_anyone_can_check_it()
    {
        var (id, people) = await app.NewCommitteeAsync(Names, TurnMethod.DrawOnce);
        await using var organizer = await WatchAsync(people[0]);
        await using var member = await WatchAsync(people[1]);

        var drawId = (await people[0].PostAsync<CreatedView>($"/api/committees/{id}/draws")).Id;
        var opened = await people[1].GetAsync<DrawView>($"/api/committees/{id}/draws/{drawId}");
        Assert.Null(opened.Secret);
        Assert.Equal(5, opened.Entrants.Count);
        foreach (var person in people) await person.OkAsync(HttpMethod.Put, $"/api/committees/{id}/draws/{drawId}/mark", new { value = Mark() });
        await people[0].PostAsync($"/api/committees/{id}/draws/{drawId}/start");

        var results = await Task.WhenAll(organizer.Finished, member.Finished);
        Assert.Equal(results[0].Revealed, results[1].Revealed);

        // Names only ever get added, one at a time, and the secret comes out only at the end.
        var counts = member.Seen.Where(d => d.Status == DrawStatus.Revealing).Select(d => d.Revealed.Count).ToList();
        Assert.Equal(counts.Order(), counts);
        Assert.All(member.Seen.Where(d => d.Status != DrawStatus.Completed), d => Assert.Null(d.Secret));

        // What a member's own device does to check the draw.
        var result = results[1];
        Assert.Equal(opened.Seal, Hashing.Sha256Hex(result.Secret!));
        var mix = DrawAlgorithm.Mix(result.Id, result.Secret!, result.Entrants, result.Marks.Select(m => new DrawTicketMark(m.MemberId, m.Value)));
        Assert.Equal(DrawAlgorithm.Shuffle(mix, result.Entrants), result.Revealed);

        var committee = await people[1].CommitteeAsync(id);
        Assert.Equal(CommitteeStatus.Active, committee.Status);
        Assert.Equal(result.Revealed, committee.Seats.OrderBy(s => s.Turn).Select(s => s.Id));
    }

    [Fact]
    public async Task Nobody_can_get_a_name_or_the_secret_early_by_asking_the_api()
    {
        var (id, people) = await app.NewCommitteeAsync(["A", "B", "C"], TurnMethod.DrawOnce);
        var drawId = (await people[0].PostAsync<CreatedView>($"/api/committees/{id}/draws")).Id;
        await app.DbAsync(async db =>
        {
            var draw = await db.Draws.Include(d => d.Marks).SingleAsync(d => d.Id == drawId);
            draw.Begin(countdownMs: 3_600_000, revealMs: 3_600_000, app.Clock.GetUtcNow());
            return await db.SaveChangesAsync();
        });

        // One name an hour, so how fast this test runs makes no difference.
        for (var hours = 0; hours <= 3; hours++)
        {
            var member = hours == 0 ? people[1] : await app.SignInAsync(people[1].User.Phone);
            var view = await member.GetAsync<DrawView>($"/api/committees/{id}/draws/{drawId}");
            Assert.Equal(DrawStatus.Revealing, view.Status);
            Assert.Null(view.Secret);
            Assert.Equal(hours, view.Revealed.Count);
            app.Clock.Advance(TimeSpan.FromHours(1));
        }
    }

    [Fact]
    public async Task A_round_by_round_draw_picks_one_receiver()
    {
        var (id, people) = await app.NewCommitteeAsync(["A", "B", "C"], TurnMethod.DrawEachRound);
        await using var watcher = await WatchAsync(people[2]);
        Assert.Equal("payout.no_recipient", await people[0].RefusedAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post,
            $"/api/committees/{id}/rounds/1/payout", new { method = "cash", givenOn = app.Today, acceptShort = true }));

        var drawId = (await people[0].PostAsync<CreatedView>($"/api/committees/{id}/draws")).Id;
        await people[0].PostAsync($"/api/committees/{id}/draws/{drawId}/start");
        var result = await watcher.Finished;
        Assert.Single(result.Revealed);
        Assert.Equal(result.Revealed[0], (await people[1].CommitteeAsync(id)).Rounds[0].ReceiverSeatId);
        Assert.Equal("draw.not_needed", await people[0].RefusedAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/committees/{id}/draws"));
    }

    [Fact]
    public async Task A_cancelled_draw_stays_in_the_record_and_the_next_one_has_a_new_seal()
    {
        var (id, people) = await app.NewCommitteeAsync(["A", "B", "C"], TurnMethod.DrawOnce);
        var first = (await people[0].PostAsync<CreatedView>($"/api/committees/{id}/draws")).Id;
        var firstSeal = (await people[0].GetAsync<DrawView>($"/api/committees/{id}/draws/{first}")).Seal;
        Assert.Equal("draw.in_progress", await people[0].RefusedAsync(HttpStatusCode.Conflict, HttpMethod.Post, $"/api/committees/{id}/members", new { name = "Late", shares = 1 }));
        await people[0].PostAsync($"/api/committees/{id}/draws/{first}/cancel");

        var second = (await people[0].PostAsync<CreatedView>($"/api/committees/{id}/draws")).Id;
        Assert.NotEqual(firstSeal, (await people[0].GetAsync<DrawView>($"/api/committees/{id}/draws/{second}")).Seal);
        var record = string.Join('\n', (await people[1].GetAsync<List<LedgerEntryView>>($"/api/committees/{id}/ledger")).Select(e => e.Body));
        Assert.Contains("draw.cancelled", record);
        Assert.Contains(firstSeal, record);
    }

    [Fact]
    public async Task Only_members_can_enter_the_room()
    {
        var (id, people) = await app.NewCommitteeAsync(["A", "B"], TurnMethod.DrawOnce);
        var drawId = (await people[0].PostAsync<CreatedView>($"/api/committees/{id}/draws")).Id;
        await using var member = await WatchAsync(people[1]);
        await using var outsider = await WatchAsync(await app.NewPersonAsync("Outsider"));

        var audience = new TaskCompletionSource<int>();
        member.Connection.On<Guid, List<Guid>>(nameof(ILiveClient.DrawAudience), (_, members) => audience.TrySetResult(members.Count));
        await member.Connection.InvokeAsync("EnterDraw", drawId, TestContext.Current.CancellationToken);
        Assert.Equal(1, await audience.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<HubException>(() => outsider.Connection.InvokeAsync("EnterDraw", drawId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_draw_interrupted_by_a_restart_finishes_with_the_same_result()
    {
        var (id, people) = await app.NewCommitteeAsync(["A", "B", "C", "D"], TurnMethod.DrawOnce);
        var drawId = (await people[0].PostAsync<CreatedView>($"/api/committees/{id}/draws")).Id;

        // Begin the draw without telling the runner, as if the server stopped right after saving it.
        var planned = await app.DbAsync(async db =>
        {
            var draw = await db.Draws.Include(d => d.Marks).SingleAsync(d => d.Id == drawId);
            draw.Begin(0, 50, app.Clock.GetUtcNow());
            await db.SaveChangesAsync();
            return draw.Order;
        });

        // This is what the new server does at startup.
        app.Services.GetRequiredService<DrawRunner>().Follow(drawId);
        for (var i = 0; i < 100 && (await people[0].CommitteeAsync(id)).Status != CommitteeStatus.Active; i++) await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(planned, (await people[0].CommitteeAsync(id)).Seats.OrderBy(s => s.Turn).Select(s => s.Id));
    }
}
