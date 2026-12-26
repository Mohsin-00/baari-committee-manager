using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Baari.Domain;

public readonly record struct DrawTicketMark(Guid MemberId, string Value);

/// <summary>
/// A draw nobody can steer, and anybody can check afterwards.
/// <list type="number">
/// <item>Before anyone takes part, the server picks a secret and publishes only its SHA-256 (the seal).</item>
/// <item>Members add their own random marks. They can't aim, because the secret is still hidden.</item>
/// <item>The secret and all marks are hashed together, and that hash drives a Fisher–Yates shuffle.</item>
/// <item>The secret is published. Anyone can hash it to check the seal and repeat the shuffle.</item>
/// </list>
/// The web app has its own copy of this in <c>frontend/src/lib/draw.ts</c>, and
/// <c>shared/draw-vectors.json</c> keeps the two in step. Any change here needs a new <see cref="Version"/>.
/// </summary>
public static class DrawAlgorithm
{
    public const string Version = "baari-draw-v1";

    public static string NewSecret() => Hashing.RandomHex(32);

    public static string Seal(string secret) => Hashing.Sha256Hex(secret);

    public static string Mix(Guid drawId, string secret, IEnumerable<Guid> entrants, IEnumerable<DrawTicketMark> marks)
    {
        var entrantList = string.Join(',', entrants.Select(id => id.ToString("D")));
        var markList = string.Join(',', marks
            .Select(mark => $"{mark.MemberId:D}:{mark.Value}")
            .Order(StringComparer.Ordinal));
        return Hashing.Sha256Hex($"{Version}|{drawId:D}|{secret}|{entrantList}|{markList}");
    }

    /// <summary>Fisher–Yates over the entrants in the order they were published.</summary>
    public static Guid[] Shuffle(string mix, IReadOnlyCollection<Guid> entrants)
    {
        var order = entrants.ToArray();
        var numbers = new NumberStream(mix);
        for (var i = order.Length - 1; i > 0; i--)
        {
            var j = numbers.Below(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }

        return order;
    }

    /// <summary>An endless run of 32-bit numbers: SHA-256 of "mix:0", "mix:1", … cut into big-endian words.</summary>
    private sealed class NumberStream(string mix)
    {
        private readonly byte[] _block = new byte[32];
        private int _nextBlock;
        private int _offset = 32;

        public int Below(int exclusiveMax)
        {
            // Dropping the uneven tail keeps every result equally likely. A plain % would favour low numbers.
            var max = (ulong)exclusiveMax;
            var limit = (1UL << 32) / max * max;
            while (true)
            {
                var value = (ulong)NextWord();
                if (value < limit) return (int)(value % max);
            }
        }

        private uint NextWord()
        {
            if (_offset == 32)
            {
                SHA256.HashData(Encoding.UTF8.GetBytes($"{mix}:{_nextBlock++}"), _block);
                _offset = 0;
            }

            var word = BinaryPrimitives.ReadUInt32BigEndian(_block.AsSpan(_offset, 4));
            _offset += 4;
            return word;
        }
    }
}
