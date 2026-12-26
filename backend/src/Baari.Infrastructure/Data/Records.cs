namespace Baari.Infrastructure.Data;

/// <summary>
/// One link in a sign-in session. Every refresh uses up one token and issues the next, so a stolen
/// token shows itself when the same one is used twice. Only the hash is stored.
/// </summary>
public sealed class RefreshToken
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid UserId { get; init; }
    public required Guid SessionId { get; init; }
    public required string TokenHash { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? UsedAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class PasswordReset
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required Guid UserId { get; init; }
    public required string TokenHash { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? UsedAt { get; set; }
}

/// <summary>Its primary key is what makes a reminder go out once, even with two servers or after a restart.</summary>
public sealed class SentReminder
{
    public required Guid InstallmentId { get; init; }
    public required string Step { get; init; }
    public required DateTimeOffset SentAt { get; init; }
}

/// <summary>
/// An email waiting to go out. It's saved in the same transaction as the change that caused it, so a
/// mail server that is down never loses an email or blocks a payment.
/// </summary>
public sealed class OutboxEmail
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string To { get; init; }
    public required string Subject { get; init; }
    public required string Text { get; init; }
    public required string Html { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
}
