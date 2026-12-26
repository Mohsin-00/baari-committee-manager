using System.Net;
using System.Text;
using System.Text.Json;
using Baari.Api.Committees;
using Baari.Api.Notifications;
using Baari.Domain;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Tests;

public class CommitteeFlowTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task A_whole_committee_from_the_first_payment_to_the_last_pot()
    {
        var (id, people) = await app.NewCommitteeAsync(["Ayesha", "Bilal", "Fatima"]);
        var (organizer, bilal, fatima) = (people[0], people[1], people[2]);
        Person[] byTurn = [organizer, bilal, fatima];

        for (var round = 1; round <= 3; round++)
        {
            await organizer.RecordAsync(id, round, "Ayesha", app.Today);
            await bilal.PayAsync(id, round, app.Today);
            await fatima.PayAsync(id, round, app.Today);
            foreach (var review in (await organizer.CommitteeAsync(id)).Reviews)
                await organizer.PostAsync($"/api/committees/{id}/proofs/{review.SubmissionId}/approve");

            var ready = await organizer.CommitteeAsync(id);
            Assert.Equal(30_000, ready.Rounds[round - 1].Collected);
            await organizer.PostAsync($"/api/committees/{id}/rounds/{round}/payout", new { method = "bankTransfer", givenOn = app.Today, acceptShort = false });
            await byTurn[round - 1].PostAsync($"/api/committees/{id}/rounds/{round}/payout/confirm");
        }

        var done = await fatima.CommitteeAsync(id);
        Assert.Equal(CommitteeStatus.Completed, done.Status);
        Assert.All(done.Rounds, r => Assert.True(r.Payout!.Confirmed));
        Assert.All(done.Members, m => Assert.Equal(3, m.PaidOnTime));

        var ledger = await fatima.GetAsync<List<LedgerEntryView>>($"/api/committees/{id}/ledger?take=500");
        ledger.Reverse();
        Assert.Null(LedgerChain.FindBreak(ledger.Select(e => new LedgerLink(e.Sequence, e.Body, e.PreviousHash, e.Hash))));
        Assert.Single(ledger, e => e.Body.Contains("committee.completed"));
        // The last receiver can still confirm after the committee has closed.
        Assert.Contains("payout.confirmed", ledger[^1].Body);
        Assert.Equal(done.Record.LastHash, ledger[^1].Hash);
    }

    [Fact]
    public async Task The_organizer_arranges_the_turns_and_only_real_changes_reach_the_record()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal", "Fatima"], start: false);
        var (organizer, bilal) = (people[0], people[1]);
        var seats = (await organizer.CommitteeAsync(id)).Seats.OrderBy(s => s.Turn).Select(s => s.Id).ToList();
        var newOrder = new { seatIds = new[] { seats[1], seats[0], seats[2] } };

        Assert.Equal("organizer_only", await bilal.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Put, $"/api/committees/{id}/order", newOrder));
        await organizer.OkAsync(HttpMethod.Put, $"/api/committees/{id}/order", newOrder);
        await organizer.OkAsync(HttpMethod.Put, $"/api/committees/{id}/order", newOrder);

        var ledger = await bilal.GetAsync<List<LedgerEntryView>>($"/api/committees/{id}/ledger?take=500");
        Assert.Contains("\"Bilal\",\"Organizer\",\"Fatima\"", Assert.Single(ledger, e => e.Body.Contains("order.set")).Body);

        await organizer.PostAsync($"/api/committees/{id}/start", new { settledRounds = 0 });
        var started = await bilal.CommitteeAsync(id);
        Assert.Equal(seats[1], started.Rounds.Single(r => r.Number == 1).ReceiverSeatId);
    }

    [Fact]
    public async Task A_cancelled_committee_can_still_be_found_and_read_but_asks_for_nothing()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Member"]);
        var (organizer, member) = (people[0], people[1]);
        Assert.NotEmpty((await member.GetAsync<DashboardView>("/api/dashboard")).Todos);
        await organizer.PostAsync($"/api/committees/{id}/cancel");

        foreach (var person in people)
        {
            var dashboard = await person.GetAsync<DashboardView>("/api/dashboard");
            Assert.Equal(CommitteeStatus.Cancelled, dashboard.Committees.Single(c => c.Id == id).Status);
            Assert.Empty(dashboard.Todos);
        }
        Assert.Contains("committee.cancelled", (await member.GetAsync<List<LedgerEntryView>>($"/api/committees/{id}/ledger"))[0].Body);
    }

    [Fact]
    public async Task A_proof_that_is_sent_back_can_be_sent_again()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Member"]);
        var (organizer, member) = (people[0], people[1]);
        await member.PayAsync(id, 1, app.Today);
        var card = (await member.GetAsync<DashboardView>("/api/dashboard")).Committees.Single(c => c.Id == id);
        Assert.Equal((0, 1, 0, 2), (card.Paid, card.InReview, card.Late, card.Paying));
        var first = (await organizer.CommitteeAsync(id)).Reviews.Single();
        await organizer.PostAsync($"/api/committees/{id}/proofs/{first.SubmissionId}/send-back", new { reason = "Shows Rs 1,000, not Rs 10,000" });

        var mine = await member.InstallmentAsync(id, 1);
        Assert.Equal(InstallmentState.Due, mine.State);
        Assert.Equal("Shows Rs 1,000, not Rs 10,000", mine.SentBackReason);
        Assert.Contains((await member.GetAsync<DashboardView>("/api/dashboard")).Todos, t => t.Kind == "resend");

        await member.PayAsync(id, 1, app.Today);
        var second = (await organizer.CommitteeAsync(id)).Reviews.Single();
        await organizer.PostAsync($"/api/committees/{id}/proofs/{second.SubmissionId}/approve");
        Assert.Equal(InstallmentState.Paid, (await member.InstallmentAsync(id, 1)).State);

        var history = await member.GetAsync<List<SubmissionView>>($"/api/committees/{id}/installments/{mine.Id}/history");
        Assert.Equal([SubmissionStatus.Approved, SubmissionStatus.SentBack], history.Select(h => h.Status));
    }

    [Fact]
    public async Task A_short_pot_needs_a_clear_yes_and_the_receiver_can_say_it_never_came()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Member"]);
        var organizer = people[0];
        var give = new { method = "cash", givenOn = app.Today, acceptShort = false };
        Assert.Equal("payout.pot_short", await organizer.RefusedAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/committees/{id}/rounds/1/payout", give));

        await organizer.PostAsync($"/api/committees/{id}/rounds/1/payout", give with { acceptShort = true });
        await organizer.PostAsync($"/api/committees/{id}/rounds/1/payout/confirm");
        await organizer.PostAsync($"/api/committees/{id}/rounds/2/payout", give with { acceptShort = true });
        await people[1].PostAsync($"/api/committees/{id}/rounds/2/payout/problem", new { reason = "Nothing arrived" });

        Assert.Equal("Nothing arrived", (await organizer.CommitteeAsync(id)).Rounds[1].Payout!.Problem);
        Assert.Contains((await organizer.GetAsync<DashboardView>("/api/dashboard")).Todos, t => t.Kind == "pot_problem");

        await organizer.OkAsync(HttpMethod.Delete, $"/api/committees/{id}/rounds/2/payout");
        Assert.Null((await organizer.CommitteeAsync(id)).Rounds[1].Payout);
    }

    [Fact]
    public async Task A_problem_with_the_last_pot_opens_a_finished_committee_again()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Member"]);
        var (organizer, member) = (people[0], people[1]);
        var give = new { method = "cash", givenOn = app.Today, acceptShort = false };
        for (var round = 1; round <= 2; round++)
        {
            foreach (var name in new[] { "Organizer", "Member" }) await organizer.RecordAsync(id, round, name, app.Today);
            await organizer.PostAsync($"/api/committees/{id}/rounds/{round}/payout", give);
        }

        Assert.Equal(CommitteeStatus.Completed, (await member.CommitteeAsync(id)).Status);
        await member.PostAsync($"/api/committees/{id}/rounds/2/payout/problem", new { reason = "Nothing arrived" });
        Assert.Equal(CommitteeStatus.Active, (await member.CommitteeAsync(id)).Status);

        await organizer.OkAsync(HttpMethod.Delete, $"/api/committees/{id}/rounds/2/payout");
        await organizer.PostAsync($"/api/committees/{id}/rounds/2/payout", give);
        Assert.Equal(CommitteeStatus.Completed, (await member.CommitteeAsync(id)).Status);
    }

    [Fact]
    public async Task The_group_link_asks_and_the_personal_link_gives_the_place()
    {
        var organizer = await app.NewPersonAsync("Organizer");
        var created = await organizer.PostAsync<CreatedView>("/api/committees", new
        {
            terms = new { name = "Office BC", amount = 5000, frequency = "monthly", firstDueDate = app.Today, graceDays = 2, remindDaysBefore = 3, turnMethod = "fixed" },
            organizerShares = 1,
            members = new[] { new { name = "Ammi", shares = 2 } },
        });
        var view = await organizer.CommitteeAsync(created.Id);

        var stranger = await app.NewPersonAsync("Stranger");
        var asked = await stranger.PostAsync<JoinResult>($"/api/join/{view.InviteCode}");
        Assert.False(asked.Joined);
        await stranger.RefusedAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"/api/committees/{created.Id}");
        Assert.Equal("committee.requests_pending", await organizer.RefusedAsync(HttpStatusCode.UnprocessableEntity, HttpMethod.Post, $"/api/committees/{created.Id}/start", new { settledRounds = 0 }));

        var waiting = (await organizer.CommitteeAsync(created.Id)).Members.Single(m => m.Status == MemberStatus.Requested);
        await organizer.PostAsync($"/api/committees/{created.Id}/members/{waiting.Id}/accept", new { shares = 1 });
        Assert.Equal(4, (await stranger.CommitteeAsync(created.Id)).Seats.Count);

        var mother = await app.NewPersonAsync("Rukhsana");
        var claim = view.Members.Single(m => m.Name == "Ammi").ClaimCode!;
        var preview = await mother.GetAsync<JoinPreview>($"/api/join/{claim.ToLowerInvariant()}");
        Assert.Equal("Ammi", preview.MemberName);
        Assert.True((await mother.PostAsync<JoinResult>($"/api/join/{claim}")).Joined);
        Assert.Equal(2, (await mother.CommitteeAsync(created.Id)).Members.Single(m => m.Name == "Ammi").Shares);
        await mother.RefusedAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"/api/join/{claim}");
    }

    [Fact]
    public async Task The_group_link_works_for_people_on_the_list_even_after_the_start()
    {
        var organizer = await app.NewPersonAsync("Organizer");
        var created = await organizer.PostAsync<CreatedView>("/api/committees", new
        {
            terms = new { name = "Cousins", amount = 5000, frequency = "monthly", firstDueDate = app.Today, graceDays = 2, remindDaysBefore = 3, turnMethod = "fixed" },
            organizerShares = 1,
            members = new[] { new { name = "Bilal bhai", shares = 2 }, new { name = "Nani Jan", shares = 1 } },
        });
        var url = $"/api/committees/{created.Id}";
        await organizer.PostAsync($"{url}/start", new { settledRounds = 0 });
        await organizer.RecordAsync(created.Id, 1, "Bilal bhai", app.Today);

        var bilal = await app.NewPersonAsync("Bilal Ahmed");
        var code = (await organizer.CommitteeAsync(created.Id)).InviteCode;
        Assert.True((await bilal.GetAsync<JoinPreview>($"/api/join/{code}")).Open);
        await bilal.PostAsync<JoinResult>($"/api/join/{code}");

        var members = (await organizer.CommitteeAsync(created.Id)).Members;
        var (asking, listed) = (members.Single(m => m.Status == MemberStatus.Requested), members.Single(m => m.Name == "Bilal bhai"));
        await bilal.RefusedAsync(HttpStatusCode.NotFound, HttpMethod.Post, $"{url}/members/{asking.Id}/match", new { listedId = listed.Id });
        await organizer.PostAsync($"{url}/members/{asking.Id}/match", new { listedId = listed.Id });

        var his = await bilal.CommitteeAsync(created.Id);
        Assert.Equal(listed.Id, his.MyMemberId);
        Assert.Equal(3, his.Members.Count);
        Assert.Equal(InstallmentState.Paid, (await bilal.InstallmentAsync(created.Id, 1)).State);
        Assert.Contains("member.matched", (await bilal.GetAsync<List<LedgerEntryView>>($"{url}/ledger"))[0].Body);
        Assert.Equal("member.not_requested", await organizer.RefusedAsync(HttpStatusCode.Conflict, HttpMethod.Post, $"{url}/members/{listed.Id}/match", new { listedId = listed.Id }));
    }

    [Fact]
    public async Task A_place_taken_by_the_wrong_person_can_be_taken_back()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal"]);
        var bilal = (await people[0].CommitteeAsync(id)).Members.Single(m => m.Name == "Bilal");
        await people[0].PostAsync($"/api/committees/{id}/members/{bilal.Id}/unlink");
        await people[1].RefusedAsync(HttpStatusCode.NotFound, HttpMethod.Get, $"/api/committees/{id}");
        Assert.NotNull((await people[0].CommitteeAsync(id)).Members.Single(m => m.Name == "Bilal").ClaimCode);
    }

    [Fact]
    public async Task A_payment_recorded_by_mistake_is_undone_in_the_open()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Member"]);
        await people[0].RecordAsync(id, 1, "Member", app.Today);
        var installment = await people[1].InstallmentAsync(id, 1);
        await people[0].PostAsync($"/api/committees/{id}/installments/{installment.Id}/reopen", new { reason = "Wrong person" });
        Assert.Equal(InstallmentState.Due, (await people[1].InstallmentAsync(id, 1)).State);
        Assert.Contains("payment.reopened", (await people[1].GetAsync<List<LedgerEntryView>>($"/api/committees/{id}/ledger"))[0].Body);
    }

    [Fact]
    public async Task Turns_are_swapped_when_both_members_and_the_organizer_agree()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal", "Fatima"]);
        var (organizer, bilal, fatima) = (people[0], people[1], people[2]);
        var view = await bilal.CommitteeAsync(id);
        SeatView SeatOf(CommitteeView v, string name) => v.Seats.Single(s => s.MemberId == v.Members.Single(m => m.Name == name).Id);

        await bilal.PostAsync($"/api/committees/{id}/swaps", new { fromSeatId = SeatOf(view, "Bilal").Id, toSeatId = SeatOf(view, "Fatima").Id, note = "Wedding in March" });
        var swap = (await fatima.CommitteeAsync(id)).Swaps.Single();
        Assert.True(swap.CanAccept);
        Assert.Equal("not_yours", await organizer.RefusedAsync(HttpStatusCode.Forbidden, HttpMethod.Post, $"/api/committees/{id}/swaps/{swap.Id}/accept"));
        await fatima.PostAsync($"/api/committees/{id}/swaps/{swap.Id}/accept");
        Assert.Equal(2, SeatOf(await bilal.CommitteeAsync(id), "Bilal").Turn);
        await organizer.PostAsync($"/api/committees/{id}/swaps/{swap.Id}/approve");

        var after = await bilal.CommitteeAsync(id);
        Assert.Equal(3, SeatOf(after, "Bilal").Turn);
        Assert.Equal(2, SeatOf(after, "Fatima").Turn);
    }

    [Fact]
    public async Task A_swap_falls_through_when_one_of_its_pots_is_handed_over()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal", "Fatima"]);
        var (organizer, bilal, fatima) = (people[0], people[1], people[2]);
        var seats = (await bilal.CommitteeAsync(id)).Seats.OrderBy(s => s.Turn).Select(s => s.Id).ToList();
        Task HandOverAsync(int round) => organizer.PostAsync($"/api/committees/{id}/rounds/{round}/payout", new { method = "cash", givenOn = app.Today, acceptShort = true });
        await HandOverAsync(1);

        await fatima.PostAsync($"/api/committees/{id}/swaps", new { fromSeatId = seats[2], toSeatId = seats[1] });
        await HandOverAsync(2);
        Assert.Empty((await bilal.CommitteeAsync(id)).Swaps);
        Assert.Contains("swap.dropped", (await fatima.GetAsync<List<NotificationView>>("/api/notifications")).Select(n => n.Kind));
        var record = (await bilal.GetAsync<List<LedgerEntryView>>($"/api/committees/{id}/ledger")).Take(2).Select(l => JsonDocument.Parse(l.Body).RootElement.GetProperty("type").GetString());
        Assert.Equal(["swap.dropped", "payout.given"], record);

        // It stays off when the handover turns out to be a mistake, and both turns can be swapped again.
        await organizer.OkAsync(HttpMethod.Delete, $"/api/committees/{id}/rounds/2/payout");
        Assert.Contains("payout.undone", (await bilal.GetAsync<List<NotificationView>>("/api/notifications")).Select(n => n.Kind));
        await bilal.PostAsync($"/api/committees/{id}/swaps", new { fromSeatId = seats[1], toSeatId = seats[2] });
        await organizer.PostAsync($"/api/committees/{id}/cancel");
        Assert.Empty((await fatima.CommitteeAsync(id)).Swaps);
    }

    [Fact]
    public async Task The_organizer_speaks_for_people_without_an_account()
    {
        var (organizer, bilal) = (await app.NewPersonAsync("Organizer"), await app.NewPersonAsync("Bilal"));
        var id = (await organizer.PostAsync<CreatedView>("/api/committees", new
        {
            terms = new { name = "Office", amount = 1000, frequency = "monthly", firstDueDate = app.Today, graceDays = 0, remindDaysBefore = 0, turnMethod = "fixed" },
            organizerShares = 1,
            members = new[] { new { name = "Bilal", shares = 1 }, new { name = "Dadi", shares = 1 }, new { name = "Nani", shares = 1 } },
        })).Id;
        await bilal.PostAsync($"/api/join/{(await organizer.CommitteeAsync(id)).Members.Single(m => m.Name == "Bilal").ClaimCode}");
        await organizer.PostAsync($"/api/committees/{id}/start", new { settledRounds = 0 });
        var view = await organizer.CommitteeAsync(id);
        Guid SeatOf(string name) => view.Seats.Single(s => s.MemberId == view.Members.Single(m => m.Name == name).Id).Id;
        async Task<string> OrderAsync()
        {
            var now = await bilal.CommitteeAsync(id);
            return string.Join(' ', now.Seats.OrderBy(s => s.Turn).Select(s => now.Members.Single(m => m.Id == s.MemberId).Name));
        }

        // Nobody has asked Dadi yet, so the organizer isn't told that she agreed.
        await bilal.PostAsync($"/api/committees/{id}/swaps", new { fromSeatId = SeatOf("Bilal"), toSeatId = SeatOf("Dadi") });
        Assert.Equal("swap.review_for", (await organizer.GetAsync<List<NotificationView>>("/api/notifications"))[0].Kind);
        await organizer.PostAsync($"/api/committees/{id}/swaps/{(await organizer.CommitteeAsync(id)).Swaps.Single().Id}/approve");
        Assert.Equal("Organizer Dadi Bilal Nani", await OrderAsync());

        // Between two people without an account, or with the organizer's own turn, there is nobody else to wait for.
        await organizer.PostAsync($"/api/committees/{id}/swaps", new { fromSeatId = SeatOf("Dadi"), toSeatId = SeatOf("Nani") });
        Assert.Equal("Organizer Nani Bilal Dadi", await OrderAsync());
        await organizer.PostAsync($"/api/committees/{id}/swaps", new { fromSeatId = SeatOf("Dadi"), toSeatId = SeatOf("Organizer") });
        Assert.Equal("Dadi Nani Bilal Organizer", await OrderAsync());
        await organizer.PostAsync($"/api/committees/{id}/swaps", new { fromSeatId = SeatOf("Dadi"), toSeatId = SeatOf("Bilal") });
        Assert.Equal("Dadi Nani Bilal Organizer", await OrderAsync());
        Assert.True((await bilal.CommitteeAsync(id)).Swaps.Single().CanAccept);
    }

    [Fact]
    public async Task The_export_opens_safely_in_a_spreadsheet()
    {
        var organizer = await app.NewPersonAsync("عائشہ");
        var created = await organizer.PostAsync<CreatedView>("/api/committees", new
        {
            terms = new { name = "Export", amount = 1000, frequency = "weekly", firstDueDate = app.Today, graceDays = 0, remindDaysBefore = 0, turnMethod = "fixed" },
            organizerShares = 1,
            members = new[] { new { name = "=HYPERLINK(\"http://evil\")", shares = 1 } },
        });
        await organizer.PostAsync($"/api/committees/{created.Id}/start", new { settledRounds = 0 });
        var bytes = await organizer.Http.GetByteArrayAsync($"/api/committees/{created.Id}/register.csv", TestContext.Current.CancellationToken);
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes);
        Assert.Contains("عائشہ", text);
        Assert.Contains("\"'=HYPERLINK(\"\"http://evil\"\")\"", text);
    }

    [Fact]
    public async Task The_database_itself_refuses_to_change_the_record()
    {
        var (id, _) = await app.NewCommitteeAsync(["Organizer", "Member"]);
        foreach (var sql in new[] { "UPDATE ledger_entries SET body = 'changed'", "DELETE FROM ledger_entries", "TRUNCATE ledger_entries" })
        {
            var error = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => app.DbAsync(db => db.Database.ExecuteSqlRawAsync(sql)));
            Assert.Contains("append-only", error.MessageText);
        }

        Assert.True(await app.DbAsync(db => db.Ledger.AnyAsync(e => e.CommitteeId == id)));
    }
}
