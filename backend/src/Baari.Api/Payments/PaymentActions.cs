using Baari.Api.Committees;
using Baari.Domain;
using Baari.Infrastructure.Data;
using Baari.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Payments;

public sealed class PaymentActions(AppDb db, CommitteeWork work, ProofStorage storage)
{
    /// <summary>A member says they paid, with proof.</summary>
    public async Task SubmitAsync(Guid id, Guid installmentId, Guid userId, PaymentDetails details, Stream? file, CancellationToken ct)
    {
        var stored = file is null ? null : await storage.SaveAsync(file, ct);
        try
        {
            await work.ChangeAsync(id, userId, async change =>
            {
                var (installment, round, member) = await FindAsync(change, installmentId, ct);
                if (member.Id != change.Me!.Id) throw Errors.NotYours();

                ProofFile? proof = null;
                if (stored is not null)
                {
                    proof = new ProofFile(stored.Name, stored.ContentType, stored.Size, stored.Sha256, userId, change.Now);
                    db.ProofFiles.Add(proof);
                }

                installment.Submit(userId, details, proof?.Id, change.Today, change.Now);
                change.Record("payment.submitted", Line(member, round, installment, details));
                change.TellOrganizer("review.needed", ("member", member.Name), ("round", round.Number), ("amount", installment.Amount));
            }, ct);
        }
        catch when (stored is not null)
        {
            storage.Delete(stored.Name);
            throw;
        }
    }

    public Task ApproveAsync(Guid id, Guid submissionId, Guid userId, CancellationToken ct) => work.ChangeAsync(id, userId, async change =>
    {
        change.RequireOrganizer();
        var (installment, round, member) = await FindBySubmissionAsync(change, submissionId, ct);
        var submission = installment.Approve(submissionId, change.Now);
        change.Record("payment.approved", Line(member, round, installment, new(submission.Method, null, submission.PaidOn, null)));
        change.Tell(member, "payment.approved", ("round", round.Number), ("amount", installment.Amount));
    }, ct);

    public Task SendBackAsync(Guid id, Guid submissionId, Guid userId, string reason, CancellationToken ct) => work.ChangeAsync(id, userId, async change =>
    {
        change.RequireOrganizer();
        var (installment, round, member) = await FindBySubmissionAsync(change, submissionId, ct);
        installment.SendBack(submissionId, reason, change.Now);
        // The reason stays between the two of them. The shared record only says it was sent back.
        change.Record("payment.sent_back", new { member = member.Name, round = round.Number, amount = installment.Amount });
        change.Tell(member, "payment.sent_back", ("round", round.Number), ("amount", installment.Amount), ("reason", reason.Trim()));
    }, ct);

    /// <summary>The organizer got the money directly, or is entering their own payment.</summary>
    public Task RecordAsync(Guid id, Guid installmentId, Guid userId, PaymentDetails details, CancellationToken ct) => work.ChangeAsync(id, userId, async change =>
    {
        change.RequireOrganizer();
        var (installment, round, member) = await FindAsync(change, installmentId, ct);
        installment.RecordByOrganizer(userId, details, change.Today, change.Now);
        change.Record("payment.recorded", Line(member, round, installment, details));
        change.Tell(member, "payment.recorded", ("round", round.Number), ("amount", installment.Amount));
    }, ct);

    public Task ReopenAsync(Guid id, Guid installmentId, Guid userId, string reason, CancellationToken ct) => work.ChangeAsync(id, userId, async change =>
    {
        change.RequireOrganizer();
        var (installment, round, member) = await FindAsync(change, installmentId, ct);
        installment.Reopen(reason, change.Now);
        change.Record("payment.reopened", new { member = member.Name, round = round.Number, amount = installment.Amount, reason = reason.Trim() });
        change.Tell(member, "payment.reopened", ("round", round.Number), ("amount", installment.Amount), ("reason", reason.Trim()));
    }, ct);

    /// <summary>A reminder the organizer sends by hand, at most once a day for each payment.</summary>
    public Task RemindAsync(Guid id, Guid installmentId, Guid userId, CancellationToken ct) => work.ChangeAsync(id, userId, async change =>
    {
        change.RequireOrganizer();
        var (installment, round, member) = await FindAsync(change, installmentId, ct);
        if (installment.Status != InstallmentStatus.Due) throw Errors.AlreadyPaid();
        if (!member.HasAccount) throw Errors.NobodyToRemind();
        var step = $"by-hand-{change.Today:yyyyMMdd}";
        if (await db.SentReminders.AnyAsync(r => r.InstallmentId == installment.Id && r.Step == step, ct)) throw Errors.RemindedRecently();

        db.SentReminders.Add(new SentReminder { InstallmentId = installment.Id, Step = step, SentAt = change.Now });
        var days = change.Today.DayNumber - round.DueDate.DayNumber;
        change.Tell(member, days > change.Committee.GraceDays ? "payment.late" : days == 0 ? "payment.today" : "payment.soon",
            ("round", round.Number), ("amount", installment.Amount), ("dueDate", round.DueDate), ("days", Math.Abs(days)));
    }, ct);

    /// <summary>
    /// Bank screenshots show balances and account numbers, so only the person who sent one and
    /// the organizer can open it. Everyone else sees that a proof exists, not the proof.
    /// </summary>
    public async Task<(Stream Content, string ContentType)> ProofAsync(Guid id, Guid submissionId, Guid userId, CancellationToken ct)
    {
        var file = await (
            from submission in db.Submissions
            join committee in db.Committees on submission.CommitteeId equals committee.Id
            join proof in db.ProofFiles on submission.ProofId equals proof.Id
            where submission.Id == submissionId && committee.Id == id
                && (committee.OrganizerId == userId || submission.SubmittedByUserId == userId)
            select new { proof.StorageName, proof.ContentType }).SingleOrDefaultAsync(ct) ?? throw Errors.NotFound();
        return (storage.OpenRead(file.StorageName) ?? throw Errors.NotFound(), file.ContentType);
    }

    private async Task<(Installment, Round, Member)> FindAsync(Change change, Guid installmentId, CancellationToken ct)
    {
        change.Committee.RequireRunning();
        var installment = await db.Installments.Include(i => i.Submissions)
            .SingleOrDefaultAsync(i => i.Id == installmentId && i.CommitteeId == change.Committee.Id, ct) ?? throw Errors.NotFound();
        return (installment, change.Committee.Rounds.Single(r => r.Id == installment.RoundId), change.Committee.GetMember(installment.MemberId));
    }

    private async Task<(Installment, Round, Member)> FindBySubmissionAsync(Change change, Guid submissionId, CancellationToken ct)
    {
        var installmentId = await db.Submissions.Where(s => s.Id == submissionId && s.CommitteeId == change.Committee.Id)
            .Select(s => (Guid?)s.InstallmentId).SingleOrDefaultAsync(ct) ?? throw Errors.NotFound();
        return await FindAsync(change, installmentId, ct);
    }

    private static object Line(Member member, Round round, Installment installment, PaymentDetails details) => new
    {
        member = member.Name,
        round = round.Number,
        amount = installment.Amount,
        method = details.Method,
        paidOn = details.PaidOn,
    };
}
