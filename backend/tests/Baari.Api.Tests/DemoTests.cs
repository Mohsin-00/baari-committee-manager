using Baari.Api.Committees;
using Baari.Api.Demo;
using Baari.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Baari.Api.Tests;

/// <summary>
/// The sample data is what people see first. It is written when the app starts, by replaying a few months
/// up to today, so a day it can't handle would keep the app from starting.
/// </summary>
public sealed class DemoTests
{
    [Fact]
    public async Task It_replays_a_few_months_even_when_they_differ_in_length()
    {
        // Four days and four months back from here is 28 February, so every round falls on the 28th and not on the 30th.
        await using var app = new DemoApp(new DateTimeOffset(2027, 7, 4, 0, 5, 0, TimeSpan.FromHours(5)));
        await app.InitializeAsync();

        var ayesha = await app.SignInAsync("03001111111", DemoData.Password);
        var dashboard = await ayesha.GetAsync<DashboardView>("/api/dashboard");
        Assert.Equal(3, dashboard.Committees.Count);

        var family = dashboard.Committees.Single(c => c.Name == "Khan family committee");
        Assert.Equal((5, 5, 2, 2), (family.Round, family.Paid, family.InReview, family.Late));
        var ledger = await ayesha.GetAsync<List<LedgerEntryView>>($"/api/committees/{family.Id}/ledger?take=500");
        ledger.Reverse();
        Assert.Null(LedgerChain.FindBreak(ledger.Select(e => new LedgerLink(e.Sequence, e.Body, e.PreviousHash, e.Hash))));

        // Nobody gets the emails of the months that were replayed.
        var oldest = await app.DbAsync(db => db.OutboxEmails.MinAsync(e => (DateTimeOffset?)e.CreatedAt));
        Assert.True(oldest is null || oldest > app.Start.AddDays(-2), $"An email from {oldest} is waiting");
    }

    private sealed class DemoApp(DateTimeOffset start) : TestApp
    {
        public DateTimeOffset Start => start;

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Seed:Demo", "true");
            builder.ConfigureTestServices(services =>
            {
                var today = new AdjustableClock(TimeProvider.System);
                today.MoveTo(start);
                services.AddSingleton(new AdjustableClock(today));
                services.AddSingleton<TimeProvider>(provider => provider.GetRequiredService<AdjustableClock>());
            });
        }
    }
}
