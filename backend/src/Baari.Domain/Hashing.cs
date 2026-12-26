using System.Security.Cryptography;
using System.Text;

namespace Baari.Domain;

public static class Hashing
{
    /// <summary>SHA-256 of the UTF-8 text, as lower-case hex. The browser computes exactly the same.</summary>
    public static string Sha256Hex(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public static string RandomHex(int bytes) => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(bytes));

    /// <summary>A short code for links. Leaves out characters that are easy to confuse when read aloud.</summary>
    public static string RandomCode(int length) => RandomNumberGenerator.GetString("ABCDEFGHJKMNPQRSTUVWXYZ23456789", length);
}
