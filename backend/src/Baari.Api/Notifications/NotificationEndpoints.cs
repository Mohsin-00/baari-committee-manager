using System.Security.Claims;
using Baari.Api.Auth;
using Baari.Domain;
using Baari.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Notifications;

public sealed record NotificationView(Guid Id, Guid CommitteeId, string Kind, Dictionary<string, string> Data, DateTimeOffset CreatedAt, bool Read)
{
    public static NotificationView From(Notification n) => new(n.Id, n.CommitteeId, n.Kind, n.Data, n.CreatedAt, n.ReadAt is not null);
}

public static class NotificationEndpoints
{
    public static void MapNotifications(this IEndpointRouteBuilder api)
    {
        var notifications = api.MapGroup("/notifications").RequireAuthorization().WithTags("Notifications");

        notifications.MapGet("/", async (ClaimsPrincipal user, AppDb db, CancellationToken ct) =>
            (await db.Notifications.AsNoTracking().Where(n => n.UserId == user.Id())
                .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(60).ToListAsync(ct))
            .Select(NotificationView.From));

        notifications.MapPost("/read", async (ClaimsPrincipal user, AppDb db, TimeProvider time, CancellationToken ct) =>
        {
            var now = time.GetUtcNow();
            await db.Notifications.Where(n => n.UserId == user.Id() && n.ReadAt == null)
                .ExecuteUpdateAsync(set => set.SetProperty(n => n.ReadAt, now), ct);
            return Results.NoContent();
        });
    }
}
