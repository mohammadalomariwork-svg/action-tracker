using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

/// <summary>
/// Schedule changes after a project's baseline (WO-2026-11 P-4b, rule 6). History:
/// never updated or deleted by the app. The query filter (AppDbContext) follows the
/// project's visibility.
/// </summary>
public class ProjectScheduleChangeConfiguration : IEntityTypeConfiguration<ProjectScheduleChange>
{
    /// <summary>A typed reason is at most 1000 characters; an approved request's reason (≤ 2000) is kept whole.</summary>
    public const int ReasonMaxLength = 2000;

    public void Configure(EntityTypeBuilder<ProjectScheduleChange> builder)
    {
        builder.ToTable("ProjectScheduleChanges");

        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(c => c.RecordType).HasConversion<int>();
        builder.Property(c => c.Cause).HasConversion<int>();

        builder.Property(c => c.RecordCode).IsRequired().HasMaxLength(50);
        builder.Property(c => c.RecordName).IsRequired().HasMaxLength(255);
        builder.Property(c => c.ChangedByUserId).HasMaxLength(450);
        builder.Property(c => c.Reason).HasMaxLength(ReasonMaxLength);

        builder.Property(c => c.ChangedAt).HasDefaultValueSql("GETUTCDATE()");

        // The project page lists a project's changes, newest first.
        builder.HasIndex(c => new { c.ProjectId, c.ChangedAt });
        builder.HasIndex(c => new { c.RecordType, c.RecordId });
        builder.HasIndex(c => c.ChangedByUserId);

        // History must not disappear with its project: projects are only soft-deleted,
        // and a hard delete would be refused rather than erase the history.
        builder.HasOne(c => c.Project)
            .WithMany()
            .HasForeignKey(c => c.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.ChangedBy)
            .WithMany()
            .HasForeignKey(c => c.ChangedByUserId)
            .HasPrincipalKey(u => u.Id)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
