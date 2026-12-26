namespace Baari.Domain;

public sealed record PaymentDetails(PaymentMethod Method, string? Reference, DateOnly PaidOn, string? Note);

/// <summary>What one member owes for one round. Someone with two shares pays both in one installment.</summary>
public sealed class Installment
{
    private readonly List<Submission> _submissions = [];

    private Installment() { }

    internal Installment(Guid committeeId, Guid roundId, Guid memberId, long amount)
    {
        Id = Guid.CreateVersion7();
        CommitteeId = committeeId;
        RoundId = roundId;
        MemberId = memberId;
        Amount = amount;
    }

    public Guid Id { get; private set; }
    public Guid CommitteeId { get; private set; }
    public Guid RoundId { get; private set; }
    public Guid MemberId { get; private set; }
    public long Amount { get; private set; }
    public InstallmentStatus Status { get; private set; }
    public DateOnly? PaidOn { get; private set; }
    public PaymentMethod? Method { get; private set; }

    /// <summary>Every proof ever sent, including the ones that were sent back.</summary>
    public IReadOnlyList<Submission> Submissions => _submissions;

    private Submission? Pending => _submissions.SingleOrDefault(s => s.Status == SubmissionStatus.Pending);

    /// <summary>
    /// How this payment looks on a given day. A payment waiting for the organizer never counts as late:
    /// the member has done their part.
    /// </summary>
    public InstallmentState StateOn(DateOnly today, DateOnly dueDate, int graceDays)
    {
        var lastGoodDay = dueDate.AddDays(graceDays);
        return Status switch
        {
            InstallmentStatus.Paid => PaidOn > lastGoodDay ? InstallmentState.PaidLate : InstallmentState.Paid,
            InstallmentStatus.InReview => InstallmentState.InReview,
            _ when today > lastGoodDay => InstallmentState.Late,
            _ when today >= dueDate.AddDays(-7) => InstallmentState.Due,
            _ => InstallmentState.Upcoming,
        };
    }

    /// <summary>A member says they paid. Sending a new proof replaces one that hasn't been answered.</summary>
    public Submission Submit(Guid userId, PaymentDetails details, Guid? proofId, DateOnly today, DateTimeOffset now)
    {
        RequireValid(details, today);
        if (proofId is null && details.Method != PaymentMethod.Cash) throw Errors.ProofRequired();

        Pending?.Answer(SubmissionStatus.Replaced, null, now);
        var submission = new Submission(this, userId, byOrganizer: false, details, proofId, now);
        _submissions.Add(submission);
        Status = InstallmentStatus.InReview;
        return submission;
    }

    /// <summary>
    /// The id makes sure the organizer answers the proof they were looking at,
    /// not one the member sent a second ago.
    /// </summary>
    public Submission Approve(Guid submissionId, DateTimeOffset now)
    {
        var submission = RequirePending(submissionId);
        submission.Answer(SubmissionStatus.Approved, null, now);
        MarkPaid(submission.PaidOn, submission.Method);
        return submission;
    }

    public Submission SendBack(Guid submissionId, string reason, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw Errors.ReasonRequired();
        var submission = RequirePending(submissionId);
        submission.Answer(SubmissionStatus.SentBack, reason.Trim(), now);
        Status = InstallmentStatus.Due;
        return submission;
    }

    /// <summary>The organizer received the money directly, usually as cash.</summary>
    public Submission RecordByOrganizer(Guid userId, PaymentDetails details, DateOnly today, DateTimeOffset now)
    {
        RequireValid(details, today);

        Pending?.Answer(SubmissionStatus.Replaced, null, now);
        var submission = new Submission(this, userId, byOrganizer: true, details, proofId: null, now);
        submission.Answer(SubmissionStatus.Approved, null, now);
        _submissions.Add(submission);
        MarkPaid(details.PaidOn, details.Method);
        return submission;
    }

    /// <summary>Undoes a payment recorded by mistake. The earlier entry stays in the history.</summary>
    public void Reopen(string reason, DateTimeOffset now)
    {
        if (Status != InstallmentStatus.Paid) throw Errors.NotPaid();
        if (string.IsNullOrWhiteSpace(reason)) throw Errors.ReasonRequired();
        _submissions.SingleOrDefault(s => s.Status == SubmissionStatus.Approved)?.Answer(SubmissionStatus.Reversed, reason.Trim(), now);
        Status = InstallmentStatus.Due;
        PaidOn = null;
        Method = null;
    }

    internal void CarryOver(DateOnly paidOn) => MarkPaid(paidOn, PaymentMethod.CarriedOver);

    private void MarkPaid(DateOnly paidOn, PaymentMethod method)
    {
        Status = InstallmentStatus.Paid;
        PaidOn = paidOn;
        Method = method;
    }

    private void RequireValid(PaymentDetails details, DateOnly today)
    {
        if (Status == InstallmentStatus.Paid) throw Errors.AlreadyPaid();
        if (details.PaidOn > today) throw Errors.PaidInFuture();
        // "Carried over" is only ever set by the app, when a committee moves here from a notebook.
        if (details.Method == PaymentMethod.CarriedOver || !Enum.IsDefined(details.Method)) throw Errors.MethodInvalid();
    }

    private Submission RequirePending(Guid submissionId)
    {
        if (Status == InstallmentStatus.Paid) throw Errors.AlreadyPaid();
        var pending = Pending;
        return pending is not null && pending.Id == submissionId ? pending : throw Errors.ProofReplaced();
    }
}

/// <summary>One claim that an installment was paid, with its proof and the organizer's answer.</summary>
public sealed class Submission
{
    private Submission() { }

    internal Submission(Installment installment, Guid userId, bool byOrganizer, PaymentDetails details, Guid? proofId, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7();
        CommitteeId = installment.CommitteeId;
        InstallmentId = installment.Id;
        SubmittedByUserId = userId;
        ByOrganizer = byOrganizer;
        Method = details.Method;
        Reference = string.IsNullOrWhiteSpace(details.Reference) ? null : details.Reference.Trim();
        PaidOn = details.PaidOn;
        Note = string.IsNullOrWhiteSpace(details.Note) ? null : details.Note.Trim();
        ProofId = proofId;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }
    public Guid CommitteeId { get; private set; }
    public Guid InstallmentId { get; private set; }
    public Guid SubmittedByUserId { get; private set; }
    public bool ByOrganizer { get; private set; }
    public PaymentMethod Method { get; private set; }
    public string? Reference { get; private set; }
    public DateOnly PaidOn { get; private set; }
    public string? Note { get; private set; }
    public Guid? ProofId { get; private set; }
    public SubmissionStatus Status { get; private set; }
    public string? Reason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? AnsweredAt { get; private set; }

    internal void Answer(SubmissionStatus status, string? reason, DateTimeOffset now)
    {
        Status = status;
        Reason = reason;
        AnsweredAt = now;
    }
}

/// <summary>A stored screenshot or receipt. The hash is how a reused screenshot is spotted.</summary>
public sealed class ProofFile
{
    private ProofFile() { }

    public ProofFile(string storageName, string contentType, long size, string sha256, Guid uploadedByUserId, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7();
        StorageName = storageName;
        ContentType = contentType;
        Size = size;
        Sha256 = sha256;
        UploadedByUserId = uploadedByUserId;
        CreatedAt = now;
    }

    public Guid Id { get; private set; }
    public string StorageName { get; private set; } = "";
    public string ContentType { get; private set; } = "";
    public long Size { get; private set; }
    public string Sha256 { get; private set; } = "";
    public Guid UploadedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
