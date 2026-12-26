using Baari.Domain;

namespace Baari.Domain.Tests;

public class LedgerChainTests
{
    private static List<LedgerLink> Chain(int length)
    {
        var committeeId = Guid.NewGuid();
        var links = new List<LedgerLink>();
        LedgerEntry? last = null;
        for (var i = 0; i < length; i++)
        {
            last = LedgerEntry.After(last, committeeId, Make.Now.AddMinutes(i), "payment.approved", "عائشہ خان", new { member = "Bilal", round = i });
            links.Add(new LedgerLink(last.Sequence, last.Body, last.PreviousHash, last.Hash));
        }

        return links;
    }

    [Fact]
    public void An_untouched_chain_is_whole() => Assert.Null(LedgerChain.FindBreak(Chain(5)));

    [Fact]
    public void Urdu_names_stay_readable_in_the_stored_text() => Assert.Contains("عائشہ خان", Chain(1)[0].Body);

    [Fact]
    public void Editing_an_old_entry_is_found()
    {
        var chain = Chain(5);
        chain[2] = chain[2] with { Body = chain[2].Body.Replace("Bilal", "Usman") };
        Assert.Equal(3, LedgerChain.FindBreak(chain));
    }

    [Fact]
    public void Editing_an_entry_and_recomputing_only_its_own_hash_is_found_at_the_next_one()
    {
        var chain = Chain(5);
        var body = chain[2].Body.Replace("Bilal", "Usman");
        chain[2] = chain[2] with { Body = body, Hash = LedgerChain.Hash(chain[2].PreviousHash, body) };
        Assert.Equal(4, LedgerChain.FindBreak(chain));
    }

    [Fact]
    public void Removing_or_reordering_entries_is_found()
    {
        var removed = Chain(5);
        removed.RemoveAt(1);
        Assert.Equal(2, LedgerChain.FindBreak(removed));

        var reordered = Chain(5);
        (reordered[1], reordered[2]) = (reordered[2], reordered[1]);
        Assert.Equal(2, LedgerChain.FindBreak(reordered));
    }
}
