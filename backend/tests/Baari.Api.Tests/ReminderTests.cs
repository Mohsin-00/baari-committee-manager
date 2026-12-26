using System.Net;
using Baari.Api.Notifications;
using Baari.Api.Reminders;
using Baari.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Baari.Api.Tests;

public class ReminderTests(TestApp app) : IClassFixture<TestApp>
{
    private async Task<int> RunAsync()
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ReminderService>().SendDueAsync(CancellationToken.None);
    }

    private static async Task<List<string>> KindsAsync(Person person, string prefix) =>
        [.. (await person.GetAsync<List<NotificationView>>("/api/notifications")).Select(n => n.Kind).Where(k => k.StartsWith(prefix)).Reverse()];

    [Fact]
    public async Task Reminders_follow_a_payment_once_each_and_stop_when_it_is_paid()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal", "Fatima"], firstDueDate: app.Today.AddDays(3));
        var (organizer, bilal, fatima) = (people[0], people[1], people[2]);
        await fatima.PayAsync(id, 1, app.Today);

        await RunAsync();
        await RunAsync();
        Assert.Equal(["payment.soon"], await KindsAsync(bilal, "payment."));

        app.Clock.Advance(TimeSpan.FromDays(3));
        // A new day also needs a new sign-in, as access tokens last 15 minutes.
        await RunAsync();
        app.Clock.Advance(TimeSpan.FromDays(1));
        await Task.WhenAll(RunAsync(), RunAsync(), RunAsync());

        var kinds = await app.DbAsync(db => db.Notifications.Where(n => n.UserId == bilal.UserId && n.Kind.StartsWith("payment.")).OrderBy(n => n.CreatedAt).Select(n => n.Kind).ToListAsync());
        Assert.Equal(["payment.soon", "payment.today", "payment.late"], kinds);

        // Fatima's proof is waiting for the organizer. She has done her part.
        Assert.False(await app.DbAsync(db => db.Notifications.AnyAsync(n => n.UserId == fatima.UserId && n.Kind.StartsWith("payment."))));

        var summary = await app.DbAsync(db => db.Notifications.SingleAsync(n => n.UserId == organizer.UserId && n.Kind == "members.late"));
        Assert.Equal("Bilal", summary.Data["names"]);
        app.Clock.Advance(TimeSpan.FromDays(-4));
    }

    [Fact]
    public async Task The_organizer_hears_about_late_members_who_have_no_account()
    {
        var organizer = await app.NewPersonAsync("Organizer");
        var created = await organizer.PostAsync<Committees.CreatedView>("/api/committees", new
        {
            terms = new { name = "Mixed", amount = 1000, frequency = "monthly", firstDueDate = app.Today.AddDays(-5), graceDays = 0, remindDaysBefore = 3, turnMethod = "fixed" },
            organizerShares = 1,
            members = new[] { new { name = "Nani Jan", shares = 1 } },
        });
        await organizer.PostAsync($"/api/committees/{created.Id}/start", new { settledRounds = 0 });
        await RunAsync();
        var summary = await app.DbAsync(db => db.Notifications.SingleAsync(n => n.CommitteeId == created.Id && n.Kind == "members.late"));
        Assert.Equal("Nani Jan", summary.Data["names"]);

        // Nothing reached her, so the organizer isn't told that she was reminded.
        var hers = await organizer.InstallmentAsync(created.Id, 1, "Nani Jan");
        Assert.Null(hers.RemindedAt);
        Assert.Equal("reminder.no_account", await organizer.RefusedAsync(HttpStatusCode.Conflict, HttpMethod.Post, $"/api/committees/{created.Id}/installments/{hers.Id}/remind"));
    }

    [Fact]
    public async Task Emails_are_written_in_the_members_language()
    {
        var organizer = await app.NewPersonAsync("Organizer");
        var member = await app.NewPersonAsync("بلال", "bilal@example.com", "ur");
        var created = await organizer.PostAsync<Committees.CreatedView>("/api/committees", new
        {
            terms = new { name = "Khandan", amount = 25000, frequency = "monthly", firstDueDate = app.Today, graceDays = 0, remindDaysBefore = 3, turnMethod = "fixed" },
            organizerShares = 1,
            members = new[] { new { name = "بلال", shares = 1 } },
        });
        await member.PostAsync($"/api/join/{(await organizer.CommitteeAsync(created.Id)).Members.Single(m => m.ClaimCode is not null).ClaimCode}");
        await organizer.PostAsync($"/api/committees/{created.Id}/start", new { settledRounds = 0 });
        await RunAsync();
        var email = await app.DbAsync(db => db.OutboxEmails.SingleAsync(e => e.To == "bilal@example.com"));
        Assert.Contains("25,000", email.Subject);
        Assert.Contains("آج", email.Subject);
        Assert.Contains("dir=\"rtl\"", email.Html);
        Assert.Contains($"/committees/{created.Id}?round=1&open=mine", email.Text);
    }

    [Fact]
    public async Task The_organizer_can_remind_by_hand_once_a_day()
    {
        var (id, people) = await app.NewCommitteeAsync(["Organizer", "Bilal"]);
        var path = $"/api/committees/{id}/installments/{(await people[1].InstallmentAsync(id, 1)).Id}/remind";
        await people[0].PostAsync(path);
        Assert.Equal("reminder.too_soon", await people[0].RefusedAsync(HttpStatusCode.Conflict, HttpMethod.Post, path));
        Assert.Contains("payment.today", await KindsAsync(people[1], "payment."));
        Assert.NotNull((await people[0].InstallmentAsync(id, 1, "Bilal")).RemindedAt);
    }
}
