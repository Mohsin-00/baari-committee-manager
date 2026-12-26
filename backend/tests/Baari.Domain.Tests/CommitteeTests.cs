using Baari.Domain;

namespace Baari.Domain.Tests;

public class CommitteeTests
{
    private static readonly Handover Cash = new(PaymentMethod.Cash, null, Make.Today);

    private static Payout GiveCurrent(Committee committee, long? collected = null, bool acceptShort = false) =>
        committee.GivePot(committee.CurrentRound!, Cash, collected ?? committee.Pot, acceptShort, Make.Today, Make.Now);

    [Fact]
    public void Two_shares_pay_double_and_get_two_turns()
    {
        var committee = Make.Committee(others: 3, organizerShares: 2);
        committee.Start(Make.Now);
        var organizer = committee.Members[0];

        Assert.Equal(50_000, committee.Pot);
        Assert.Equal(5, committee.Rounds.Count);
        Assert.Equal(20_000, committee.Rounds[0].Installments.Single(i => i.MemberId == organizer.Id).Amount);
        Assert.Equal(2, committee.Seats.Count(s => s.MemberId == organizer.Id));
        Assert.All(committee.Rounds, r => Assert.Equal(committee.Pot, r.Installments.Sum(i => i.Amount)));
    }

    [Fact]
    public void An_organizer_can_run_it_without_paying_in()
    {
        var committee = Make.Committee(others: 3, organizerShares: 0);
        committee.Start(Make.Now);
        Assert.Equal(30_000, committee.Pot);
        Assert.DoesNotContain(committee.Rounds[0].Installments, i => i.MemberId == committee.Members[0].Id);
    }

    [Fact]
    public void Removing_someone_closes_the_gap_in_the_order()
    {
        var committee = Make.Committee(others: 4);
        committee.RemoveMember(committee.Members[2]);
        Assert.Equal([1, 2, 3, 4], committee.Seats.OrderBy(s => s.Number).Select(s => s.Turn!.Value));
    }

    [Fact]
    public void The_order_must_name_every_share_once()
    {
        var committee = Make.Committee(others: 2);
        var ids = committee.Seats.Select(s => s.Id).ToList();
        Assert.Equal("committee.order_incomplete", Make.CodeOf(() => committee.SetOrder([ids[0], ids[1]])));
        Assert.Equal("committee.order_incomplete", Make.CodeOf(() => committee.SetOrder([ids[0], ids[0], ids[1]])));

        committee.SetOrder([ids[2], ids[0], ids[1]]);
        Assert.Equal(1, committee.GetSeat(ids[2]).Turn);
        Assert.Equal(3, committee.GetSeat(ids[1]).Turn);
    }

    [Fact]
    public void Terms_are_locked_once_it_starts()
    {
        var committee = Make.Started();
        Assert.Equal("committee.already_started", Make.CodeOf(() => committee.AddMember("Late joiner", null, 1, Make.Now)));
        Assert.Equal("committee.already_started", Make.CodeOf(() => committee.SetOrder([])));
        Assert.Equal("committee.already_started", Make.CodeOf(() => committee.RemoveMember(committee.Members[1])));
        committee.UpdateDetails("New name", null, 2);
        Assert.Equal("New name", committee.Name);
    }

    [Fact]
    public void Cannot_start_alone_or_while_someone_waits_for_an_answer()
    {
        Assert.Equal("committee.too_few_seats", Make.CodeOf(() => Make.Committee(others: 0).Start(Make.Now)));

        var committee = Make.Committee();
        committee.AskToJoin(Make.User("Bilal", "+923007654321"), Make.Now);
        Assert.Equal("committee.requests_pending", Make.CodeOf(() => committee.Start(Make.Now)));
    }

    [Fact]
    public void A_draw_committee_cannot_be_started_around_the_draw() =>
        Assert.Equal("committee.draw_decides_order", Make.CodeOf(() => Make.Committee(method: TurnMethod.DrawOnce).Start(Make.Now)));

    [Fact]
    public void A_running_notebook_committee_can_be_carried_over()
    {
        var committee = Make.Committee(others: 5);
        committee.Start(Make.Now, settledRounds: 2);

        Assert.Equal(3, committee.CurrentRound!.Number);
        Assert.All(committee.Rounds.Take(2), r => Assert.All(r.Installments, i => Assert.Equal(PaymentMethod.CarriedOver, i.Method)));
        Assert.All(committee.Rounds.Skip(2), r => Assert.All(r.Installments, i => Assert.Equal(InstallmentStatus.Due, i.Status)));
        Assert.Equal("committee.settled_rounds_invalid", Make.CodeOf(() => Make.Committee(others: 2).Start(Make.Now, settledRounds: 3)));
    }

    [Fact]
    public void Someone_who_asks_can_be_matched_with_a_name_on_the_list()
    {
        var committee = Make.Started();
        var listed = committee.Members[1];
        var asking = committee.AskToJoin(Make.User("Bilal Ahmed", "+923007654321"), Make.Now);
        var (people, shares) = (committee.Members.Count, committee.SharesOf(listed.Id));

        committee.MatchRequest(asking, listed);
        Assert.Equal(people - 1, committee.Members.Count);
        Assert.Equal(asking.UserId, listed.UserId);
        Assert.Equal(shares, committee.SharesOf(listed.Id));
        Assert.Null(listed.ClaimCode);
        Assert.Equal("member.not_requested", Make.CodeOf(() => committee.MatchRequest(listed, committee.Members[^1])));
    }

