using Baari.Domain;
using Baari.Infrastructure;
using Baari.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Committees;

public sealed class CommitteeReader(AppDb db, PakistanClock clock)
{
    public async Task<CommitteeView> ForMemberAsync(Guid committeeId, Guid userId, CancellationToken ct)
    {
        var committee = await db.CommitteesWithParts.AsNoTracking().SingleOrDefaultAsync(c => c.Id == committeeId, ct);
        if (committee?.MemberOf(userId) is not { } me) throw Errors.NotFound();
        return await BuildAsync(committee, me, committee.OrganizerId == userId, ct);
    }

    /// <summary>The read-only page: names, payments and turns, but no phone numbers, proofs or links.</summary>
    public async Task<CommitteeView> ForShareLinkAsync(string token, CancellationToken ct)
    {
        var committee = await db.CommitteesWithParts.AsNoTracking().SingleOrDefaultAsync(c => c.ShareToken == token, ct) ?? throw Errors.NotFound();
        return await BuildAsync(committee, null, isOrganizer: false, ct);
    }

    public async Task<Guid> CommitteeOfShareLinkAsync(string token, CancellationToken ct) =>
        await db.Committees.Where(c => c.ShareToken == token).Select(c => (Guid?)c.Id).SingleOrDefaultAsync(ct) ?? throw Errors.NotFound();

    public async Task RequireMemberAsync(Guid committeeId, Guid userId, CancellationToken ct)
    {
        if (!await db.Members.AnyAsync(m => m.CommitteeId == committeeId && m.UserId == userId && m.Status == MemberStatus.Active, ct))
            throw Errors.NotFound();
    }

    /// <summary>Newest first, a page at a time. The same text the hashes were made from.</summary>
    public async Task<List<LedgerEntryView>> LedgerAsync(Guid committeeId, long? before, int take, CancellationToken ct) =>
        await db.Ledger.AsNoTracking()
            .Where(e => e.CommitteeId == committeeId && (before == null || e.Sequence < before))
            .OrderByDescending(e => e.Sequence).Take(Math.Clamp(take, 1, 500))
            .Select(e => new LedgerEntryView(e.Sequence, e.Body, e.PreviousHash, e.Hash))
            .ToListAsync(ct);

    /// <summary>Every proof ever sent for one payment. For the member who pays it and the organizer.</summary>
    public async Task<List<SubmissionView>> HistoryAsync(Guid committeeId, Guid installmentId, Guid userId, CancellationToken ct)
    {
        await RequireMemberAsync(committeeId, userId, ct);
        var allowed = await (
            from installment in db.Installments
            join member in db.Members on installment.MemberId equals member.Id
            join committee in db.Committees on installment.CommitteeId equals committee.Id
            where installment.Id == installmentId && committee.Id == committeeId
            select member.UserId == userId || committee.OrganizerId == userId).SingleOrDefaultAsync(ct);
        if (!allowed) throw Errors.NotFound();

        return await (
            from submission in db.Submissions.AsNoTracking()
            join file in db.ProofFiles on submission.ProofId equals file.Id into files
            from file in files.DefaultIfEmpty()
            where submission.InstallmentId == installmentId
            orderby submission.CreatedAt descending
            select new SubmissionView(submission.Id, submission.ByOrganizer, submission.Method, submission.Reference, submission.PaidOn,
                submission.Note, submission.Status, submission.Reason, file == null ? null : file.ContentType, submission.CreatedAt, submission.AnsweredAt))
            .ToListAsync(ct);
    }

