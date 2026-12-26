using System.Globalization;
using Baari.Api.Common;
using Baari.Api.Swaps;
using Baari.Domain;
using Baari.Infrastructure;
using Baari.Infrastructure.Data;
using Baari.Infrastructure.Email;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Committees;

/// <summary>One change to one committee: what changed, what goes in the record, and who should hear about it.</summary>
public sealed class Change(Committee committee, User? actor, PakistanClock clock)
{
    internal List<(string Type, object Data)> Entries { get; } = [];
    internal List<(Guid UserId, string Kind, Dictionary<string, string> Data)> Messages { get; } = [];
    internal HashSet<Guid> Accounts { get; } = [.. AccountsIn(committee)];

    public Committee Committee { get; } = committee;
    public DateTimeOffset Now { get; } = clock.Now;
    public DateOnly Today { get; } = clock.Today;

    /// <summary>The app itself acts when a draw ends or a committee completes.</summary>
    public string ActorName => Me?.Name ?? actor?.Name ?? "Baari";
    public User Actor => actor ?? throw new InvalidOperationException("This change has no user.");
    public Member? Me => actor is null ? null : Committee.MemberOf(actor.Id);
    public bool IsOrganizer => actor?.Id == Committee.OrganizerId;

    public void RequireOrganizer()
    {
        if (!IsOrganizer) throw Errors.OrganizerOnly();
    }

    /// <summary>Adds a line to the permanent record. No phone numbers, references or proofs go in here: everyone can read it.</summary>
    public void Record(string type, object data) => Entries.Add((type, data));

    /// <summary>Notifies a member, unless they have no account or did this themselves.</summary>
    public void Tell(Member member, string kind, params (string Key, object? Value)[] data)
    {
        if (member.UserId is not { } userId || userId == actor?.Id) return;
        var values = data.Where(d => d.Value is not null)
            .ToDictionary(d => d.Key, d => Convert.ToString(d.Value is DateOnly date ? date.ToString("yyyy-MM-dd") : d.Value, CultureInfo.InvariantCulture)!);
        values["committee"] = Committee.Name;
        Messages.Add((userId, kind, values));
    }

    public void TellOrganizer(string kind, params (string Key, object? Value)[] data)
    {
        if (Committee.MemberOf(Committee.OrganizerId) is { } organizer) Tell(organizer, kind, data);
    }

    public void TellEveryone(string kind, params (string Key, object? Value)[] data)
    {
        foreach (var member in Committee.Members.Where(m => m.Status == MemberStatus.Active)) Tell(member, kind, data);
    }

    internal static IEnumerable<Guid> AccountsIn(Committee committee) =>
        committee.Members.Where(m => m.UserId is not null).Select(m => m.UserId!.Value);
}

/// <summary>
/// Every change to a committee goes through here. It locks the committee, so two people acting at once
/// take turns; applies the change; adds it to the permanent record; and commits it all together.
/// Only then does anyone hear about it.
/// </summary>
public sealed class CommitteeWork(AppDb db, PakistanClock clock, EmailComposer emails, LiveUpdates live)
{
    /// <summary>For members. Anyone else gets "not found", so they can't tell whether the committee exists.</summary>
    public Task ChangeAsync(Guid committeeId, Guid userId, Func<Change, Task> action, CancellationToken ct) =>
        RunAsync(committeeId, userId, membersOnly: true, async change => { await action(change); return true; }, ct);

    public Task ChangeAsync(Guid committeeId, Guid userId, Action<Change> action, CancellationToken ct) =>
        ChangeAsync(committeeId, userId, change => { action(change); return Task.CompletedTask; }, ct);

    public Task<T> ChangeAsync<T>(Guid committeeId, Guid userId, Func<Change, Task<T>> action, CancellationToken ct) =>
        RunAsync(committeeId, userId, membersOnly: true, action, ct);

    /// <summary>For someone who is joining, and so isn't a member yet.</summary>
    public Task<T> JoinAsync<T>(Guid committeeId, Guid userId, Func<Change, Task<T>> action, CancellationToken ct) =>
        RunAsync(committeeId, userId, membersOnly: false, action, ct);

    /// <summary>For the app itself, such as finishing a draw.</summary>
    public Task<T> SystemAsync<T>(Guid committeeId, Func<Change, Task<T>> action, CancellationToken ct) =>
        RunAsync(committeeId, null, membersOnly: false, action, ct);

    public async Task<Guid> CreateAsync(Guid userId, Func<User, DateTimeOffset, Committee> make, Action<Change> describe, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var organizer = await db.Users.SingleAsync(u => u.Id == userId, ct);
        var committee = make(organizer, clock.Now);
        db.Committees.Add(committee);
        var change = new Change(committee, organizer, clock);
        describe(change);
        await FinishAsync(change, transaction, ct);
        return committee.Id;
    }

    private async Task<T> RunAsync<T>(Guid committeeId, Guid? userId, bool membersOnly, Func<Change, Task<T>> action, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM committees WHERE id = {committeeId} FOR UPDATE", ct);
        var committee = await db.CommitteesWithParts.SingleOrDefaultAsync(c => c.Id == committeeId, ct) ?? throw Errors.NotFound();
        var actor = userId is null ? null : await db.Users.SingleAsync(u => u.Id == userId, ct);
        var change = new Change(committee, actor, clock);
        if (membersOnly && change.Me is null) throw Errors.NotFound();

        var result = await action(change);
        await FinishAsync(change, transaction, ct);
        return result;
    }

    private async Task FinishAsync(Change change, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction, CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        await SwapActions.DropImpossibleAsync(db, change, ct);
        await CompleteWhenDoneAsync(change, ct);
        await AppendRecordAsync(change, ct);
        var notifications = await AddNotificationsAsync(change, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        change.Accounts.UnionWith(Change.AccountsIn(change.Committee));
        await live.CommitteeChangedAsync(change.Committee.Id, change.Accounts, notifications);
    }

    private async Task CompleteWhenDoneAsync(Change change, CancellationToken ct)
    {
        var committee = change.Committee;
        if (committee.Status != CommitteeStatus.Active || committee.CurrentRound is not null) return;
        var everythingPaid = !await db.Installments.AnyAsync(i => i.CommitteeId == committee.Id && i.Status != InstallmentStatus.Paid, ct);
        if (!committee.TryComplete(everythingPaid, change.Now)) return;
        change.Record("committee.completed", new { rounds = committee.Rounds.Count });
        change.TellEveryone("committee.completed");
    }

    private async Task AppendRecordAsync(Change change, CancellationToken ct)
    {
        var last = await db.Ledger.AsNoTracking().Where(e => e.CommitteeId == change.Committee.Id)
            .OrderByDescending(e => e.Sequence).FirstOrDefaultAsync(ct);
        foreach (var (type, data) in change.Entries)
        {
            last = LedgerEntry.After(last, change.Committee.Id, change.Now, type, change.ActorName, data);
            db.Ledger.Add(last);
        }
    }

    private async Task<List<Notification>> AddNotificationsAsync(Change change, CancellationToken ct)
    {
        if (change.Messages.Count == 0) return [];
        var userIds = change.Messages.Select(m => m.UserId).ToHashSet();
        var users = await db.Users.Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);
        var notifications = new List<Notification>();
        foreach (var (userId, kind, data) in change.Messages)
        {
            var notification = new Notification(userId, change.Committee.Id, kind, data, change.Now);
            notifications.Add(notification);
            db.Notifications.Add(notification);
            if (emails.ForNotification(users[userId], notification) is { } email) db.OutboxEmails.Add(email);
        }

        return notifications;
    }
}
