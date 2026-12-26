using System.Net;
using System.Text.Json;
using Baari.Api.Committees;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Tests;

public class PrivacyTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task An_outsider_cannot_tell_that_a_committee_exists()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Member"]);
        var installment = await people[1].InstallmentAsync(id, 1);
        var outsider = await app.NewPersonAsync("Outsider");
        var today = app.Today;

        (HttpMethod, string, object?)[] calls =
        [
            (HttpMethod.Get, "", null),
            (HttpMethod.Get, "/ledger", null),
            (HttpMethod.Get, "/register.csv", null),
            (HttpMethod.Get, $"/installments/{installment.Id}/history", null),
            (HttpMethod.Put, "/details", new { name = "Mine now", remindDaysBefore = 1 }),
            (HttpMethod.Put, "/sharing", new { enabled = true }),
            (HttpMethod.Post, "/cancel", null),
            (HttpMethod.Post, "/draws", null),
            (HttpMethod.Post, "/members", new { name = "Me", shares = 1 }),
            (HttpMethod.Post, $"/installments/{installment.Id}/record", new { method = "cash", paidOn = today }),
            (HttpMethod.Post, "/rounds/1/payout", new { method = "cash", givenOn = today, acceptShort = true }),
        ];
        foreach (var (method, path, body) in calls)
            Assert.Equal("not_found", await outsider.RefusedAsync(HttpStatusCode.NotFound, method, $"/api/committees/{id}{path}", body));

        Assert.Equal("not_found", await Person.CodeAsync(HttpStatusCode.NotFound, await outsider.SendProofAsync(id, installment.Id, today)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync($"/api/committees/{id}", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task A_member_cannot_do_the_organizers_work()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal", "Fatima"]);
        var (organizer, bilal, fatima) = (people[0], people[1], people[2]);
        await bilal.PayAsync(id, 1, app.Today);
        var review = (await organizer.CommitteeAsync(id)).Reviews.Single();
        var fatimas = await fatima.InstallmentAsync(id, 1);

        (HttpMethod, string, object?)[] calls =
        [
            (HttpMethod.Post, $"/proofs/{review.SubmissionId}/approve", null),
            (HttpMethod.Post, $"/proofs/{review.SubmissionId}/send-back", new { reason = "no" }),
            (HttpMethod.Post, $"/installments/{fatimas.Id}/record", new { method = "cash", paidOn = app.Today }),
            (HttpMethod.Post, $"/installments/{fatimas.Id}/remind", null),
            (HttpMethod.Post, $"/members/{fatimas.MemberId}/match", new { listedId = fatimas.MemberId }),
            (HttpMethod.Post, "/rounds/1/payout", new { method = "cash", givenOn = app.Today, acceptShort = true }),
            (HttpMethod.Post, "/cancel", null),
            (HttpMethod.Put, "/sharing", new { enabled = true }),
        ];
        foreach (var (method, path, body) in calls)
            Assert.Equal("organizer_only", await bilal.RefusedAsync(HttpStatusCode.Forbidden, method, $"/api/committees/{id}{path}", body));

        Assert.Equal("not_yours", await Person.CodeAsync(HttpStatusCode.Forbidden, await bilal.SendProofAsync(id, fatimas.Id, app.Today)));
    }

    [Fact]
    public async Task A_payment_screenshot_opens_only_for_its_sender_and_the_organizer()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal", "Fatima"]);
        await people[1].PayAsync(id, 1, app.Today);
        var file = $"/api/committees/{id}/proofs/{(await people[0].CommitteeAsync(id)).Reviews.Single().SubmissionId}/file";

        foreach (var allowed in people[..2])
        {
            var response = await allowed.Http.GetAsync(file, TestContext.Current.CancellationToken);
            Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
            Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        }

        await people[2].RefusedAsync(HttpStatusCode.NotFound, HttpMethod.Get, file);
        var installment = await people[1].InstallmentAsync(id, 1);
        await people[2].RefusedAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"/api/committees/{id}/installments/{installment.Id}/history");
    }

    [Fact]
    public async Task Phone_numbers_and_links_go_to_the_organizer_only()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal"]);
        var forOrganizer = await people[0].CommitteeAsync(id);
        Assert.All(forOrganizer.Members, m => Assert.NotNull(m.Phone));
        Assert.NotNull(forOrganizer.InviteCode);

        var forMember = await people[1].CommitteeAsync(id);
        Assert.All(forMember.Members, m => Assert.True(m.Phone is null && m.ClaimCode is null));
        Assert.Null(forMember.InviteCode);
        Assert.Empty(forMember.Reviews);
    }

    [Fact]
    public async Task The_read_only_link_shows_the_record_without_anything_private_and_can_be_switched_off()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal"]);
        var sent = await people[1].SendProofAsync(id, (await people[1].InstallmentAsync(id, 1)).Id, app.Today, reference: "SECRET-REF-1");
        Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);
        await people[0].OkAsync(HttpMethod.Put, $"/api/committees/{id}/sharing", new { enabled = true });
        var token = (await people[0].CommitteeAsync(id)).ShareToken;

        var visitor = app.CreateClient();
        var page = await visitor.GetStringAsync($"/api/shared/{token}", TestContext.Current.CancellationToken);
        var record = await visitor.GetStringAsync($"/api/shared/{token}/ledger", TestContext.Current.CancellationToken);
        var view = JsonSerializer.Deserialize<CommitteeView>(page, TestApp.Json)!;
        Assert.Equal(2, view.Members.Count);
        Assert.True(view.InviteCode is null && view.ShareToken is null && view.MyMemberId is null && !view.IsOrganizer);
        foreach (var text in new[] { page, record })
        {
            Assert.DoesNotContain(people[1].User.Phone, text);
            Assert.DoesNotContain("SECRET-REF-1", text);
        }

        await people[0].OkAsync(HttpMethod.Put, $"/api/committees/{id}/sharing", new { enabled = false });
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/api/shared/{token}", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Everything_done_in_a_committee_leaves_no_phone_number_or_reference_in_its_record()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal"]);
        var response = await people[1].SendProofAsync(id, (await people[1].InstallmentAsync(id, 1)).Id, app.Today, reference: "TID99887766");
        Assert.True(response.IsSuccessStatusCode);
        var bodies = await app.DbAsync(db => db.Ledger.Where(e => e.CommitteeId == id).Select(e => e.Body).ToListAsync());
        Assert.NotEmpty(bodies);
        Assert.DoesNotContain(bodies, b => b.Contains("TID99887766") || people.Any(p => b.Contains(p.User.Phone)));
    }
}
