namespace Baari.Domain;

/// <summary>
/// A person in a committee. Not everyone in a family will make an account, so a member can be just a
/// name the organizer keeps. They can take over their place later with a personal link.
/// </summary>
public sealed class Member
{
    private Member() { }

    public Guid Id { get; private set; }
    public Guid CommitteeId { get; private set; }
    public Guid? UserId { get; private set; }
    public string Name { get; private set; } = "";
    public string? Phone { get; private set; }
    public MemberStatus Status { get; private set; }

    /// <summary>The secret in this member's personal link. Cleared once someone joins with it.</summary>
    public string? ClaimCode { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public bool HasAccount => UserId is not null;

    internal static Member Listed(Guid committeeId, string name, string? phone, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        CommitteeId = committeeId,
        Name = name.Trim(),
        Phone = phone,
        Status = MemberStatus.Active,
        ClaimCode = Hashing.RandomCode(16),
        CreatedAt = now,
    };

    internal static Member Asking(Guid committeeId, User user, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        CommitteeId = committeeId,
        UserId = user.Id,
        Name = user.Name,
        Phone = user.Phone,
        Status = MemberStatus.Requested,
        CreatedAt = now,
    };

    internal void Accept() => Status = MemberStatus.Active;

    internal void LinkTo(Guid userId, string? phone)
    {
        if (UserId is not null) throw Errors.ClaimTaken();
        UserId = userId;
        Phone ??= phone;
        ClaimCode = null;
    }

    /// <summary>For when the wrong person used the personal link. The old link stops working too.</summary>
    internal void Unlink()
    {
        UserId = null;
        ClaimCode = Hashing.RandomCode(16);
    }

    public void Rename(string name, string? phone)
    {
        Name = name.Trim();
        Phone = phone;
    }
}

/// <summary>One share, which is one turn to receive the pot. Someone paying double holds two.</summary>
public sealed class Seat
{
    private Seat() { }

    internal Seat(Guid committeeId, Guid memberId, int number)
    {
        Id = Guid.CreateVersion7();
        CommitteeId = committeeId;
        MemberId = memberId;
        Number = number;
    }

    public Guid Id { get; private set; }
    public Guid CommitteeId { get; private set; }
    public Guid MemberId { get; private set; }

    /// <summary>Position on the member list. A draw lists its entrants in this order.</summary>
    public int Number { get; internal set; }

    /// <summary>The round this share receives the pot in. Empty until the order is set or drawn.</summary>
    public int? Turn { get; internal set; }
}
