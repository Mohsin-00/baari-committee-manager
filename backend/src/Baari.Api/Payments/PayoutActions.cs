using Baari.Api.Committees;
using Baari.Domain;
using Baari.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Payments;

public sealed class PayoutActions(AppDb db, CommitteeWork work)
{
    public Task GiveAsync(Guid id, int roundNumber, Guid userId, Handover handover, bool acceptShort, CancellationToken ct) => work.ChangeAsync(id, userId, async change =>
    {
        change.RequireOrganizer();
        var round = Find(change, roundNumber);
        var collected = await db.Installments.Where(i => i.RoundId == round.Id && i.Status == InstallmentStatus.Paid).SumAsync(i => i.Amount, ct);
        var payout = change.Committee.GivePot(round, handover, collected, acceptShort, change.Today, change.Now);
        var receiver = change.Committee.GetMember(payout.MemberId);
        change.Record("payout.given", new
        {
            member = receiver.Name, round = round.Number, amount = payout.Amount, collected, method = payout.Method, givenOn = payout.GivenOn,
        });
        change.Tell(receiver, "payout.given", ("round", round.Number), ("amount", payout.Amount));
    }, ct);

    public Task UndoAsync(Guid id, int roundNumber, Guid userId, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        var round = Find(change, roundNumber);
        var payout = change.Committee.TakeBackPot(round);
        var receiver = change.Committee.GetMember(payout.MemberId);
        change.Record("payout.undone", new { member = receiver.Name, round = round.Number, amount = payout.Amount });
        change.Tell(receiver, "payout.undone", ("round", round.Number), ("amount", payout.Amount));
    }, ct);

    public Task ConfirmAsync(Guid id, int roundNumber, Guid userId, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        var (round, payout) = Received(change, roundNumber);
        payout.Confirm(change.Now);
        change.Record("payout.confirmed", new { member = change.Me!.Name, round = round.Number, amount = payout.Amount });
        change.TellOrganizer("payout.confirmed", ("member", change.Me.Name), ("round", round.Number), ("amount", payout.Amount));
    }, ct);

    public Task ReportProblemAsync(Guid id, int roundNumber, Guid userId, string problem, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        var (round, payout) = Received(change, roundNumber);
        change.Committee.ReportProblem(payout, problem);
        change.Record("payout.problem", new { member = change.Me!.Name, round = round.Number, amount = payout.Amount, problem = payout.Problem });
        change.TellOrganizer("payout.problem", ("member", change.Me.Name), ("round", round.Number), ("problem", payout.Problem));
    }, ct);

    private static (Round, Payout) Received(Change change, int roundNumber)
    {
        var round = Find(change, roundNumber);
        var payout = round.Payout ?? throw Errors.NotGiven();
        return payout.MemberId == change.Me!.Id ? (round, payout) : throw Errors.NotYours();
    }

    private static Round Find(Change change, int number) =>
        change.Committee.Rounds.SingleOrDefault(r => r.Number == number) ?? throw Errors.NotFound();
}
