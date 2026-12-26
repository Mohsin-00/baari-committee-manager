using Baari.Domain;
using Baari.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Committees;

public sealed record JoinPreview(
    Guid CommitteeId,
    string CommitteeName,
    string OrganizerName,
    long Amount,
    Frequency Frequency,
    int Shares,
    CommitteeStatus Status,
    string? MemberName,
    bool Open,
    bool AlreadyIn,
    bool Waiting);

public sealed record JoinResult(Guid CommitteeId, bool Joined);

public sealed class MemberActions(AppDb db, CommitteeWork work)
{
    public Task AddAsync(Guid id, Guid userId, MemberRequest request, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        var member = change.Committee.AddMember(request.Name, CommitteeActions.OptionalPhone(request.Phone), request.Shares, change.Now);
        change.Record("member.added", new { member = member.Name, shares = request.Shares });
    }, ct);

    /// <summary>Names and numbers can be corrected at any time. Shares are fixed once the committee starts.</summary>
    public Task UpdateAsync(Guid id, Guid memberId, Guid userId, UpdateMemberRequest request, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        change.Committee.RequireOpen();
        var member = change.Committee.GetMember(memberId);
        var (oldName, oldShares) = (member.Name, change.Committee.SharesOf(member.Id));
        if (request.Shares == 0 && member.UserId != change.Committee.OrganizerId) throw Errors.TooFewShares();
        if (request.Shares != oldShares) change.Committee.SetShares(member, request.Shares);
        member.Rename(request.Name, CommitteeActions.OptionalPhone(request.Phone));
        if (member.Name != oldName || request.Shares != oldShares)
            change.Record("member.changed", new { member = member.Name, was = oldName, shares = request.Shares });
    }, ct);

    /// <summary>Removes someone from the list, declines someone who asked to join, or lets a member leave. Only before it starts.</summary>
    public Task RemoveAsync(Guid id, Guid memberId, Guid userId, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        var member = change.Committee.GetMember(memberId);
        var leaving = change.Me!.Id == member.Id;
        if (!leaving) change.RequireOrganizer();
        var asked = member.Status == MemberStatus.Requested;
        change.Committee.RemoveMember(member);
        change.Record(asked ? "member.declined" : leaving ? "member.left" : "member.removed", new { member = member.Name });
        change.Tell(member, asked ? "member.declined" : "member.removed");
        if (leaving) change.TellOrganizer("member.left", ("member", member.Name));
    }, ct);

    public Task AcceptAsync(Guid id, Guid memberId, Guid userId, int shares, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        var member = change.Committee.GetMember(memberId);
        change.Committee.AcceptRequest(member, shares);
        change.Record("member.accepted", new { member = member.Name, shares });
        change.Tell(member, "member.accepted");
    }, ct);

    /// <summary>The person asking is already on the list, so they get that place and not a second one.</summary>
    public Task MatchAsync(Guid id, Guid memberId, Guid userId, Guid listedId, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        var (asking, listed) = (change.Committee.GetMember(memberId), change.Committee.GetMember(listedId));
        change.Committee.MatchRequest(asking, listed);
        change.Record("member.matched", new { member = listed.Name, asked = asking.Name });
        change.Tell(listed, "member.accepted");
    }, ct);

    /// <summary>Takes a place back when the wrong person used its personal link.</summary>
    public Task UnlinkAsync(Guid id, Guid memberId, Guid userId, CancellationToken ct) => work.ChangeAsync(id, userId, change =>
    {
        change.RequireOrganizer();
        var member = change.Committee.GetMember(memberId);
        change.Committee.Unlink(member);
        change.Record("member.unlinked", new { member = member.Name });
    }, ct);

    public async Task<JoinPreview> PreviewAsync(string code, Guid? userId, CancellationToken ct)
    {
        var (committeeId, memberId) = await ResolveAsync(code, ct);
        var committee = await db.CommitteesWithParts.AsNoTracking().SingleAsync(c => c.Id == committeeId, ct);
        var mine = userId is null ? null : committee.Members.SingleOrDefault(m => m.UserId == userId);
        return new JoinPreview(committee.Id, committee.Name, committee.MemberOf(committee.OrganizerId)?.Name ?? "",
            committee.Amount, committee.Frequency, committee.Seats.Count, committee.Status,
            memberId is null ? null : committee.GetMember(memberId.Value).Name, Open: memberId is not null || committee.TakesRequests,
            AlreadyIn: mine?.Status == MemberStatus.Active, Waiting: memberId is null && mine?.Status == MemberStatus.Requested);
    }

    /// <summary>
    /// The group link only asks to join, because it gets forwarded. A personal link was made for one
    /// listed member and gives them their place right away.
    /// </summary>
    public async Task<JoinResult> JoinAsync(string code, Guid userId, CancellationToken ct)
    {
        var (committeeId, memberId) = await ResolveAsync(code, ct);
        return await work.JoinAsync(committeeId, userId, change =>
        {
            if (memberId is { } listed)
            {
                var member = change.Committee.GetMember(listed);
                change.Committee.Claim(member, change.Actor);
                change.Record("member.joined", new { member = member.Name });
                change.TellOrganizer("member.joined", ("member", member.Name));
                return Task.FromResult(new JoinResult(committeeId, Joined: true));
            }

            var asking = change.Committee.AskToJoin(change.Actor, change.Now);
            change.Record("member.asked", new { member = asking.Name });
            change.TellOrganizer("member.asked", ("member", asking.Name));
            return Task.FromResult(new JoinResult(committeeId, Joined: false));
        }, ct);
    }

    private async Task<(Guid CommitteeId, Guid? MemberId)> ResolveAsync(string code, CancellationToken ct)
    {
        var normalized = code.Trim().ToUpperInvariant();
        var personal = await db.Members.Where(m => m.ClaimCode == normalized).Select(m => new { m.CommitteeId, m.Id }).SingleOrDefaultAsync(ct);
        if (personal is not null) return (personal.CommitteeId, personal.Id);
        var group = await db.Committees.Where(c => c.InviteCode == normalized).Select(c => (Guid?)c.Id).SingleOrDefaultAsync(ct);
        return (group ?? throw Errors.NotFound(), null);
    }
}
