using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

/// <summary>
/// WO-2026-15 CM-1 — <c>dbo.CMT_ActionsInbox</c>, owned by the committees management system.
/// <b>Excluded from migrations</b>: no migration ever creates, alters or drops it (as
/// <c>ku_employee_info</c>), and it adds nothing to the model's pending changes. Only the columns
/// CM-1 uses are mapped; the table's other columns (EmployeeNumber, CommitteeId, MeetingId,
/// StatusCode, RelatedDiscussionItem, ActionCreatedDate) are left alone. No query filter: rows are
/// matched to their addressee by <c>CommitteeInboxRules</c>.
/// </summary>
public class CommitteeInboxRowConfiguration : IEntityTypeConfiguration<CommitteeInboxRow>
{
    public const string Schema = "dbo";
    public const string Table  = "CMT_ActionsInbox";

    public void Configure(EntityTypeBuilder<CommitteeInboxRow> builder)
    {
        builder.ToTable(Table, Schema, t => t.ExcludeFromMigrations());
        builder.HasKey(r => r.InboxId);
        builder.Property(r => r.InboxId).ValueGeneratedOnAdd();

        builder.Property(r => r.UserEmail).IsRequired().HasMaxLength(256);
        builder.Property(r => r.EmpNo).HasMaxLength(50);
        builder.Property(r => r.CommitteeCode).IsRequired().HasMaxLength(50);
        builder.Property(r => r.CommitteeName).IsRequired().HasMaxLength(256);
        builder.Property(r => r.MeetingNumber).HasMaxLength(50);
        builder.Property(r => r.MeetingDate).HasColumnType("date");
        builder.Property(r => r.ActionNumber).HasMaxLength(50);
        builder.Property(r => r.ActionDescription).IsRequired();
        builder.Property(r => r.ActionOwner).HasMaxLength(256);
        builder.Property(r => r.DueDate).HasColumnType("date");
        builder.Property(r => r.StatusName).HasMaxLength(50);
        builder.Property(r => r.Priority).HasMaxLength(50);
        builder.Property(r => r.SentDate).HasColumnType("datetime2");
        builder.Property(r => r.ReadDate).HasColumnType("datetime2");
    }
}
