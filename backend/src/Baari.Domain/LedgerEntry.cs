namespace Baari.Domain;

/// <summary>One line of a committee's permanent record. The database refuses updates and deletes on this table.</summary>
public sealed class LedgerEntry
{
    private LedgerEntry() { }

    public long Id { get; private set; }
    public Guid CommitteeId { get; private set; }
    public long Sequence { get; private set; }

    /// <summary>The exact JSON text the hash covers.</summary>
    public string Body { get; private set; } = "";
    public string PreviousHash { get; private set; } = "";
    public string Hash { get; private set; } = "";

    public static LedgerEntry After(LedgerEntry? last, Guid committeeId, DateTimeOffset at, string type, string by, object data)
    {
        var sequence = (last?.Sequence ?? 0) + 1;
        var previousHash = last?.Hash ?? LedgerChain.Genesis;
        var body = LedgerChain.Compose(committeeId, sequence, at, type, by, data);
        return new LedgerEntry
        {
            CommitteeId = committeeId,
            Sequence = sequence,
            Body = body,
            PreviousHash = previousHash,
            Hash = LedgerChain.Hash(previousHash, body),
        };
    }
}
