using Baari.Domain;

namespace Baari.Domain.Tests;

public class InstallmentTests
{
    private static readonly Guid Someone = Guid.NewGuid();
    private static readonly Guid Proof = Guid.NewGuid();

    private static Installment New() => Make.Started().Rounds.First().Installments[0];

    [Fact]
    public void A_proof_is_reviewed_then_paid()
    {
        var installment = New();
        var submission = installment.Submit(Someone, Make.Transfer, Proof, Make.Today, Make.Now);
        Assert.Equal(InstallmentStatus.InReview, installment.Status);

        installment.Approve(submission.Id, Make.Now);
        Assert.Equal(InstallmentStatus.Paid, installment.Status);
        Assert.Equal(Make.Today, installment.PaidOn);
    }

    [Fact]
    public void Sending_back_needs_a_reason_and_lets_the_member_try_again()
    {
        var installment = New();
        var first = installment.Submit(Someone, Make.Transfer, Proof, Make.Today, Make.Now);
        Assert.Equal("payment.reason_required", Make.CodeOf(() => installment.SendBack(first.Id, "  ", Make.Now)));

        installment.SendBack(first.Id, "Wrong amount", Make.Now);
        Assert.Equal(InstallmentStatus.Due, installment.Status);

        var second = installment.Submit(Someone, Make.Transfer, Proof, Make.Today, Make.Now);
        installment.Approve(second.Id, Make.Now);
        Assert.Equal([SubmissionStatus.SentBack, SubmissionStatus.Approved], installment.Submissions.Select(s => s.Status));
    }

    [Fact]
    public void The_organizer_cannot_approve_a_proof_that_was_just_replaced()
    {
        var installment = New();
        var seen = installment.Submit(Someone, Make.Transfer, Proof, Make.Today, Make.Now);
        installment.Submit(Someone, Make.Transfer, Guid.NewGuid(), Make.Today, Make.Now);
        Assert.Equal("payment.proof_replaced", Make.CodeOf(() => installment.Approve(seen.Id, Make.Now)));
    }

    [Fact]
    public void Paying_twice_is_refused()
    {
        var installment = New();
        installment.RecordByOrganizer(Someone, Make.Transfer, Make.Today, Make.Now);
        Assert.Equal("payment.already_paid", Make.CodeOf(() => installment.Submit(Someone, Make.Transfer, Proof, Make.Today, Make.Now)));
        Assert.Equal("payment.already_paid", Make.CodeOf(() => installment.RecordByOrganizer(Someone, Make.Transfer, Make.Today, Make.Now)));
    }

    [Fact]
    public void A_transfer_needs_a_proof_but_cash_does_not()
    {
        Assert.Equal("payment.proof_required", Make.CodeOf(() => New().Submit(Someone, Make.Transfer, null, Make.Today, Make.Now)));
        New().Submit(Someone, Make.Transfer with { Method = PaymentMethod.Cash }, null, Make.Today, Make.Now);
    }

    [Fact]
    public void A_payment_cannot_be_dated_tomorrow() =>
        Assert.Equal("payment.future_date", Make.CodeOf(() =>
            New().Submit(Someone, Make.Transfer with { PaidOn = Make.Today.AddDays(1) }, Proof, Make.Today, Make.Now)));

    [Fact]
    public void Nobody_can_claim_a_payment_was_carried_over()
    {
        var carried = Make.Transfer with { Method = PaymentMethod.CarriedOver };
        Assert.Equal("payment.method_invalid", Make.CodeOf(() => New().Submit(Someone, carried, Proof, Make.Today, Make.Now)));
        Assert.Equal("payment.method_invalid", Make.CodeOf(() => New().RecordByOrganizer(Someone, carried, Make.Today, Make.Now)));
    }

    [Fact]
    public void Reopening_keeps_the_history()
    {
        var installment = New();
        installment.RecordByOrganizer(Someone, Make.Transfer, Make.Today, Make.Now);
        installment.Reopen("Recorded for the wrong person", Make.Now);
        Assert.Equal(InstallmentStatus.Due, installment.Status);
        Assert.Null(installment.PaidOn);
        Assert.Equal(SubmissionStatus.Reversed, installment.Submissions.Single().Status);
    }

    [Fact]
    public void Lateness_counts_the_payment_date_and_the_grace_period()
    {
        var due = Make.Today;
        var installment = New();
        Assert.Equal(InstallmentState.Upcoming, installment.StateOn(due.AddDays(-8), due, 2));
        Assert.Equal(InstallmentState.Due, installment.StateOn(due.AddDays(-7), due, 2));
        Assert.Equal(InstallmentState.Due, installment.StateOn(due.AddDays(2), due, 2));
        Assert.Equal(InstallmentState.Late, installment.StateOn(due.AddDays(3), due, 2));

        var submission = installment.Submit(Someone, Make.Transfer with { PaidOn = due.AddDays(2) }, Proof, due.AddDays(5), Make.Now);
        Assert.Equal(InstallmentState.InReview, installment.StateOn(due.AddDays(9), due, 2));

        // Paid within the grace period, approved much later: the delay was the organizer's.
        installment.Approve(submission.Id, Make.Now.AddDays(20));
        Assert.Equal(InstallmentState.Paid, installment.StateOn(due.AddDays(30), due, 2));
        Assert.Equal(InstallmentState.PaidLate, installment.StateOn(due.AddDays(30), due, 1));
    }
}
