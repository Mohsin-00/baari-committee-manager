using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Baari.Domain;

public readonly record struct LedgerLink(long Sequence, string Body, string PreviousHash, string Hash);

/// <summary>
/// The committee's history as a chain: each entry's hash covers its own text and the hash before it.
/// Changing, removing or reordering an old entry breaks every hash after it.
/// The exact text that was hashed is stored and sent to the browser, which shows that same text,
/// so what people read is what was sealed.
/// </summary>
public static class LedgerChain
{
    public static readonly string Genesis = new('0', 64);

    // Keeps Urdu names readable in the stored text instead of \u escapes.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Compose(Guid committeeId, long sequence, DateTimeOffset at, string type, string by, object data) =>
        JsonSerializer.Serialize(new
        {
            v = 1,
            committee = committeeId,
            seq = sequence,
            at = at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'"),
            type,
            by,
            data,
        }, Json);

    public static string Hash(string previousHash, string body) => Hashing.Sha256Hex(previousHash + "\n" + body);

    /// <summary>The sequence number of the first entry that doesn't fit, or null when the chain is whole.</summary>
    public static long? FindBreak(IEnumerable<LedgerLink> links)
    {
        var previous = Genesis;
        long expected = 1;
        foreach (var link in links)
        {
            if (link.Sequence != expected || link.PreviousHash != previous || link.Hash != Hash(previous, link.Body))
                return expected;
            previous = link.Hash;
            expected++;
        }

        return null;
    }
}
