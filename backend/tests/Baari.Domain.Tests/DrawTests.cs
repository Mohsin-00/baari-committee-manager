using Baari.Domain;

namespace Baari.Domain.Tests;

public class DrawTests
{
    private const string Mark = "0123456789abcdef0123456789abcdef";

    [Fact]
    public void Names_come_out_on_the_clock()
    {
        var draw = Make.Committee(others: 3, TurnMethod.DrawOnce).OpenDraw(Make.Now);
        draw.Begin(countdownMs: 5000, revealMs: 2000, Make.Now);

        Assert.Equal(0, draw.RevealedBy(Make.Now));
        Assert.Equal(0, draw.RevealedBy(Make.Now.AddMilliseconds(4999)));
        Assert.Equal(1, draw.RevealedBy(Make.Now.AddMilliseconds(5000)));
        Assert.Equal(2, draw.RevealedBy(Make.Now.AddMilliseconds(7000)));
        Assert.Equal(4, draw.RevealedBy(Make.Now.AddMinutes(5)));
    }

    [Fact]
    public void Cannot_finish_before_the_last_name_is_out()
    {
        var draw = Make.Committee(others: 3, TurnMethod.DrawOnce).OpenDraw(Make.Now);
        draw.Begin(5000, 2000, Make.Now);
        Assert.Equal("draw.not_finished", Make.CodeOf(() => draw.Complete(Make.Now.AddMilliseconds(8000))));
        draw.Complete(Make.Now.AddMilliseconds(11_000));
        Assert.Equal(DrawStatus.Completed, draw.Status);
    }

    [Fact]
    public void Once_started_it_can_be_neither_changed_nor_cancelled()
    {
        var committee = Make.Committee(others: 3, TurnMethod.DrawOnce);
        var draw = committee.OpenDraw(Make.Now);
        draw.AddMark(committee.Members[0].Id, Mark, Make.Now);
        draw.Begin(0, 1, Make.Now);

        Assert.Equal("draw.not_open", Make.CodeOf(() => draw.AddMark(committee.Members[1].Id, Mark, Make.Now)));
        Assert.Equal("draw.not_open", Make.CodeOf(() => committee.CancelDraw(draw, Make.Now)));
        Assert.Equal("draw.not_open", Make.CodeOf(() => draw.Begin(0, 1, Make.Now)));
    }

    [Fact]
    public void Nobody_can_be_added_or_removed_while_a_draw_is_open()
    {
        var committee = Make.Committee(others: 3, TurnMethod.DrawOnce);
        var draw = committee.OpenDraw(Make.Now);
        Assert.Equal("draw.in_progress", Make.CodeOf(() => committee.AddMember("Extra", null, 1, Make.Now)));
        Assert.Equal("draw.in_progress", Make.CodeOf(() => committee.RemoveMember(committee.Members[1])));
        Assert.Equal("draw.already_open", Make.CodeOf(() => committee.OpenDraw(Make.Now)));

        committee.CancelDraw(draw, Make.Now);
        committee.AddMember("Extra", null, 1, Make.Now);
        Assert.Equal(5, committee.OpenDraw(Make.Now).Entrants.Length);
    }

    [Fact]
    public void The_result_matches_what_anyone_can_work_out_from_the_published_values()
    {
        var committee = Make.Committee(others: 6, TurnMethod.DrawOnce);
        var draw = committee.OpenDraw(Make.Now);
        draw.AddMark(committee.Members[2].Id, Mark, Make.Now);
        draw.Begin(0, 1, Make.Now);

        Assert.Equal(draw.Seal, DrawAlgorithm.Seal(draw.Secret));
        var mix = DrawAlgorithm.Mix(draw.Id, draw.Secret, draw.Entrants, [new DrawTicketMark(committee.Members[2].Id, Mark)]);
        Assert.Equal(draw.Order, DrawAlgorithm.Shuffle(mix, draw.Entrants));
    }

    [Fact]
    public void A_full_draw_gives_every_share_a_turn_and_starts_the_committee()
    {
        var committee = Make.Committee(others: 5, TurnMethod.DrawOnce, organizerShares: 2);
        var draw = committee.OpenDraw(Make.Now);
        draw.Begin(0, 1, Make.Now);
        draw.Complete(Make.Now.AddMinutes(1));
        committee.ApplyDraw(draw, Make.Now);

        Assert.Equal(CommitteeStatus.Active, committee.Status);
        Assert.Equal(Enumerable.Range(1, 7), committee.Seats.Select(s => s.Turn!.Value).Order());
        Assert.Equal(draw.Order[0], committee.ReceiverOf(committee.Rounds.Single(r => r.Number == 1))!.Id);
    }

    [Fact]
    public void Drawing_every_round_never_picks_the_same_share_twice_and_the_last_needs_no_draw()
    {
        var committee = Make.Started(others: 3, TurnMethod.DrawEachRound);
        for (var round = 1; round <= 3; round++)
        {
            var draw = committee.OpenDraw(Make.Now);
            Assert.Equal(round, draw.RoundNumber);
            Assert.Equal(4 - round + 1, draw.Entrants.Length);
            draw.Begin(0, 1, Make.Now);
            draw.Complete(Make.Now.AddMinutes(1));
            committee.ApplyDraw(draw, Make.Now);
            committee.GivePot(committee.CurrentRound!, new Handover(PaymentMethod.Cash, null, Make.Today), committee.Pot, false, Make.Today, Make.Now);
        }

        Assert.Equal([1, 2, 3, 4], committee.Seats.Select(s => s.Turn!.Value).Order());
        Assert.Equal("draw.not_needed", Make.CodeOf(() => committee.OpenDraw(Make.Now)));
    }

    [Fact]
    public void A_fixed_order_has_no_draw() =>
        Assert.Equal("draw.not_used", Make.CodeOf(() => Make.Committee().OpenDraw(Make.Now)));
}
