using Baari.Infrastructure.Data;
using Baari.Infrastructure.Email;
using Microsoft.EntityFrameworkCore;

namespace Baari.Api.Reminders;

/// <summary>Sends waiting emails. A failed one is tried again later, waiting longer each time, for about a day.</summary>
public sealed class EmailWorker(IServiceScopeFactory scopes, IEmailSender sender, TimeProvider time, ILogger<EmailWorker> logger) : BackgroundService
{
    private const int MaxAttempts = 8;

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stopping))
        {
            try
            {
                while (await SendNextAsync(stopping)) { }
            }
            catch (Exception e) when (!stopping.IsCancellationRequested)
            {
                logger.LogError(e, "The email queue could not be read");
            }
        }
    }

    public async Task<bool> SendNextAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        var now = time.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // SKIP LOCKED lets several servers share the queue without sending the same email twice.
        var email = await db.OutboxEmails.FromSql($"""
            SELECT * FROM outbox_emails
            WHERE sent_at IS NULL AND attempts < {MaxAttempts} AND next_attempt_at <= {now}
            ORDER BY next_attempt_at LIMIT 1 FOR UPDATE SKIP LOCKED
            """).SingleOrDefaultAsync(ct);
        if (email is null) return false;

        email.Attempts++;
        try
        {
            await sender.SendAsync(email, ct);
            email.SentAt = now;
            email.LastError = null;
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            email.LastError = e.Message;
            email.NextAttemptAt = now.AddMinutes(Math.Pow(3, email.Attempts));
            logger.LogWarning("Email {EmailId} failed (attempt {Attempt}): {Error}", email.Id, email.Attempts, e.Message);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
