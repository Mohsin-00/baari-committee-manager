using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using Baari.Domain;

namespace Baari.Api.Committees;

public sealed record TermsRequest(
    [Required(ErrorMessage = "required"), StringLength(80, ErrorMessage = "too_long")] string Name,
    [StringLength(500, ErrorMessage = "too_long")] string? Note,
    [Range(100, 10_000_000, ErrorMessage = "amount_range")] long Amount,
    Frequency Frequency,
    DateOnly FirstDueDate,
    [Range(0, 15, ErrorMessage = "range")] int GraceDays,
    [Range(0, 7, ErrorMessage = "range")] int RemindDaysBefore,
    TurnMethod TurnMethod)
{
    public CommitteeTerms ToTerms() => new(Name, Note, Amount, Frequency, FirstDueDate, GraceDays, RemindDaysBefore, TurnMethod);
}

public sealed record MemberRequest(
    [Required(ErrorMessage = "required"), StringLength(80, ErrorMessage = "too_long")] string Name,
    [StringLength(24, ErrorMessage = "too_long")] string? Phone,
    [Range(1, 10, ErrorMessage = "range")] int Shares);

public sealed record CreateCommitteeRequest(
    [Required(ErrorMessage = "required")] TermsRequest Terms,
    [Range(0, 10, ErrorMessage = "range")] int OrganizerShares,
    [Required(ErrorMessage = "required"), MaxLength(Committee.MaxSeats, ErrorMessage = "too_long")] List<MemberRequest> Members);

public sealed record DetailsRequest(
    [Required(ErrorMessage = "required"), StringLength(80, ErrorMessage = "too_long")] string Name,
    [StringLength(500, ErrorMessage = "too_long")] string? Note,
    [Range(0, 7, ErrorMessage = "range")] int RemindDaysBefore);

public sealed record StartRequest([Range(0, Committee.MaxSeats, ErrorMessage = "range")] int SettledRounds);

public sealed record OrderRequest([Required(ErrorMessage = "required")] List<Guid> SeatIds);

public sealed record SharingRequest(bool Enabled);

public sealed class CommitteeActions(CommitteeWork work, CommitteeReader reader)
{
    public Task<Guid> CreateAsync(Guid userId, CreateCommitteeRequest request, CancellationToken ct) =>
        work.CreateAsync(userId,
            (organizer, now) =>
            {
                var committee = Committee.Create(organizer, request.Terms.ToTerms(), request.OrganizerShares, now);
                foreach (var member in request.Members) committee.AddMember(member.Name, OptionalPhone(member.Phone), member.Shares, now);
                return committee;
            },
            change =>
            {
                change.Record("committee.created", TermsOf(change.Committee));
                foreach (var member in change.Committee.Members)
                    change.Record("member.added", new { member = member.Name, shares = change.Committee.SharesOf(member.Id) });
            }, ct);

