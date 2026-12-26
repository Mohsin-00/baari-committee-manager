namespace Baari.Domain;

public enum Frequency { Weekly, Fortnightly, Monthly }

public enum TurnMethod
{
    /// <summary>The organizer sets who gets the pot in which round.</summary>
    Fixed,

    /// <summary>One live draw decides every turn, and the committee starts when it ends.</summary>
    DrawOnce,

    /// <summary>A live draw picks one name in every round.</summary>
    DrawEachRound,
}

public enum CommitteeStatus { Forming, Active, Completed, Cancelled }

public enum MemberStatus { Requested, Active }

public enum PaymentMethod
{
    Cash,
    BankTransfer,
    Raast,
    Easypaisa,
    JazzCash,
    Other,

    /// <summary>Settled in the old notebook before the committee was moved here.</summary>
    CarriedOver,
}

public enum InstallmentStatus { Due, InReview, Paid }

/// <summary>What people see. Worked out from the stored status and today's date, never stored.</summary>
public enum InstallmentState { Upcoming, Due, Late, InReview, Paid, PaidLate }

public enum SubmissionStatus { Pending, Approved, SentBack, Replaced, Reversed }

public enum DrawScope { AllTurns, OneTurn }

public enum DrawStatus { Open, Revealing, Completed, Cancelled }

public enum SwapStatus { AwaitingMember, AwaitingOrganizer, Done, Declined, Cancelled }
