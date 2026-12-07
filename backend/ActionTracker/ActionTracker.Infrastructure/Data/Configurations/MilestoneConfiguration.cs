using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

public class MilestoneConfiguration : IEntityTypeConfiguration<Milestone>
{
    public void Configure(EntityTypeBuilder<Milestone> builder)
    {
        builder.ToTable("Milestones");

        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(m => m.MilestoneCode)
            .IsRequired()
            .HasMaxLength(20);

        builder.HasIndex(m => m.MilestoneCode)
            .IsUnique();

        builder.Property(m => m.Name)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(m => m.Description)
            .HasMaxLength(5000);

        // WO-2026-11 P-4 (AM-1): optional. The column keeps its default 1 only for
        // older code that leaves the column out of an INSERT during the switch-over;
        // ValueGeneratedNever makes EF always write the value, NULL included —
        // without it a null phase equals the sentinel and SQL Server would store 1.
        builder.Property(m => m.Phase)
            .HasConversion<int>()
            .HasDefaultValue(ProjectPhase.Initiation)
            .ValueGeneratedNever();

        // WO-2026-11 P-4 (AM-2): the project's General milestone.
        builder.Property(m => m.IsGeneral)
            .HasDefaultValue(false);

        // WO-2026-12 F-1: gate and key-milestone flags. The database default lets older code,
        // which leaves the columns out of its INSERT, keep working after the migration.
        builder.Property(m => m.IsGate)
            .HasDefaultValue(false);

        builder.Property(m => m.IsKeyMilestone)
            .HasDefaultValue(false);

        builder.Property(m => m.Status)
            .HasConversion<int>()
            .HasDefaultValue(MilestoneStatus.NotStarted);

        builder.Property(m => m.CompletionPercentage)
            .HasColumnType("decimal(5,2)")
            .HasDefaultValue(0m);

        builder.Property(m => m.IsDeadlineFixed)
            .HasDefaultValue(false);

        builder.Property(m => m.IsDeleted)
            .HasDefaultValue(false);

        builder.Property(m => m.CreatedAt)
            .HasDefaultValueSql("GETUTCDATE()");

        builder.Property(m => m.ApproverUserId)
            .HasMaxLength(450);

        // FK to Project
        builder.HasOne(m => m.Project)
            .WithMany()
            .HasForeignKey(m => m.ProjectId)
            .OnDelete(DeleteBehavior.Cascade);

        // FK to Approver (ApplicationUser, optional)
        builder.HasOne(m => m.Approver)
            .WithMany()
            .HasForeignKey(m => m.ApproverUserId)
            .HasPrincipalKey(u => u.Id)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(m => m.ProjectId);
        builder.HasIndex(m => m.Status);
        builder.HasIndex(m => new { m.ProjectId, m.SequenceOrder });

        // At most one live General milestone per project (P-4). The named overload
        // matters: an unnamed HasIndex(m => m.ProjectId) is the same index as the one
        // above and would replace IX_Milestones_ProjectId.
        builder.HasIndex(m => m.ProjectId, "IX_Milestones_ProjectId_General")
            .IsUnique()
            .HasFilter("[IsGeneral] = 1 AND [IsDeleted] = 0");

        // Query filter for soft delete
        builder.HasQueryFilter(m => !m.IsDeleted);
    }
}
