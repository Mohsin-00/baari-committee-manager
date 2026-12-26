using Baari.Api.Draws;
using Baari.Api.Notifications;
using Baari.Domain;
using Microsoft.AspNetCore.SignalR;

namespace Baari.Api.Common;

/// <summary>Sends news to the people it concerns. By now the change is saved, so a failure here is only logged.</summary>
public sealed class LiveUpdates(IHubContext<LiveHub, ILiveClient> hub, ILogger<LiveUpdates> logger)
{
    public Task CommitteeChangedAsync(Guid committeeId, IEnumerable<Guid> accounts, IEnumerable<Notification> notifications) =>
        TryAsync(async () =>
        {
            await hub.Clients.Users(accounts.Select(id => id.ToString())).CommitteeChanged(committeeId);
            foreach (var notification in notifications)
                await hub.Clients.User(notification.UserId.ToString()).Notified(NotificationView.From(notification));
        });

    public Task DrawChangedAsync(IEnumerable<Guid> accounts, DrawView draw) =>
        TryAsync(() => hub.Clients.Users(accounts.Select(id => id.ToString())).DrawChanged(draw));

    private async Task TryAsync(Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "A live update could not be sent");
        }
    }
}
