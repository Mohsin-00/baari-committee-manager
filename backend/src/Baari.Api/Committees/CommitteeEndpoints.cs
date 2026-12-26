using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baari.Api.Auth;
using Baari.Api.Common;

namespace Baari.Api.Committees;

public sealed record UpdateMemberRequest(
    [Required(ErrorMessage = "required"), StringLength(80, ErrorMessage = "too_long")] string Name,
    [StringLength(24, ErrorMessage = "too_long")] string? Phone,
    [Range(0, 10, ErrorMessage = "range")] int Shares);

public sealed record AcceptMemberRequest([Range(1, 10, ErrorMessage = "range")] int Shares);

public sealed record MatchMemberRequest(Guid ListedId);

public sealed record CreatedView(Guid Id);

public static class CommitteeEndpoints
{
    public static void MapCommittees(this IEndpointRouteBuilder api)
    {
        api.MapGet("/dashboard", (ClaimsPrincipal user, Dashboard dashboard, CancellationToken ct) => dashboard.ForAsync(user.Id(), ct))
            .RequireAuthorization().WithTags("Committees");

        var committees = api.MapGroup("/committees").RequireAuthorization().WithTags("Committees");

        committees.MapPost("/", async (CreateCommitteeRequest request, ClaimsPrincipal user, CommitteeActions actions, CancellationToken ct) =>
            new CreatedView(await actions.CreateAsync(user.Id(), request, ct)));

        committees.MapGet("/{id:guid}", (Guid id, ClaimsPrincipal user, CommitteeReader reader, CancellationToken ct) =>
            reader.ForMemberAsync(id, user.Id(), ct));

        committees.MapPut("/{id:guid}/terms", (Guid id, TermsRequest request, ClaimsPrincipal user, CommitteeActions actions, CancellationToken ct) =>
            Done(actions.UpdateTermsAsync(id, user.Id(), request, ct)));

        committees.MapPut("/{id:guid}/details", (Guid id, DetailsRequest request, ClaimsPrincipal user, CommitteeActions actions, CancellationToken ct) =>
            Done(actions.UpdateDetailsAsync(id, user.Id(), request, ct)));

        committees.MapPut("/{id:guid}/order", (Guid id, OrderRequest request, ClaimsPrincipal user, CommitteeActions actions, CancellationToken ct) =>
            Done(actions.SetOrderAsync(id, user.Id(), request.SeatIds, ct)));

        committees.MapPost("/{id:guid}/start", (Guid id, StartRequest request, ClaimsPrincipal user, CommitteeActions actions, CancellationToken ct) =>
            Done(actions.StartAsync(id, user.Id(), request.SettledRounds, ct)));

        committees.MapPost("/{id:guid}/cancel", (Guid id, ClaimsPrincipal user, CommitteeActions actions, CancellationToken ct) =>
            Done(actions.CancelAsync(id, user.Id(), ct)));

        committees.MapPut("/{id:guid}/sharing", (Guid id, SharingRequest request, ClaimsPrincipal user, CommitteeActions actions, CancellationToken ct) =>
            Done(actions.SetSharingAsync(id, user.Id(), request.Enabled, ct)));

        committees.MapGet("/{id:guid}/ledger", async (Guid id, long? before, int? take, ClaimsPrincipal user, CommitteeReader reader, CancellationToken ct) =>
        {
            await reader.RequireMemberAsync(id, user.Id(), ct);
            return await reader.LedgerAsync(id, before, take ?? 50, ct);
        });

        committees.MapGet("/{id:guid}/register.csv", async (Guid id, ClaimsPrincipal user, CommitteeActions actions, CancellationToken ct) =>
            Results.File(await actions.ExportAsync(id, user.Id(), ct), "text/csv; charset=utf-8", "register.csv"));

        var members = committees.MapGroup("/{id:guid}/members").WithTags("Members");

        members.MapPost("/", (Guid id, MemberRequest request, ClaimsPrincipal user, MemberActions actions, CancellationToken ct) =>
            Done(actions.AddAsync(id, user.Id(), request, ct)));

        members.MapPut("/{memberId:guid}", (Guid id, Guid memberId, UpdateMemberRequest request, ClaimsPrincipal user, MemberActions actions, CancellationToken ct) =>
            Done(actions.UpdateAsync(id, memberId, user.Id(), request, ct)));

        members.MapDelete("/{memberId:guid}", (Guid id, Guid memberId, ClaimsPrincipal user, MemberActions actions, CancellationToken ct) =>
            Done(actions.RemoveAsync(id, memberId, user.Id(), ct)));

        members.MapPost("/{memberId:guid}/accept", (Guid id, Guid memberId, AcceptMemberRequest request, ClaimsPrincipal user, MemberActions actions, CancellationToken ct) =>
            Done(actions.AcceptAsync(id, memberId, user.Id(), request.Shares, ct)));

        members.MapPost("/{memberId:guid}/match", (Guid id, Guid memberId, MatchMemberRequest request, ClaimsPrincipal user, MemberActions actions, CancellationToken ct) =>
            Done(actions.MatchAsync(id, memberId, user.Id(), request.ListedId, ct)));

        members.MapPost("/{memberId:guid}/unlink", (Guid id, Guid memberId, ClaimsPrincipal user, MemberActions actions, CancellationToken ct) =>
            Done(actions.UnlinkAsync(id, memberId, user.Id(), ct)));

        // Anyone holding a link can see what they're being invited to. Codes are limited per address so they can't be guessed.
        var join = api.MapGroup("/join/{code}").RequireRateLimiting(Limits.Guessable).WithTags("Joining");

        join.MapGet("/", (string code, ClaimsPrincipal user, MemberActions actions, CancellationToken ct) =>
            actions.PreviewAsync(code, user.Identity?.IsAuthenticated == true ? user.Id() : null, ct));

        join.MapPost("/", (string code, ClaimsPrincipal user, MemberActions actions, CancellationToken ct) =>
            actions.JoinAsync(code, user.Id(), ct)).RequireAuthorization();

        var shared = api.MapGroup("/shared/{token}").RequireRateLimiting(Limits.Guessable).WithTags("Read-only link");

        shared.MapGet("/", (string token, CommitteeReader reader, CancellationToken ct) => reader.ForShareLinkAsync(token, ct));

        shared.MapGet("/ledger", async (string token, long? before, int? take, CommitteeReader reader, CancellationToken ct) =>
            await reader.LedgerAsync(await reader.CommitteeOfShareLinkAsync(token, ct), before, take ?? 50, ct));
    }

    public static async Task<IResult> Done(Task action)
    {
        await action;
        return Results.NoContent();
    }
}
