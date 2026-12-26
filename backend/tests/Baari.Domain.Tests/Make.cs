using Baari.Domain;

namespace Baari.Domain.Tests;

/// <summary>Short ways to build things for tests.</summary>
internal static class Make
{
    public static readonly DateTimeOffset Now = new(2026, 1, 5, 9, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Today = new(2026, 1, 5);
    public static readonly PaymentDetails Transfer = new(PaymentMethod.BankTransfer, "TX-1", Today, null);

    public static User User(string name = "Ayesha", string phone = "+923001234567") => new(name, phone, null, "en", Now);

    public static Committee Committee(
        int others = 4,
        TurnMethod method = TurnMethod.Fixed,
        long amount = 10_000,
        int organizerShares = 1,
        User? organizer = null)
    {
        var terms = new CommitteeTerms("Family committee", null, amount, Frequency.Monthly, Today, 0, 3, method);
        var committee = Domain.Committee.Create(organizer ?? User(), terms, organizerShares, Now);
        for (var i = 1; i <= others; i++) committee.AddMember($"Member {i}", null, 1, Now);
        return committee;
    }

    public static Committee Started(int others = 4, TurnMethod method = TurnMethod.Fixed)
    {
        var committee = Committee(others, method);
        committee.Start(Now);
        return committee;
    }

    public static string CodeOf(Action act) => Assert.Throws<DomainException>(act).Code;
}
