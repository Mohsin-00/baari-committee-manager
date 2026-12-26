namespace Baari.Domain;

public enum ErrorKind
{
    /// <summary>The request breaks a rule of the committee.</summary>
    Rule,

    /// <summary>Somebody else changed the same thing first.</summary>
    Conflict,

    NotFound,
    Forbidden,
}

/// <summary>
/// A rule was broken. <see cref="Code"/> is stable: the web app looks it up to show the
/// message in English or Urdu. <see cref="Exception.Message"/> is the English fallback.
/// </summary>
public sealed class DomainException(string code, string message, ErrorKind kind = ErrorKind.Rule) : Exception(message)
{
    public string Code { get; } = code;
    public ErrorKind Kind { get; } = kind;
}

/// <summary>Every error the domain can raise, in one place, so each code can be checked for a translation.</summary>
public static class Errors
{
    public static DomainException NotFound() =>
        new("not_found", "This doesn't exist, or you don't have access to it.", ErrorKind.NotFound);

    public static DomainException OrganizerOnly() =>
        new("organizer_only", "Only the organizer can do this.", ErrorKind.Forbidden);

    public static DomainException NotYours() =>
        new("not_yours", "You can only do this for yourself.", ErrorKind.Forbidden);

    public static DomainException AlreadyStarted() =>
        new("committee.already_started", "The committee has started, so its members, amount and dates are fixed.");

    public static DomainException NotRunning() =>
        new("committee.not_running", "The committee isn't running.");

    public static DomainException Closed() =>
        new("committee.closed", "This committee is closed.");

    public static DomainException TooFewSeats() =>
        new("committee.too_few_seats", "A committee needs at least 2 shares.");

    public static DomainException TooManySeats() =>
        new("committee.too_many_seats", $"A committee can have at most {Committee.MaxSeats} shares.");

    public static DomainException RequestsPending() =>
        new("committee.requests_pending", "Accept or decline the people waiting to join first.");

    public static DomainException DrawDecidesOrder() =>
        new("committee.draw_decides_order", "The draw decides the turns in this committee.");

    public static DomainException OrderIncomplete() =>
        new("committee.order_incomplete", "The order must list every share exactly once.");

    public static DomainException SettledRoundsInvalid() =>
        new("committee.settled_rounds_invalid", "Earlier rounds can only be carried over with a fixed order, and at least one round must be left.");

    public static DomainException DateOutOfRange() =>
        new("committee.date_out_of_range", "Choose a first due date within the last 5 years or the next 2.");

    public static DomainException AlreadyMember() =>
        new("member.already_in", "You're already in this committee.", ErrorKind.Conflict);

    public static DomainException ClaimTaken() =>
        new("member.claim_taken", "Someone has already taken this place.", ErrorKind.Conflict);

    public static DomainException OrganizerStays() =>
        new("member.organizer_stays", "The organizer can't be removed.");

    public static DomainException TooFewShares() =>
        new("member.too_few_shares", "Each member needs at least 1 share.");

    public static DomainException NotRequested() =>
        new("member.not_requested", "This request has already been answered.", ErrorKind.Conflict);

    public static DomainException AlreadyPaid() =>
        new("payment.already_paid", "This payment is already recorded as paid.", ErrorKind.Conflict);

    public static DomainException NotPaid() =>
        new("payment.not_paid", "This payment isn't recorded as paid.", ErrorKind.Conflict);

    public static DomainException PaidInFuture() =>
        new("payment.future_date", "The payment date can't be in the future.");

    public static DomainException MethodInvalid() =>
        new("payment.method_invalid", "Choose how it was paid.");

    public static DomainException ProofRequired() =>
        new("payment.proof_required", "Add a screenshot or photo of the payment.");

    public static DomainException ProofReplaced() =>
        new("payment.proof_replaced", "This proof was replaced or already answered. Check the latest one.", ErrorKind.Conflict);

    public static DomainException ReasonRequired() =>
        new("payment.reason_required", "Say what is wrong so they can fix it.");

    public static DomainException NoRecipient() =>
        new("payout.no_recipient", "Nobody has this turn yet. Run the draw first.");

    public static DomainException NotCurrentRound() =>
        new("payout.not_current_round", "Hand over the earlier rounds first.");

    public static DomainException PotShort() =>
        new("payout.pot_short", "Some members haven't paid yet, so the pot is short.");

    public static DomainException NotGiven() =>
        new("payout.not_given", "The organizer hasn't recorded this handover yet.", ErrorKind.Conflict);

    public static DomainException AlreadyConfirmed() =>
        new("payout.already_confirmed", "The receiver has already confirmed this.", ErrorKind.Conflict);

    public static DomainException DrawNotUsed() =>
        new("draw.not_used", "This committee uses a fixed order, not a draw.");

    public static DomainException DrawAlreadyOpen() =>
        new("draw.already_open", "A draw is already open.", ErrorKind.Conflict);

    public static DomainException DrawInProgress() =>
        new("draw.in_progress", "A draw is open. Finish or cancel it first.", ErrorKind.Conflict);

    public static DomainException DrawNotOpen() =>
        new("draw.not_open", "This draw is no longer open.", ErrorKind.Conflict);

    public static DomainException DrawNotFinished() =>
        new("draw.not_finished", "The draw hasn't finished yet.", ErrorKind.Conflict);

    public static DomainException DrawNotNeeded() =>
        new("draw.not_needed", "This round already has a receiver.");

    public static DomainException MarkInvalid() =>
        new("draw.mark_invalid", "The shuffle value must be 32 hexadecimal characters.");

    public static DomainException SwapSameMember() =>
        new("swap.same_member", "Choose a turn that belongs to someone else.");

    public static DomainException SwapTurnGone() =>
        new("swap.turn_gone", "One of these turns has already been handed over or isn't decided yet.");

    public static DomainException SwapAnswered() =>
        new("swap.answered", "This swap has already been answered.", ErrorKind.Conflict);

    public static DomainException SwapAlreadyAsked() =>
        new("swap.already_asked", "There is already an open swap for one of these turns.", ErrorKind.Conflict);

    public static DomainException PhoneInvalid() =>
        new("phone.invalid", "Enter a valid mobile number, like 0300 1234567.");

    public static DomainException PhoneTaken() =>
        new("account.phone_taken", "There's already an account with this mobile number.", ErrorKind.Conflict);

    public static DomainException EmailTaken() =>
        new("account.email_taken", "There's already an account with this email.", ErrorKind.Conflict);

    public static DomainException WrongPassword() =>
        new("account.wrong_password", "The current password isn't right.");

    public static DomainException ResetLinkInvalid() =>
        new("account.reset_link_invalid", "This reset link has expired or was already used. Ask for a new one.");

    public static DomainException FileType() =>
        new("file.type", "Use a JPG, PNG, WebP or PDF file.");

    public static DomainException FileTooLarge() =>
        new("file.too_large", "The file is larger than 8 MB.");

    public static DomainException RemindedRecently() =>
        new("reminder.too_soon", "They were already reminded today.", ErrorKind.Conflict);

    public static DomainException NobodyToRemind() =>
        new("reminder.no_account", "They have no account, so a reminder can't reach them.", ErrorKind.Conflict);
}