    private async Task<CommitteeView> BuildAsync(Committee committee, Member? me, bool isOrganizer, CancellationToken ct)
    {
        var today = clock.Today;
        var rounds = committee.Rounds.OrderBy(r => r.Number).ToList();
        var roundById = rounds.ToDictionary(r => r.Id);
        var installments = await db.Installments.AsNoTracking().Where(i => i.CommitteeId == committee.Id).ToListAsync(ct);
        var states = installments.ToDictionary(i => i.Id, i => i.StateOn(today, roundById[i.RoundId].DueDate, committee.GraceDays));
        var perMember = installments.ToLookup(i => i.MemberId, i => states[i.Id]);
        var perRound = installments.ToLookup(i => i.RoundId);

        var reasons = me is null ? [] : await SentBackReasonsAsync(committee.Id, isOrganizer ? null : me.Id, ct);
        // Steps are also ticked off for people without an account, but nothing reaches them.
        var reminded = !isOrganizer ? [] : await (
            from reminder in db.SentReminders
            join installment in db.Installments on reminder.InstallmentId equals installment.Id
            join member in db.Members on installment.MemberId equals member.Id
            where installment.CommitteeId == committee.Id && installment.Status == InstallmentStatus.Due && member.UserId != null
            group reminder.SentAt by reminder.InstallmentId into sent
            select new { sent.Key, Last = sent.Max() }).ToDictionaryAsync(r => r.Key, r => r.Last, ct);

        var last = await db.Ledger.AsNoTracking().Where(e => e.CommitteeId == committee.Id)
            .OrderByDescending(e => e.Sequence).Select(e => new RecordView(e.Sequence, e.Hash)).FirstOrDefaultAsync(ct);
        var lastDraw = await db.Draws.Where(d => d.CommitteeId == committee.Id && d.Status == DrawStatus.Completed)
            .OrderByDescending(d => d.OpenedAt).Select(d => (Guid?)d.Id).FirstOrDefaultAsync(ct);

        return new CommitteeView(
            committee.Id, committee.Name, committee.Note, committee.Amount, committee.Pot, committee.Frequency,
            committee.FirstDueDate, committee.GraceDays, committee.RemindDaysBefore, committee.TurnMethod, committee.Status,
            committee.MemberOf(committee.OrganizerId)?.Name ?? "", isOrganizer, me?.Id, today, committee.CurrentRound?.Number,
            isOrganizer ? committee.InviteCode : null,
            isOrganizer ? committee.ShareToken : null,
            me is null ? null : committee.OpenDrawId,
            lastDraw,
            [.. committee.Members
                .Where(m => m.Status == MemberStatus.Active || isOrganizer)
                .OrderBy(m => committee.Seats.Where(s => s.MemberId == m.Id).Min(s => (int?)s.Number) ?? 0)
                .Select(m => new MemberView(
                    m.Id, m.Name, m.Status, m.HasAccount, m.UserId == committee.OrganizerId, committee.SharesOf(m.Id),
                    perMember[m.Id].Count(s => s == InstallmentState.Paid),
                    perMember[m.Id].Count(s => s == InstallmentState.PaidLate),
                    perMember[m.Id].Count(s => s == InstallmentState.Late),
                    isOrganizer ? m.Phone : null,
                    isOrganizer ? m.ClaimCode : null))],
            [.. committee.Seats.OrderBy(s => s.Number).Select(s => new SeatView(s.Id, s.MemberId, s.Number, s.Turn))],
            [.. rounds.Select(r => new RoundView(
                r.Number, r.DueDate, committee.ReceiverOf(r)?.Id,
                perRound[r.Id].Where(i => i.Status == InstallmentStatus.Paid).Sum(i => i.Amount),
                perRound[r.Id].Count(i => i.Status == InstallmentStatus.Paid),
                r.Payout is not { } p ? null : new PayoutView(p.Amount, p.Collected, p.Method,
                    isOrganizer || (me is not null && p.MemberId == me.Id) ? p.Reference : null, p.GivenOn, p.ConfirmedAt is not null, p.Problem)))],
            [.. installments.Select(i =>
            {
                var round = roundById[i.RoundId];
                return new InstallmentView(i.Id, round.Number, i.MemberId, i.Amount, states[i.Id],
                    states[i.Id] == InstallmentState.Late ? today.DayNumber - round.DueDate.DayNumber : 0,
                    i.PaidOn, i.Method, reasons.GetValueOrDefault(i.Id), reminded.TryGetValue(i.Id, out var at) ? at : null);
            }).OrderBy(i => i.Round)],
            isOrganizer ? await ReviewsAsync(committee, roundById, installments, ct) : [],
            me is null ? [] : await SwapsAsync(committee, me, isOrganizer, ct),
            last ?? new RecordView(0, null));
    }

