using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Baari.Api.Auth;
using Baari.Api.Committees;
using static Baari.Api.Committees.CommitteeEndpoints;

namespace Baari.Api.Draws;

public sealed record MarkRequest([Required(ErrorMessage = "required"), StringLength(32, ErrorMessage = "too_long")] string Value);

public static class DrawEndpoints
{
    public static void MapDraws(this IEndpointRouteBuilder api)
    {
        var draws = api.MapGroup("/committees/{id:guid}/draws").RequireAuthorization().WithTags("Draws");

        draws.MapPost("/", async (Guid id, ClaimsPrincipal user, DrawActions actions, CancellationToken ct) =>
            new CreatedView(await actions.OpenAsync(id, user.Id(), ct)));

        draws.MapGet("/{drawId:guid}", async (Guid id, Guid drawId, ClaimsPrincipal user, DrawActions actions, CommitteeReader reader, CancellationToken ct) =>
        {
            await reader.RequireMemberAsync(id, user.Id(), ct);
            return await actions.ViewAsync(id, drawId, ct);
        });

        draws.MapPut("/{drawId:guid}/mark", (Guid id, Guid drawId, MarkRequest request, ClaimsPrincipal user, DrawActions actions, CancellationToken ct) =>
            Done(actions.MarkAsync(id, drawId, user.Id(), request.Value, ct)));

        draws.MapPost("/{drawId:guid}/start", (Guid id, Guid drawId, ClaimsPrincipal user, DrawActions actions, CancellationToken ct) =>
            Done(actions.StartAsync(id, drawId, user.Id(), ct)));

        draws.MapPost("/{drawId:guid}/cancel", (Guid id, Guid drawId, ClaimsPrincipal user, DrawActions actions, CancellationToken ct) =>
            Done(actions.CancelAsync(id, drawId, user.Id(), ct)));
    }
}
