using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Baari.Api.Auth;

/// <summary>
/// The key that signs access tokens. If none is configured, a random one is made on first run and
/// kept with the app's data, so there is never a shared default key sitting in the source code.
/// </summary>
public sealed class SigningKey(byte[] key)
{
    public SymmetricSecurityKey Key { get; } = new(key);

    public static SigningKey Load(string? configured, string folder)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var bytes = Encoding.UTF8.GetBytes(configured);
            return bytes.Length >= 32
                ? new SigningKey(bytes)
                : throw new InvalidOperationException("Jwt:Key must be at least 32 characters.");
        }

        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "jwt.key");
        try
        {
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            file.Write(Encoding.ASCII.GetBytes(Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))));
        }
        catch (IOException) when (File.Exists(path))
        {
            // It was made on an earlier run.
        }

        return new SigningKey(Convert.FromBase64String(File.ReadAllText(path).Trim()));
    }
}
