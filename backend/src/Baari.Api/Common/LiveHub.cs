using Baari.Api.Auth;
using Baari.Api.Draws;
using Baari.Api.Notifications;
using Baari.Domain;
using Baari.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Common;

public interface ILiveClient
{
    /// <summary>Something in this committee changed. The web app fetches it again through the normal API.</summary>
    Task CommitteeChanged(Guid committeeId);

    Task DrawChanged(DrawView draw);

    /// <summary>Which members are in the draw room right now.</summary>
    Task DrawAudience(Guid drawId, IReadOnlyCollection<Guid> memberIds);

    Task Notified(NotificationView notification);
}

/// <summary>
/// The live connection. Updates are addressed to people, never to a room anyone could name,
/// so nobody receives news about a committee they aren't in.
/// </summary>
[Authorize]
public sealed class LiveHub(AppDb db, DrawAudience audience) : Hub<ILiveClient>
{
    public async Task EnterDraw(Guid drawId)
    {
        var userId = Context.User!.Id();
        var memberId = await (
            from draw in db.Draws
            join member in db.Members on draw.CommitteeId equals member.CommitteeId
            where draw.Id == drawId && member.UserId == userId && member.Status == MemberStatus.Active
            select (Guid?)member.Id).SingleOrDefaultAsync();
        if (memberId is null) throw new HubException("not_found");

        await Groups.AddToGroupAsync(Context.ConnectionId, Room(drawId));
        await Clients.Group(Room(drawId)).DrawAudience(drawId, audience.Enter(drawId, Context.ConnectionId, memberId.Value));
    }

    public async Task LeaveDraw(Guid drawId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, Room(drawId));
        await Clients.Group(Room(drawId)).DrawAudience(drawId, audience.Leave(drawId, Context.ConnectionId));
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        foreach (var drawId in audience.DrawsOf(Context.ConnectionId))
            await Clients.Group(Room(drawId)).DrawAudience(drawId, audience.Leave(drawId, Context.ConnectionId));
    }

    private static string Room(Guid drawId) => $"draw:{drawId}";
}

/// <summary>Who is in which draw room. Kept in memory: it only matters while people are connected.</summary>
public sealed class DrawAudience
{
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, Dictionary<string, Guid>> _rooms = [];

    public IReadOnlyCollection<Guid> Enter(Guid drawId, string connectionId, Guid memberId)
    {
        lock (_lock)
        {
            if (!_rooms.TryGetValue(drawId, out var room)) _rooms[drawId] = room = [];
            room[connectionId] = memberId;
            return [.. room.Values.Distinct()];
        }
    }

    public IReadOnlyCollection<Guid> Leave(Guid drawId, string connectionId)
    {
        lock (_lock)
        {
            if (!_rooms.TryGetValue(drawId, out var room)) return [];
            room.Remove(connectionId);
            if (room.Count == 0) _rooms.Remove(drawId);
            return [.. room.Values.Distinct()];
        }
    }

    public IReadOnlyCollection<Guid> DrawsOf(string connectionId)
    {
        lock (_lock) return [.. _rooms.Where(r => r.Value.ContainsKey(connectionId)).Select(r => r.Key)];
    }
}

public sealed class UserIdFromToken : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User?.FindFirst("sub")?.Value;
}