    [Fact]
    public void After_the_start_only_people_on_the_list_can_ask()
    {
        var committee = Make.Started();
        foreach (var listed in committee.Members.Where(m => !m.HasAccount).ToList())
        {
            Assert.True(committee.TakesRequests);
            var phone = $"+92300{committee.Members.ToList().IndexOf(listed):D7}";
            var asking = committee.AskToJoin(Make.User(listed.Name, phone), Make.Now);
            Assert.Equal("committee.already_started", Make.CodeOf(() => committee.AcceptRequest(asking, 1)));
            committee.MatchRequest(asking, listed);
        }

        Assert.False(committee.TakesRequests);
        Assert.Equal("committee.already_started", Make.CodeOf(() => committee.AskToJoin(Make.User("Stranger", "+923009999999"), Make.Now)));
    }

    [Fact]
    public void A_personal_link_answers_an_earlier_request()
    {
        var committee = Make.Committee();
        var bilal = Make.User("Bilal", "+923007654321");
        committee.AskToJoin(bilal, Make.Now);
        committee.Claim(committee.Members[1], bilal);
        Assert.Single(committee.Members, m => m.UserId == bilal.Id);
        Assert.DoesNotContain(committee.Members, m => m.Status == MemberStatus.Requested);
    }

    [Fact]
    public void A_listed_member_can_claim_their_place_once()
    {
        var committee = Make.Started();
        var listed = committee.Members[1];
        committee.Claim(listed, Make.User("Bilal", "+923007654321"));
        Assert.True(listed.HasAccount);
        Assert.Null(listed.ClaimCode);
        Assert.Equal("member.claim_taken", Make.CodeOf(() => committee.Claim(listed, Make.User("Impostor", "+923009999999"))));
    }

    [Fact]
    public void Pots_are_handed_over_in_order_and_a_short_pot_needs_a_clear_yes()
    {
        var committee = Make.Started();
        var second = committee.Rounds.Single(r => r.Number == 2);
        Assert.Equal("payout.not_current_round", Make.CodeOf(() =>
            committee.GivePot(second, Cash, committee.Pot, false, Make.Today, Make.Now)));

        Assert.Equal("payout.pot_short", Make.CodeOf(() => GiveCurrent(committee, collected: 40_000)));
        var payout = GiveCurrent(committee, collected: 40_000, acceptShort: true);
        Assert.Equal(50_000, payout.Amount);
        Assert.Equal(40_000, payout.Collected);
        Assert.Equal(2, committee.CurrentRound!.Number);
    }

    [Fact]
    public void A_handover_can_be_undone_until_the_receiver_confirms_it()
    {
        var committee = Make.Started();
        var first = committee.Rounds.Single(r => r.Number == 1);
        GiveCurrent(committee);
        committee.TakeBackPot(first);
        Assert.Null(first.Payout);

        GiveCurrent(committee).Confirm(Make.Now);
        Assert.Equal("payout.already_confirmed", Make.CodeOf(() => committee.TakeBackPot(first)));
    }

    [Fact]
    public void Turns_can_be_swapped_only_while_both_are_still_ahead()
    {
        var committee = Make.Started();
        var seats = committee.Seats.OrderBy(s => s.Turn).ToList();
        committee.SwapTurns(seats[0], seats[3]);
        Assert.Equal((4, 1), (seats[0].Turn, seats[3].Turn));

        GiveCurrent(committee);
        Assert.Equal("swap.turn_gone", Make.CodeOf(() => committee.SwapTurns(seats[3], seats[1])));
    }

    [Fact]
    public void Someone_with_two_shares_cannot_swap_with_themselves()
    {
        var committee = Make.Committee(organizerShares: 2);
        committee.Start(Make.Now);
        var own = committee.Seats.Where(s => s.MemberId == committee.Members[0].Id).ToList();
        Assert.Equal("swap.same_member", Make.CodeOf(() => committee.SwapTurns(own[0], own[1])));
    }

    [Fact]
    public void Completes_only_when_every_pot_is_given_and_everyone_has_paid()
    {
        var committee = Make.Started(others: 1);
        GiveCurrent(committee);
        Assert.False(committee.TryComplete(everythingPaid: true, Make.Now));
        GiveCurrent(committee);
        Assert.False(committee.TryComplete(everythingPaid: false, Make.Now));
        Assert.True(committee.TryComplete(everythingPaid: true, Make.Now));
        Assert.Equal("committee.closed", Make.CodeOf(() => committee.Cancel(Make.Now)));
    }

    [Fact]
    public void The_size_is_limited()
    {
        var committee = Make.Committee(others: 0);
        Assert.Equal("committee.too_many_seats", Make.CodeOf(() => committee.AddMember("Everyone", null, Committee.MaxSeats, Make.Now)));
    }
}