    /// <summary>For payments still due: why the latest proof was sent back, if it was.</summary>
    private async Task<Dictionary<Guid, string>> SentBackReasonsAsync(Guid committeeId, Guid? onlyMemberId, CancellationToken ct)
    {
        var latest = await (
            from installment in db.Installments
            where installment.CommitteeId == committeeId && installment.Status == InstallmentStatus.Due
                && (onlyMemberId == null || installment.MemberId == onlyMemberId)
            select new
            {
                installment.Id,
                Latest = db.Submissions.Where(s => s.InstallmentId == installment.Id).OrderByDescending(s => s.CreatedAt)
                    .Select(s => new { s.Status, s.Reason }).FirstOrDefault(),
            }).ToListAsync(ct);
        return latest.Where(x => x.Latest is { Status: SubmissionStatus.SentBack or SubmissionStatus.Reversed, Reason: not null })
            .ToDictionary(x => x.Id, x => x.Latest!.Reason!);
    }

    private async Task<List<ReviewView>> ReviewsAsync(Committee committee, Dictionary<Guid, Round> rounds, List<Installment> installments, CancellationToken ct)
    {
        var sent = await (
            from submission in db.Submissions.AsNoTracking()
            join file in db.ProofFiles on submission.ProofId equals file.Id into files
            from file in files.DefaultIfEmpty()
            where submission.CommitteeId == committee.Id && submission.Status != SubmissionStatus.Replaced
            orderby submission.CreatedAt
            select new { Submission = submission, file.ContentType, file.Sha256 }).ToListAsync(ct);
        var installmentById = installments.ToDictionary(i => i.Id);

        return [.. sent.Where(s => s.Submission.Status == SubmissionStatus.Pending).Select(s =>
        {
            var installment = installmentById[s.Submission.InstallmentId];
            var repeats = sent
                .Where(o => o.Submission.InstallmentId != installment.Id)
                .Select(o => (Other: o.Submission,
                    SameFile: s.Sha256 != null && o.Sha256 == s.Sha256,
                    SameReference: s.Submission.Reference != null && string.Equals(o.Submission.Reference, s.Submission.Reference, StringComparison.OrdinalIgnoreCase)))
                .Where(o => o.SameFile || o.SameReference)
                .Select(o => new RepeatView(o.SameFile, installmentById[o.Other.InstallmentId].MemberId, rounds[installmentById[o.Other.InstallmentId].RoundId].Number))
                .Distinct();
            return new ReviewView(s.Submission.Id, installment.Id, installment.MemberId, rounds[installment.RoundId].Number, installment.Amount,
                s.Submission.Method, s.Submission.Reference, s.Submission.PaidOn, s.Submission.Note, s.Submission.CreatedAt, s.ContentType, [.. repeats]);
        })];
    }

    private async Task<List<SwapView>> SwapsAsync(Committee committee, Member me, bool isOrganizer, CancellationToken ct)
    {
        var open = await db.Swaps.AsNoTracking()
            .Where(s => s.CommitteeId == committee.Id && (s.Status == SwapStatus.AwaitingMember || s.Status == SwapStatus.AwaitingOrganizer))
            .OrderBy(s => s.CreatedAt).ToListAsync(ct);
        return [.. open.Select(s => new SwapView(s.Id, s.FromSeatId, s.ToSeatId, s.Note, s.Status,
            CanAccept: s.Status == SwapStatus.AwaitingMember && committee.GetSeat(s.ToSeatId).MemberId == me.Id,
            CanApprove: s.Status == SwapStatus.AwaitingOrganizer && isOrganizer,
            CanCancel: committee.GetSeat(s.FromSeatId).MemberId == me.Id || s.RequestedByUserId == me.UserId))];
    }
}
