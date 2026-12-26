using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.RateLimiting;
using Baari.Domain;
using Baari.Infrastructure.Data;
using Baari.Infrastructure.Email;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Baari.Api.Auth;

public sealed record IssuedSession(User User, string AccessToken, DateTimeOffset AccessExpiresAt, string RefreshToken, DateTimeOffset RefreshExpiresAt);

public sealed class AuthService(
    AppDb db,
    IPasswordHasher<User> hasher,
    SigningKey signingKey,
    LoginThrottle throttle,
    EmailComposer emails,
    TimeProvider time)
{
    public const string Issuer = "baari";
    private static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(30);
    private static readonly TimeSpan ResetLifetime = TimeSpan.FromHours(1);

    /// <summary>
    /// Two tabs can refresh at the same moment with the same token, and a phone can lose the reply.
    /// Within this window that is normal; after it, a used token means someone copied it.
    /// </summary>
    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    private static readonly string DummyHash = new PasswordHasher<User>().HashPassword(null!, "nobody has this password");

    public async Task<IssuedSession> RegisterAsync(string name, string phone, string? email, string password, string language, CancellationToken ct)
    {
        var user = new User(name, PhoneNumber.Normalize(phone), email, language, time.GetUtcNow());
        if (await db.Users.AnyAsync(u => u.Phone == user.Phone, ct)) throw Errors.PhoneTaken();
        if (user.Email is not null && await db.Users.AnyAsync(u => u.Email == user.Email, ct)) throw Errors.EmailTaken();

        user.SetPasswordHash(hasher.HashPassword(user, password));
        db.Users.Add(user);
        var session = StartSession(user, Guid.CreateVersion7());
        await db.SaveChangesAsync(ct);
        return session;
    }

    /// <returns>Null when the account or password is wrong. The two aren't told apart.</returns>
    public async Task<IssuedSession?> SignInAsync(string account, string password, CancellationToken ct)
    {
        var key = PhoneNumber.TryNormalize(account, out var phone) ? phone : account.Trim().ToLowerInvariant();
        if (throttle.IsBlocked(key)) return null;

        var user = await db.Users.SingleOrDefaultAsync(u => u.Phone == key || u.Email == key, ct);
        // An unknown account costs the same time as a wrong password, so timing doesn't reveal who has one.
        var result = hasher.VerifyHashedPassword(user!, user?.PasswordHash ?? DummyHash, password);
        if (user is null || result == PasswordVerificationResult.Failed)
        {
            throttle.RecordFailure(key);
            return null;
        }

        if (result == PasswordVerificationResult.SuccessRehashNeeded) user.SetPasswordHash(hasher.HashPassword(user, password));

        var now = time.GetUtcNow();
        await db.RefreshTokens.Where(t => t.UserId == user.Id && t.ExpiresAt < now).ExecuteDeleteAsync(ct);
        var session = StartSession(user, Guid.CreateVersion7());
        await db.SaveChangesAsync(ct);
        return session;
    }

    /// <summary>Exchanges a refresh token for a new pair. Seeing an old token again ends the whole session.</summary>
    public async Task<IssuedSession?> RefreshAsync(string token, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var hash = Hashing.Sha256Hex(token);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var stored = await db.RefreshTokens
            .FromSql($"SELECT * FROM refresh_tokens WHERE token_hash = {hash} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
        if (stored is null || stored.RevokedAt is not null || stored.ExpiresAt <= now) return null;

        if (stored.UsedAt is { } usedAt && now - usedAt > ReuseGrace)
        {
            await EndSessionAsync(stored.SessionId, now, ct);
            await transaction.CommitAsync(ct);
            return null;
        }

        stored.UsedAt ??= now;
        var user = await db.Users.SingleAsync(u => u.Id == stored.UserId, ct);
        var session = StartSession(user, stored.SessionId);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return session;
    }

    public async Task SignOutAsync(string token, CancellationToken ct)
    {
        var hash = Hashing.Sha256Hex(token);
        var stored = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is not null) await EndSessionAsync(stored.SessionId, time.GetUtcNow(), ct);
    }

    /// <summary>Always looks the same from outside, so it can't be used to find out who has an account.</summary>
    public async Task RequestResetAsync(string email, CancellationToken ct)
    {
        var address = email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == address, ct);
        if (user is null) return;

        var now = time.GetUtcNow();
        var token = NewToken();
        db.PasswordResets.Add(new PasswordReset { UserId = user.Id, TokenHash = Hashing.Sha256Hex(token), ExpiresAt = now + ResetLifetime });
        db.OutboxEmails.Add(emails.ForPasswordReset(user, token, now));
        await db.SaveChangesAsync(ct);
    }

    public async Task<IssuedSession> ResetPasswordAsync(string token, string password, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var hash = Hashing.Sha256Hex(token);
        var used = await db.PasswordResets
            .Where(r => r.TokenHash == hash && r.UsedAt == null && r.ExpiresAt > now)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.UsedAt, now), ct);
        if (used == 0) throw Errors.ResetLinkInvalid();

        var userId = await db.PasswordResets.Where(r => r.TokenHash == hash).Select(r => r.UserId).SingleAsync(ct);
        return await ReplacePasswordAsync(await db.Users.SingleAsync(u => u.Id == userId, ct), password, ct);
    }

    public async Task<IssuedSession> ChangePasswordAsync(Guid userId, string current, string next, CancellationToken ct)
    {
        var user = await db.Users.SingleAsync(u => u.Id == userId, ct);
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, current) == PasswordVerificationResult.Failed) throw Errors.WrongPassword();
        return await ReplacePasswordAsync(user, next, ct);
    }

    /// <summary>A new password signs out every other device.</summary>
    private async Task<IssuedSession> ReplacePasswordAsync(User user, string password, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        user.SetPasswordHash(hasher.HashPassword(user, password));
        await db.RefreshTokens.Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.RevokedAt, now), ct);
        var session = StartSession(user, Guid.CreateVersion7());
        await db.SaveChangesAsync(ct);
        return session;
    }

    private Task EndSessionAsync(Guid sessionId, DateTimeOffset now, CancellationToken ct) =>
        db.RefreshTokens.Where(t => t.SessionId == sessionId && t.RevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.RevokedAt, now), ct);

    private IssuedSession StartSession(User user, Guid sessionId)
    {
        var now = time.GetUtcNow();
        var refresh = NewToken();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            SessionId = sessionId,
            TokenHash = Hashing.Sha256Hex(refresh),
            CreatedAt = now,
            ExpiresAt = now + RefreshLifetime,
        });

        var access = new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Issuer,
            Subject = new ClaimsIdentity([new Claim("sub", user.Id.ToString())]),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = (now + AccessLifetime).UtcDateTime,
            SigningCredentials = new SigningCredentials(signingKey.Key, SecurityAlgorithms.HmacSha256),
        });
        return new IssuedSession(user, access, now + AccessLifetime, refresh, now + RefreshLifetime);
    }

    private static string NewToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
}

/// <summary>Slows down guessing one person's password from many addresses. Only failures count.</summary>
public sealed class LoginThrottle : IDisposable
{
    private readonly PartitionedRateLimiter<string> _failures = PartitionedRateLimiter.Create<string, string>(account =>
        RateLimitPartition.GetFixedWindowLimiter(account, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(10),
        }));

    public bool IsBlocked(string account)
    {
        using var lease = _failures.AttemptAcquire(account, 0);
        return !lease.IsAcquired;
    }

    public void RecordFailure(string account) => _failures.AttemptAcquire(account).Dispose();

    public void Dispose() => _failures.Dispose();
}

public static class CurrentUser
{
    public static Guid Id(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirst("sub")?.Value, out var id) ? id : throw Errors.NotFound();
}
