using System.Globalization;
using Baari.Api.Common;
using Baari.Domain;
using Baari.Infrastructure;
using Baari.Infrastructure.Data;
using Baari.Infrastructure.Email;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Reminders;

/// <summary>
/// Finds who needs a reminder now and sends each one once. "Once" is enforced by the primary key on
/// sent_reminders: whoever inserts the row sends the reminder, so two servers can't both do it.
/// </summary>
public sealed class ReminderService(AppDb db, PakistanClock clock, EmailComposer emails, LiveUpdates live, ILogger<ReminderService> logger)
{
    private sealed record Candidate(Guid InstallmentId, long Amount, int Round, DateOnly DueDate, Guid CommitteeId, string Committee,
        int GraceDays, int RemindDaysBefore, Guid OrganizerId, string Member, Guid? UserId);

    public async Task<int> SendDueAsync(CancellationToken ct)
    {
        var today = clock.Today;
        var horizon = today.AddDays(7);
        var unpaid = await (
            from installment in db.Installments
            join round in db.Rounds on installment.RoundId equals round.Id
            join committee in db.Committees on installment.CommitteeId equals committee.Id
            join member in db.Members on installment.MemberId equals member.Id
            where committee.Status == CommitteeStatus.Active && installment.Status == InstallmentStatus.Due && round.DueDate <= horizon
            select new Candidate(installment.Id, installment.Amount, round.Number, round.DueDate, committee.Id, committee.Name,
                committee.GraceDays, committee.RemindDaysBefore, committee.OrganizerId, member.Name, member.UserId)).ToListAsync(ct);

        var due = unpaid
            .Select(c => (Candidate: c, Step: ReminderPolicy.StepFor(today, c.DueDate, c.GraceDays, c.RemindDaysBefore)))
            .Where(x => x.Step is not null).ToList();
        var ids = due.Select(x => x.Candidate.InstallmentId).ToList();
        var alreadySent = (await db.SentReminders.Where(r => ids.Contains(r.InstallmentId))
            .Select(r => new { r.InstallmentId, r.Step }).ToListAsync(ct)).Select(r => (r.InstallmentId, r.Step)).ToHashSet();

        var sent = 0;
        foreach (var committee in due.Where(x => !alreadySent.Contains((x.Candidate.InstallmentId, x.Step!.Value.Key))).GroupBy(x => x.Candidate.CommitteeId))
        {
            try
            {
                sent += await SendForCommitteeAsync([.. committee.Select(x => (x.Candidate, x.Step!.Value))], ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // One committee's trouble must not stop everyone else's reminders. The next run tries again.
                logger.LogError(e, "Reminders for committee {CommitteeId} failed", committee.Key);
                db.ChangeTracker.Clear();
            }
        }

        return sent;
    }

    private async Task<int> SendForCommitteeAsync(List<(Candidate Candidate, ReminderStep Step)> items, CancellationToken ct)
    {
        var now = clock.Now;
        var notifications = new List<Notification>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var claimed = new List<(Candidate Candidate, ReminderStep Step)>();
        foreach (var item in items)
        {
            var inserted = await db.Database.ExecuteSqlAsync(
                $"INSERT INTO sent_reminders (installment_id, step, sent_at) VALUES ({item.Candidate.InstallmentId}, {item.Step.Key}, {now}) ON CONFLICT DO NOTHING", ct);
            if (inserted == 1) claimed.Add(item);
        }

        foreach (var (candidate, step) in claimed.Where(c => c.Candidate.UserId is not null))
        {
            notifications.Add(new Notification(candidate.UserId!.Value, candidate.CommitteeId,
                step.IsLate ? "payment.late" : step.Key == "today" ? "payment.today" : "payment.soon",
                new()
                {
                    ["committee"] = candidate.Committee,
                    ["round"] = candidate.Round.ToString(CultureInfo.InvariantCulture),
                    ["amount"] = candidate.Amount.ToString(CultureInfo.InvariantCulture),
                    ["dueDate"] = candidate.DueDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["days"] = Math.Abs(step.DaysFromDue).ToString(CultureInfo.InvariantCulture),
                }, now));
        }

        // The organizer hears about late payers in one message. It includes people without an account,
        // who can't be reminded automatically.
        var late = claimed.Where(c => c.Step.IsLate && c.Candidate.UserId != c.Candidate.OrganizerId).Select(c => c.Candidate).ToList();
        if (late.Count > 0)
        {
            notifications.Add(new Notification(late[0].OrganizerId, late[0].CommitteeId, "members.late",
                new()
                {
                    ["committee"] = late[0].Committee,
                    ["names"] = string.Join(", ", late.Select(l => l.Member).Distinct()),
                }, now));
        }

        var userIds = notifications.Select(n => n.UserId).ToHashSet();
        var users = await db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);
        foreach (var notification in notifications)
        {
            db.Notifications.Add(notification);
            if (emails.ForNotification(users[notification.UserId], notification) is { } email) db.OutboxEmails.Add(email);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        await live.CommitteeChangedAsync(items[0].Candidate.CommitteeId, userIds, notifications);
        return claimed.Count;
    }
}

public sealed class ReminderOptions
{
    public bool Enabled { get; set; } = true;
    public int EveryMinutes { get; set; } = 10;

    /// <summary>Pakistan time. Nobody wants a reminder at 3 in the morning.</summary>
    public int FromHour { get; set; } = 9;
    public int UntilHour { get; set; } = 21;
}

public sealed class ReminderWorker(IServiceScopeFactory scopes, ReminderOptions options, PakistanClock clock, ILogger<ReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        if (!options.Enabled) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(options.EveryMinutes));
        do
        {
            if (clock.Hour < options.FromHour || clock.Hour >= options.UntilHour) continue;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var sent = await scope.ServiceProvider.GetRequiredService<ReminderService>().SendDueAsync(stopping);
                if (sent > 0) logger.LogInformation("Sent {Count} reminders", sent);
            }
            catch (Exception e) when (!stopping.IsCancellationRequested)
            {
                logger.LogError(e, "The reminder run failed. It runs again in {Minutes} minutes.", options.EveryMinutes);
            }
        }
        while (await timer.WaitForNextTickAsync(stopping));
    }
}
