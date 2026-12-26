using System.Text.Json;
using Baari.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Baari.Infrastructure.Data;

public sealed class AppDb(DbContextOptions<AppDb> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordReset> PasswordResets => Set<PasswordReset>();
    public DbSet<Committee> Committees => Set<Committee>();
    public DbSet<Member> Members => Set<Member>();
    public DbSet<Seat> Seats => Set<Seat>();
    public DbSet<Round> Rounds => Set<Round>();
    public DbSet<Payout> Payouts => Set<Payout>();
    public DbSet<Installment> Installments => Set<Installment>();
    public DbSet<Submission> Submissions => Set<Submission>();
    public DbSet<ProofFile> ProofFiles => Set<ProofFile>();
    public DbSet<Draw> Draws => Set<Draw>();
    public DbSet<SwapRequest> Swaps => Set<SwapRequest>();
    public DbSet<LedgerEntry> Ledger => Set<LedgerEntry>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<SentReminder> SentReminders => Set<SentReminder>();
    public DbSet<OutboxEmail> OutboxEmails => Set<OutboxEmail>();

    /// <summary>A committee with everything its rules look at. Installments are left out: there can be thousands.</summary>
    public IQueryable<Committee> CommitteesWithParts => Committees
        .Include(c => c.Members)
        .Include(c => c.Seats)
        .Include(c => c.Rounds).ThenInclude(r => r.Payout)
        .AsSplitQuery();

    protected override void ConfigureConventions(ModelConfigurationBuilder configuration)
    {
        // Enums are stored as words, so the tables can be read without a key.
        foreach (var type in typeof(Committee).Assembly.GetTypes().Where(t => t.IsEnum))
            configuration.Properties(type).HaveConversion<string>().HaveMaxLength(24);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<User>(user =>
        {
            user.Property(u => u.Name).HasMaxLength(80);
            user.Property(u => u.Phone).HasMaxLength(16);
            user.Property(u => u.Email).HasMaxLength(254);
            user.Property(u => u.Language).HasMaxLength(2);
            user.HasIndex(u => u.Phone).IsUnique();
            user.HasIndex(u => u.Email).IsUnique();
        });

        model.Entity<RefreshToken>(token =>
        {
            token.HasIndex(t => t.TokenHash).IsUnique();
            token.HasIndex(t => t.SessionId);
            token.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<PasswordReset>(reset =>
        {
            reset.HasIndex(r => r.TokenHash).IsUnique();
            reset.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<Committee>(committee =>
        {
            committee.ToTable(t =>
            {
                t.HasCheckConstraint("ck_committees_amount", "amount > 0");
                t.HasCheckConstraint("ck_committees_grace_days", "grace_days BETWEEN 0 AND 15");
            });
            committee.Property(c => c.Name).HasMaxLength(80);
            committee.Property(c => c.Note).HasMaxLength(500);
            committee.Property(c => c.InviteCode).HasMaxLength(8);
            committee.Property(c => c.ShareToken).HasMaxLength(24);
            committee.HasIndex(c => c.InviteCode).IsUnique();
            committee.HasIndex(c => c.ShareToken).IsUnique();
            committee.HasOne<User>().WithMany().HasForeignKey(c => c.OrganizerId).OnDelete(DeleteBehavior.Restrict);
            committee.HasMany(c => c.Members).WithOne().HasForeignKey(m => m.CommitteeId);
            committee.HasMany(c => c.Seats).WithOne().HasForeignKey(s => s.CommitteeId);
            committee.HasMany(c => c.Rounds).WithOne().HasForeignKey(r => r.CommitteeId);
        });

        model.Entity<Member>(member =>
        {
            member.Property(m => m.Name).HasMaxLength(80);
            member.Property(m => m.Phone).HasMaxLength(16);
            member.Property(m => m.ClaimCode).HasMaxLength(16);
            member.HasIndex(m => m.ClaimCode).IsUnique();
            member.HasIndex(m => new { m.CommitteeId, m.UserId }).IsUnique();
            member.HasIndex(m => m.UserId);
            member.HasOne<User>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        // "One seat per turn" and "one number per seat" are deferred constraints, added in the migration.
        // A swap breaks them for a moment inside its transaction, which a normal unique index won't allow.
        model.Entity<Seat>().HasOne<Member>().WithMany().HasForeignKey(s => s.MemberId).OnDelete(DeleteBehavior.Cascade);

        model.Entity<Round>(round =>
        {
            round.HasIndex(r => new { r.CommitteeId, r.Number }).IsUnique();
            round.HasMany(r => r.Installments).WithOne().HasForeignKey(i => i.RoundId);
            round.HasOne(r => r.Payout).WithOne().HasForeignKey<Payout>(p => p.RoundId);
        });

        model.Entity<Payout>(payout =>
        {
            payout.HasKey(p => p.RoundId);
            payout.Property(p => p.Reference).HasMaxLength(60);
            payout.Property(p => p.Problem).HasMaxLength(300);
        });

        model.Entity<Installment>(installment =>
        {
            installment.HasIndex(i => new { i.RoundId, i.MemberId }).IsUnique();
            installment.HasIndex(i => new { i.CommitteeId, i.Status });
            installment.HasOne<Member>().WithMany().HasForeignKey(i => i.MemberId).OnDelete(DeleteBehavior.Restrict);
            installment.HasMany(i => i.Submissions).WithOne().HasForeignKey(s => s.InstallmentId);
        });

        model.Entity<Submission>(submission =>
        {
            submission.Property(s => s.Reference).HasMaxLength(60);
            submission.Property(s => s.Note).HasMaxLength(300);
            submission.Property(s => s.Reason).HasMaxLength(300);
            submission.HasIndex(s => new { s.CommitteeId, s.Status });
            submission.HasIndex(s => s.InstallmentId).IsUnique().HasFilter("status = 'Pending'").HasDatabaseName("ix_submissions_one_pending");
            submission.HasOne<ProofFile>().WithMany().HasForeignKey(s => s.ProofId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<ProofFile>(file =>
        {
            file.Property(f => f.StorageName).HasMaxLength(60);
            file.Property(f => f.ContentType).HasMaxLength(40);
            file.Property(f => f.Sha256).HasMaxLength(64);
            file.HasIndex(f => f.Sha256);
        });

        model.Entity<Draw>(draw =>
        {
            draw.Property(d => d.Seal).HasMaxLength(64);
            draw.Property(d => d.Secret).HasMaxLength(64);
            draw.HasIndex(d => d.CommitteeId).IsUnique().HasFilter("status IN ('Open', 'Revealing')").HasDatabaseName("ix_draws_one_open");
            draw.HasOne<Committee>().WithMany().HasForeignKey(d => d.CommitteeId).OnDelete(DeleteBehavior.Restrict);
            draw.HasMany(d => d.Marks).WithOne().HasForeignKey(m => m.DrawId);
        });

        model.Entity<DrawMark>(mark =>
        {
            mark.HasKey(m => new { m.DrawId, m.MemberId });
            mark.Property(m => m.Value).HasMaxLength(32);
        });

        model.Entity<SwapRequest>(swap =>
        {
            swap.Property(s => s.Note).HasMaxLength(300);
            swap.HasIndex(s => new { s.CommitteeId, s.Status });
            swap.HasOne<Committee>().WithMany().HasForeignKey(s => s.CommitteeId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<LedgerEntry>(entry =>
        {
            entry.ToTable("ledger_entries");
            entry.Property(e => e.PreviousHash).HasMaxLength(64);
            entry.Property(e => e.Hash).HasMaxLength(64);
            entry.HasIndex(e => new { e.CommitteeId, e.Sequence }).IsUnique();
            entry.HasOne<Committee>().WithMany().HasForeignKey(e => e.CommitteeId).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<Notification>(notification =>
        {
            notification.Property(n => n.Kind).HasMaxLength(40);
            notification.Property(n => n.Data).HasColumnType("jsonb").HasConversion(
                data => JsonSerializer.Serialize(data, JsonSerializerOptions.Web),
                json => JsonSerializer.Deserialize<Dictionary<string, string>>(json, JsonSerializerOptions.Web) ?? new(),
                new ValueComparer<Dictionary<string, string>>((a, b) => ReferenceEquals(a, b), data => data.Count, data => data));
            notification.HasIndex(n => new { n.UserId, n.CreatedAt });
            notification.HasOne<User>().WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<SentReminder>(reminder =>
        {
            reminder.HasKey(r => new { r.InstallmentId, r.Step });
            reminder.Property(r => r.Step).HasMaxLength(20);
            reminder.HasOne<Installment>().WithMany().HasForeignKey(r => r.InstallmentId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<OutboxEmail>(email =>
        {
            email.Property(e => e.To).HasMaxLength(254);
            email.Property(e => e.Subject).HasMaxLength(200);
            email.HasIndex(e => e.NextAttemptAt).HasFilter("sent_at IS NULL").HasDatabaseName("ix_outbox_emails_waiting");
        });

        // Ids are made in code. Without this, EF takes a new child that already has an id for an existing row.
        foreach (var key in model.Model.GetEntityTypes().SelectMany(e => e.GetKeys()).SelectMany(k => k.Properties))
            if (key.ClrType == typeof(Guid)) key.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
    }
}
