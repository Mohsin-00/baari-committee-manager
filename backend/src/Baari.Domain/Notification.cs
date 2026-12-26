namespace Baari.Domain;

/// <summary>
/// Something a member should know. Only the kind and its values are stored,
/// so the web app can show it in whichever language is chosen at that moment.
/// </summary>
public sealed class Notification
{
    private Notification() { }

    public Notification(Guid userId, Guid committeeId, string kind, Dictionary<string, string> data, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7();
        UserId = userId;
        CommitteeId = committeeId;
        Kind = kind;
        Data = data;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public Guid CommitteeId { get; private set; }
    public string Kind { get; private set; } = "";
    public Dictionary<string, string> Data { get; private set; } = [];
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
}
