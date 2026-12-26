using System.Net;
using Baari.Api.Committees;
using Baari.Domain;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Tests;

/// <summary>Two people pressing a button at the same moment.</summary>
public class ConcurrencyTests(TestApp app) : IClassFixture<TestApp>
{
    private async Task AssertRecordIsWholeAsync(Guid id)
    {
        var entries = await app.DbAsync(db => db.Ledger.Where(e => e.CommitteeId == id).OrderBy(e => e.Sequence).ToListAsync());
        Assert.Null(LedgerChain.FindBreak(entries.Select(e => new LedgerLink(e.Sequence, e.Body, e.PreviousHash, e.Hash))));
    }

    [Fact]
    public async Task Everyone_paying_at_once_keeps_one_unbroken_record()
    {
        var names = Enumerable.Range(1, 12).Select(i => $"Member {i}").ToArray();
        var (id, people) = await app.NewCommitteeAsync(names);
        await Task.WhenAll(people.Skip(1).Select(p => p.PayAsync(id, 1, app.Today)));
        var reviews = (await people[0].CommitteeAsync(id)).Reviews;
        Assert.Equal(11, reviews.Count);
        await Task.WhenAll(reviews.Select(r => people[0].PostAsync($"/api/committees/{id}/proofs/{r.SubmissionId}/approve")));
        Assert.Equal(110_000, (await people[0].CommitteeAsync(id)).Rounds[0].Collected);
        await AssertRecordIsWholeAsync(id);
    }

    [Fact]
    public async Task Approving_twice_counts_once()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal"]);
        await people[1].PayAsync(id, 1, app.Today);
        var review = (await people[0].CommitteeAsync(id)).Reviews.Single();
        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => people[0].SendAsync(HttpMethod.Post, $"/api/committees/{id}/proofs/{review.SubmissionId}/approve")));
        Assert.Equal(1, answers.Count(a => a.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(5, answers.Count(a => a.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await app.DbAsync(db => db.Ledger.CountAsync(e => e.CommitteeId == id && e.Body.Contains("payment.approved"))));
    }

    [Fact]
    public async Task The_pot_is_handed_over_once()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal"]);
        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => people[0].SendAsync(HttpMethod.Post, $"/api/committees/{id}/rounds/1/payout",
            new { method = "cash", givenOn = app.Today, acceptShort = true })));
        Assert.Equal(1, answers.Count(a => a.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(2, (await people[0].CommitteeAsync(id)).CurrentRound);
    }

    [Fact]
    public async Task One_draw_opens_and_one_person_gets_a_personal_link()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal"], TurnMethod.DrawOnce);
        var opened = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => people[0].SendAsync(HttpMethod.Post, $"/api/committees/{id}/draws")));
        Assert.Equal(1, opened.Count(a => a.IsSuccessStatusCode));
        Assert.Equal(1, await app.DbAsync(db => db.Draws.CountAsync(d => d.CommitteeId == id)));

        var organizer = await app.NewPersonAsync("Organizer");
        var created = await organizer.PostAsync<CreatedView>("/api/committees", new
        {
            terms = new { name = "Claim race", amount = 1000, frequency = "monthly", firstDueDate = app.Today, graceDays = 0, remindDaysBefore = 3, turnMethod = "fixed" },
            organizerShares = 1,
            members = new[] { new { name = "Listed", shares = 1 } },
        });
        var code = (await organizer.CommitteeAsync(created.Id)).Members.Single(m => m.ClaimCode is not null).ClaimCode;
        var rivals = await Task.WhenAll(Enumerable.Range(1, 5).Select(i => app.NewPersonAsync($"Rival {i}")));
        var claims = await Task.WhenAll(rivals.Select(r => r.SendAsync(HttpMethod.Post, $"/api/join/{code}")));
        Assert.Equal(1, claims.Count(a => a.IsSuccessStatusCode));
    }
}