    public Task UpdateTermsAsync(Guid id, Guid userId, TermsRequest request, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        change.Committee.UpdateTerms(request.ToTerms(), change.Now);
        change.Record("committee.terms_changed", TermsOf(change.Committee));
    }, ct);

    public Task UpdateDetailsAsync(Guid id, Guid userId, DetailsRequest request, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        change.Committee.UpdateDetails(request.Name, request.Note, request.RemindDaysBefore);
        change.Record("committee.details_changed", new { name = change.Committee.Name, remindDaysBefore = change.Committee.RemindDaysBefore });
    }, ct);

    public Task SetOrderAsync(Guid id, Guid userId, List<Guid> seatIds, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        var before = change.Committee.Seats.OrderBy(s => s.Turn).Select(s => s.Id).ToList();
        change.Committee.SetOrder(seatIds);
        // Moving someone and moving them back isn't news.
        if (!before.SequenceEqual(seatIds)) change.Record("order.set", new { order = OrderOf(change.Committee) });
    }, ct);

    public Task StartAsync(Guid id, Guid userId, int settledRounds, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        change.Committee.Start(change.Now, settledRounds);
        Announce(change, settledRounds);
    }, ct);

    public Task CancelAsync(Guid id, Guid userId, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        change.Committee.Cancel(change.Now);
        change.Record("committee.cancelled", new { });
        change.TellEveryone("committee.cancelled");
    }, ct);

    public Task SetSharingAsync(Guid id, Guid userId, bool enabled, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        change.Committee.SetSharing(enabled);
        change.Record(enabled ? "sharing.on" : "sharing.off", new { });
    }, ct);

    /// <summary>The register as a spreadsheet: one row per member, one column per round.</summary>
    public async Task<byte[]> ExportAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var view = await reader.ForMemberAsync(id, userId, ct);
        var cells = view.Installments.ToDictionary(i => (i.MemberId, i.Round));
        var csv = new StringBuilder();
        csv.AppendJoin(',', ["Member", "Shares", .. view.Rounds.Select(r => $"Round {r.Number} ({r.DueDate:yyyy-MM-dd})")]).Append("\r\n");
        foreach (var member in view.Members.Where(m => m.Shares > 0))
        {
            csv.AppendJoin(',', [Cell(member.Name), member.Shares.ToString(CultureInfo.InvariantCulture),
                .. view.Rounds.Select(r => cells.TryGetValue((member.Id, r.Number), out var i) ? Describe(i) : "")]).Append("\r\n");
        }

        var receivers = view.Rounds.Select(r => view.Seats.SingleOrDefault(s => s.Id == r.ReceiverSeatId))
            .Select(s => s is null ? "" : Cell(view.Members.Single(m => m.Id == s.MemberId).Name));
        csv.AppendJoin(',', ["Receives the pot", "", .. receivers]).Append("\r\n");
        // The byte order mark makes Excel read Urdu names correctly.
        return [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(csv.ToString())];

        static string Describe(InstallmentView i) => i.State switch
        {
            InstallmentState.Paid => $"Paid {i.PaidOn:yyyy-MM-dd}",
            InstallmentState.PaidLate => $"Paid late {i.PaidOn:yyyy-MM-dd}",
            InstallmentState.InReview => "Waiting for check",
            InstallmentState.Late => $"Late {i.DaysLate} days",
            _ => "Due",
        };

        static string Cell(string text)
        {
            // A name like "=cmd()" must stay text when the file is opened in a spreadsheet.
            var safe = text.Length > 0 && "=+-@\t\r".Contains(text[0]) ? "'" + text : text;
            return $"\"{safe.Replace("\"", "\"\"")}\"";
        }
    }

    /// <summary>The start of a committee, whether by hand or by the end of a draw.</summary>
    public static void Announce(Change change, int settledRounds)
    {
        var committee = change.Committee;
        change.Record("committee.started", new
        {
            people = committee.Rounds[0].Installments.Count,
            rounds = committee.Rounds.Count,
            pot = committee.Pot,
            firstDueDate = committee.FirstDueDate,
            settledRounds,
            order = committee.TurnMethod == TurnMethod.DrawEachRound ? null : OrderOf(committee),
        });
        foreach (var member in committee.Members)
        {
            var turns = committee.Seats.Where(s => s.MemberId == member.Id && s.Turn is not null).Select(s => s.Turn!.Value).Order().ToList();
            change.Tell(member, "committee.started",
                ("turns", turns.Count == 0 ? null : string.Join(", ", turns)),
                ("date", turns.Count == 0 ? null : committee.Rounds.Single(r => r.Number == turns[0]).DueDate));
        }
    }

    public static string? OptionalPhone(string? phone) => string.IsNullOrWhiteSpace(phone) ? null : PhoneNumber.Normalize(phone);

    private static object TermsOf(Committee committee) => new
    {
        name = committee.Name,
        amount = committee.Amount,
        frequency = committee.Frequency,
        firstDueDate = committee.FirstDueDate,
        graceDays = committee.GraceDays,
        turnMethod = committee.TurnMethod,
    };

    private static List<string> OrderOf(Committee committee) =>
        [.. committee.Seats.OrderBy(s => s.Turn).Select(s => committee.HolderOf(s).Name)];
}
