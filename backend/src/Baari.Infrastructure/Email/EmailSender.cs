using Baari.Infrastructure.Data;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace Baari.Infrastructure.Email;

public sealed class SmtpOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? User { get; set; }
    public string? Password { get; set; }
    public string From { get; set; } = "Baari <no-reply@baari.local>";

    /// <summary>Refuse to send without encryption. Turn off only for a local test inbox.</summary>
    public bool RequireTls { get; set; } = true;
}

public interface IEmailSender
{
    Task SendAsync(OutboxEmail email, CancellationToken ct);
}

public sealed class SmtpEmailSender(SmtpOptions options) : IEmailSender
{
    public async Task SendAsync(OutboxEmail email, CancellationToken ct)
    {
        using var client = new SmtpClient { Timeout = 15_000 };
        var security = options.Port == 465 ? SecureSocketOptions.SslOnConnect
            : options.RequireTls ? SecureSocketOptions.StartTls
            : SecureSocketOptions.StartTlsWhenAvailable;
        await client.ConnectAsync(options.Host!, options.Port, security, ct);
        if (!string.IsNullOrEmpty(options.User)) await client.AuthenticateAsync(options.User, options.Password ?? "", ct);
        await client.SendAsync(Compose(email, options.From), ct);
        await client.DisconnectAsync(quit: true, ct);
    }

    internal static MimeMessage Compose(OutboxEmail email, string from)
    {
        var message = new MimeMessage { Subject = email.Subject, MessageId = $"{email.Id:N}@baari" };
        message.From.Add(MailboxAddress.Parse(from));
        message.To.Add(MailboxAddress.Parse(email.To));
        message.Body = new BodyBuilder { TextBody = email.Text, HtmlBody = email.Html }.ToMessageBody();
        return message;
    }
}

/// <summary>Used when no mail server is set up: each email becomes an .eml file that any mail app can open.</summary>
public sealed class FolderEmailSender(string folder, string from) : IEmailSender
{
    public async Task SendAsync(OutboxEmail email, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        await using var file = File.Create(Path.Combine(folder, $"{email.CreatedAt:yyyyMMdd-HHmmss}-{email.Id:N}.eml"));
        await SmtpEmailSender.Compose(email, from).WriteToAsync(file, ct);
    }
}
