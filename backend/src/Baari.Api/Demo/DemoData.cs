using Baari.Api.Auth;
using Baari.Api.Committees;
using Baari.Api.Draws;
using Baari.Api.Payments;
using Baari.Api.Reminders;
using Baari.Api.Swaps;
using Baari.Domain;
using Baari.Infrastructure;
using Baari.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Demo;

/// <summary>
/// Fills an empty database with a few committees to look around in. It moves the clock back and then
/// uses the same code people's clicks do, so the record, reminders and draw are all real.
/// Turned on with Seed:Demo.
/// </summary>
public static class DemoData
{
    public const string Password = "demo1234";

    public static void AddTo(IServiceCollection services, IConfiguration config)
    {
        if (config.GetValue("Seed:Demo", false)) services.AddSingleton(new AdjustableClock(TimeProvider.System)).AddSingleton<TimeProvider>(p => p.GetRequiredService<AdjustableClock>());
    }

    public static async Task SeedAsync(IServiceProvider services, CancellationToken ct)
    {
        if (services.GetService<AdjustableClock>() is not { } clock) return;
        await using (var scope = services.CreateAsyncScope())
            if (await scope.ServiceProvider.GetRequiredService<AppDb>().Users.AnyAsync(ct)) return;

        services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DemoData)).LogInformation("Filling the empty database with sample data. This happens once and takes a few seconds.");
        try
        {
            await new Story(services, clock, ct).TellAsync();
        }
        finally
        {
            clock.Reset();
        }
    }

    private sealed class Story(IServiceProvider services, AdjustableClock clock, CancellationToken ct)
    {
        private readonly DateOnly _today = new PakistanClock(clock).Today;
        private readonly Dictionary<string, Guid> _users = [];
        private int _receipt;
        private int _reusable;
        private bool _newStory = true;
        private DateOnly _now;

        public async Task TellAsync()
        {
            // The family committee's fifth payment was due four days ago, so there is something late to look at.
            var familyFirstDue = _today.AddDays(-4).AddMonths(-4);
            GoTo(familyFirstDue.AddDays(-12));
            string[] names = ["Ayesha Khan", "Bilal Ahmed", "Fatima Noor", "Usman Tariq", "Hira Saleem"];
            for (var i = 0; i < names.Length; i++) await SignUpAsync(names[i], $"0300{string.Concat(Enumerable.Repeat(i + 1, 7))}");

            await FamilyAsync(familyFirstDue);
            _newStory = true;
            await BazaarAsync();
            _newStory = true;
            await OfficeAsync();

            await UseAsync<ReminderService>(reminders => reminders.SendDueAsync(ct));
            // Old news has been read. What happened in the last two days is still waiting.
            clock.Reset();
            var recent = clock.GetUtcNow().AddDays(-2);
            await UseAsync<AppDb>(db => db.Notifications.Where(n => n.CreatedAt < recent)
                .ExecuteUpdateAsync(set => set.SetProperty(n => n.ReadAt, n => n.CreatedAt), ct));
            // The emails of all those months would go out together now.
            await UseAsync<AppDb>(db => db.OutboxEmails.Where(e => e.CreatedAt < recent).ExecuteDeleteAsync(ct));
        }

        /// <summary>Ten shares, order drawn live, four rounds behind it and the fifth half collected.</summary>
        private async Task FamilyAsync(DateOnly firstDue)
        {
            var id = await CreateAsync("Ayesha Khan", "Khan family committee", 10_000, Frequency.Monthly, firstDue, TurnMethod.DrawOnce,
                [("Bilal Ahmed", 1), ("Fatima Noor", 1), ("Usman Tariq", 2), ("Hira Saleem", 1), ("Nani Jan", 1), ("Imran Chacha", 1), ("Sana Malik", 1), ("Zubair Ali", 1)]);
            await JoinAsync(id, ["Bilal Ahmed", "Fatima Noor", "Usman Tariq", "Hira Saleem"]);
            GoTo(firstDue.AddDays(-9), hour: 20);
            await DrawAsync(id, "Ayesha Khan", ["Ayesha Khan", "Bilal Ahmed", "Fatima Noor", "Usman Tariq", "Hira Saleem"]);

            string[] online = ["Bilal Ahmed", "Fatima Noor", "Usman Tariq", "Hira Saleem"];
            string[] cash = ["Ayesha Khan", "Nani Jan", "Imran Chacha", "Sana Malik", "Zubair Ali"];
            for (var round = 1; round <= 4; round++)
            {
                var due = firstDue.AddMonths(round - 1);
                GoTo(due.AddDays(-2), hour: 11);
                await RemindAsync();
                foreach (var name in cash) await RecordAsync(id, round, name, due.AddDays(-2));
                foreach (var name in online)
                {
                    var late = name == "Usman Tariq" && round is (2 or 3);
                    GoTo(due.AddDays(late ? 3 : -1), hour: late ? 18 : 13);
                    if (late) await RemindAsync();
                    if (name == "Hira Saleem" && round == 3)
                    {
                        await PayAsync(id, round, name, due.AddDays(-1));
                        await AnswerAsync(id, name, "The screenshot is cut off. Please show the amount and the date.");
                    }

                    await PayAsync(id, round, name, _now);
                    await AnswerAsync(id, name);
                }

                GoTo(due.AddDays(3), hour: 19);
                await HandOverAsync(id, round);
                if (round == 2) await SwapAsync(id);
            }

            var current = firstDue.AddMonths(4);
            GoTo(current.AddDays(-2), hour: 10);
            await RemindAsync();
            foreach (var name in new[] { "Ayesha Khan", "Nani Jan", "Imran Chacha", "Sana Malik" }) await RecordAsync(id, 5, name, current.AddDays(-2));
            await PayAsync(id, 5, "Fatima Noor", current.AddDays(-2));
            await AnswerAsync(id, "Fatima Noor");
            GoTo(current.AddDays(1), hour: 10);
            await RemindAsync();
            GoTo(current.AddDays(3), hour: 16);
            // Hira sends last month's screenshot again. The organizer gets a warning when checking it.
            await PayAsync(id, 5, "Hira Saleem", current.AddDays(3), reuse: true);
            await PayAsync(id, 5, "Bilal Ahmed", current.AddDays(-1));
        }

        /// <summary>A small weekly committee that draws one name every round. The third draw is still to be opened.</summary>
        private async Task BazaarAsync()
        {
            var firstDue = _today.AddDays(2 - 14);
            GoTo(firstDue.AddDays(-3));
            var id = await CreateAsync("Bilal Ahmed", "Bazaar weekly", 2_000, Frequency.Weekly, firstDue, TurnMethod.DrawEachRound,
                [("Ayesha Khan", 1), ("Usman Tariq", 1), ("Rashid Bhai", 1), ("Kamran", 1)]);
            await JoinAsync(id, ["Ayesha Khan", "Usman Tariq"]);
            await UseAsync<CommitteeActions>(a => a.StartAsync(id, _users["Bilal Ahmed"], 0, ct));
            for (var round = 1; round <= 2; round++)
            {
                var due = firstDue.AddDays(7 * (round - 1));
                GoTo(due, hour: 12);
                foreach (var name in new[] { "Bilal Ahmed", "Ayesha Khan", "Usman Tariq", "Rashid Bhai", "Kamran" }) await RecordAsync(id, round, name, due);
                GoTo(due, hour: 21);
                await DrawAsync(id, "Bilal Ahmed", ["Bilal Ahmed", "Ayesha Khan"]);
                await HandOverAsync(id, round);
            }
        }

        /// <summary>Everyone has joined and nothing has started: ready to try the live draw.</summary>
        private async Task OfficeAsync()
        {
            GoTo(_today.AddDays(-1), hour: 15);
            var id = await CreateAsync("Ayesha Khan", "Office BC", 25_000, Frequency.Monthly, _today.AddDays(10), TurnMethod.DrawOnce,
                [("Bilal Ahmed", 1), ("Fatima Noor", 1), ("Usman Tariq", 1), ("Hira Saleem", 1), ("Danish", 1)]);
            await JoinAsync(id, ["Bilal Ahmed", "Fatima Noor", "Usman Tariq", "Hira Saleem"]);
        }

        // ── Small steps ────────────────────────────────────────────────

        /// <summary>Moves to a day and hour, or a few minutes on if that has already passed: a record never runs backwards.</summary>
        private void GoTo(DateOnly day, int hour = 12)
        {
            _now = day;
            // Pakistan is five hours ahead of UTC.
            var moment = new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, Random.Shared.Next(0, 50))), TimeSpan.FromHours(5));
            var soonest = clock.GetUtcNow().AddMinutes(Random.Shared.Next(3, 9));
            clock.MoveTo(_newStory || moment > soonest ? moment : soonest);
            _newStory = false;
        }

        private async Task SignUpAsync(string name, string phone)
        {
            var email = $"{name.Split(' ')[0].ToLowerInvariant()}@example.com";
            _users[name] = (await AskAsync<AuthService, IssuedSession>(auth => auth.RegisterAsync(name, phone, email, Password, "en", ct))).User.Id;
        }

        private Task<Guid> CreateAsync(string organizer, string name, long amount, Frequency frequency, DateOnly firstDue, TurnMethod method, (string Name, int Shares)[] members) =>
            AskAsync<CommitteeActions, Guid>(actions => actions.CreateAsync(_users[organizer], new CreateCommitteeRequest(
                new TermsRequest(name, null, amount, frequency, firstDue, 0, 3, method), 1,
                [.. members.Select(m => new MemberRequest(m.Name, null, m.Shares))]), ct));

        private async Task JoinAsync(Guid id, string[] names)
        {
            foreach (var name in names)
            {
                var code = await AskAsync<AppDb, string>(db => db.Members.Where(m => m.CommitteeId == id && m.Name == name).Select(m => m.ClaimCode!).SingleAsync(ct));
                await UseAsync<MemberActions>(actions => actions.JoinAsync(code, _users[name], ct));
            }
        }

        private async Task DrawAsync(Guid id, string organizer, string[] marking)
        {
            var drawId = await AskAsync<DrawActions, Guid>(draws => draws.OpenAsync(id, _users[organizer], ct));
            foreach (var name in marking) await UseAsync<DrawActions>(draws => draws.MarkAsync(id, drawId, _users[name], Hashing.RandomHex(16), ct));
            await UseAsync<DrawActions>(draws => draws.StartAsync(id, drawId, _users[organizer], ct));
            clock.Advance(TimeSpan.FromMinutes(4));
            await UseAsync<DrawActions>(draws => draws.FinishAsync(id, drawId, ct));
        }

        private async Task<(Guid Installment, Guid Organizer)> FindAsync(Guid id, int round, string name) => await AskAsync<AppDb, (Guid, Guid)>(async db =>
        {
            var found = await (
                from i in db.Installments
                join r in db.Rounds on i.RoundId equals r.Id
                join m in db.Members on i.MemberId equals m.Id
                join c in db.Committees on i.CommitteeId equals c.Id
                where c.Id == id && r.Number == round && m.Name == name
                select new { i.Id, c.OrganizerId }).SingleAsync(ct);
            return (found.Id, found.OrganizerId);
        });

        private async Task RecordAsync(Guid id, int round, string name, DateOnly paidOn)
        {
            var (installment, organizer) = await FindAsync(id, round, name);
            await UseAsync<PaymentActions>(a => a.RecordAsync(id, installment, organizer, new PaymentDetails(PaymentMethod.Cash, null, paidOn, null), ct));
        }

        private async Task PayAsync(Guid id, int round, string name, DateOnly paidOn, bool reuse = false)
        {
            var (installment, _) = await FindAsync(id, round, name);
            var wallet = name is "Hira Saleem" or "Usman Tariq";
            using var picture = new MemoryStream();
            await using (var source = typeof(DemoData).Assembly.GetManifestResourceStream(wallet ? "wallet.png" : "transfer.png")!) await source.CopyToAsync(picture, ct);
            // Picture viewers ignore anything after the end of a PNG, so this makes each receipt a different file.
            var number = reuse ? _reusable : ++_receipt;
            if (name == "Hira Saleem") _reusable = number;
            picture.Write(BitConverter.GetBytes(number));
            picture.Position = 0;
            var details = new PaymentDetails(wallet ? PaymentMethod.JazzCash : PaymentMethod.BankTransfer, reuse ? null : $"TID{48213000 + number * 137}", paidOn, null);
            await UseAsync<PaymentActions>(a => a.SubmitAsync(id, installment, _users[name], details, picture, ct));
        }

        private async Task AnswerAsync(Guid id, string name, string? sendBack = null)
        {
            clock.Advance(TimeSpan.FromMinutes(42));
            var (submission, organizer) = await AskAsync<AppDb, (Guid, Guid)>(async db =>
            {
                var found = await (from s in db.Submissions
                    join i in db.Installments on s.InstallmentId equals i.Id
                    join m in db.Members on i.MemberId equals m.Id
                    join c in db.Committees on s.CommitteeId equals c.Id
                    where c.Id == id && m.Name == name && s.Status == SubmissionStatus.Pending
                    select new { s.Id, c.OrganizerId }).SingleAsync(ct);
                return (found.Id, found.OrganizerId);
            });
            await UseAsync<PaymentActions>(a => sendBack is null ? a.ApproveAsync(id, submission, organizer, ct) : a.SendBackAsync(id, submission, organizer, sendBack, ct));
        }

        private async Task HandOverAsync(Guid id, int round)
        {
            var (organizer, receiver) = await AskAsync<AppDb, (Guid, Guid?)>(async db =>
            {
                var committee = await db.CommitteesWithParts.AsNoTracking().SingleAsync(c => c.Id == id, ct);
                return (committee.OrganizerId, committee.HolderOf(committee.ReceiverOf(committee.Rounds.Single(r => r.Number == round))!).UserId);
            });
            await UseAsync<PayoutActions>(a => a.GiveAsync(id, round, organizer, new Handover(PaymentMethod.BankTransfer, null, _now), false, ct));
            clock.Advance(TimeSpan.FromMinutes(25));
            if (receiver is { } userId) await UseAsync<PayoutActions>(a => a.ConfirmAsync(id, round, userId, ct));
        }

        /// <summary>Two members with an account and a turn still ahead trade places.</summary>
        private async Task SwapAsync(Guid id)
        {
            var (from, to, asker, other, organizer) = await AskAsync<AppDb, (Guid, Guid, Guid, Guid, Guid)>(async db =>
            {
                var c = await db.CommitteesWithParts.AsNoTracking().SingleAsync(x => x.Id == id, ct);
                var ahead = c.Seats.Where(s => s.Turn > 5 && c.HolderOf(s).HasAccount && c.HolderOf(s).UserId != c.OrganizerId).OrderBy(s => s.Turn).DistinctBy(s => s.MemberId).ToList();
                return ahead.Count < 2 ? default : (ahead[^1].Id, ahead[0].Id, c.HolderOf(ahead[^1]).UserId!.Value, c.HolderOf(ahead[0]).UserId!.Value, c.OrganizerId);
            });
            if (from == default) return;
            await UseAsync<SwapActions>(a => a.AskAsync(id, asker, new SwapRequestBody(from, to, "My brother's wedding is that month."), ct));
            var swap = await AskAsync<AppDb, Guid>(db => db.Swaps.Where(s => s.CommitteeId == id).Select(s => s.Id).SingleAsync(ct));
            clock.Advance(TimeSpan.FromMinutes(33));
            await UseAsync<SwapActions>(a => a.AcceptAsync(id, swap, other, ct));
            await UseAsync<SwapActions>(a => a.ApproveAsync(id, swap, organizer, ct));
        }

        private Task RemindAsync() => UseAsync<ReminderService>(reminders => reminders.SendDueAsync(ct));

        private Task UseAsync<TService>(Func<TService, Task> use) where TService : notnull =>
            AskAsync<TService, bool>(async service => { await use(service); return true; });

        private async Task<TResult> AskAsync<TService, TResult>(Func<TService, Task<TResult>> ask) where TService : notnull
        {
            await using var scope = services.CreateAsyncScope();
            return await ask(scope.ServiceProvider.GetRequiredService<TService>());
        }
    }
}
