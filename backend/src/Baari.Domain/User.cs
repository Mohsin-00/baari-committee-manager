namespace Baari.Domain;

public sealed class User
{
    private User() { }

    public User(string name, string phone, string? email, string language, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7();
        Phone = phone;
        CreatedAt = now;
        UpdateProfile(name, email, language);
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    public string Phone { get; private set; } = "";
    public string? Email { get; private set; }

    /// <summary>"en" or "ur". Emails are written in this language.</summary>
    public string Language { get; private set; } = "en";
    public string PasswordHash { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }

    public void UpdateProfile(string name, string? email, string language)
    {
        Name = name.Trim();
        Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
        Language = language == "ur" ? "ur" : "en";
    }

    public void SetPasswordHash(string hash) => PasswordHash = hash;
}
