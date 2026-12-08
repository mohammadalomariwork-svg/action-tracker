using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

/// <summary>
/// Project dependencies (WO-2026-12 F-4). The query filter (AppDbContext) needs both ends visible.
/// Rows are only ever soft-deleted; projects, milestones and users are never hard-deleted, so every
/// foreign key refuses a hard delete instead of erasing dependencies.
/// </summary>
public class ProjectDependencyConfiguration : IEntityTypeConfiguration<ProjectDependency>
{
    public const int NoteMaxLength = 500;

    public void Configure(EntityTypeBuilder<ProjectDependency> builder)
    {
        builder.ToTable("ProjectDependencies");

        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(d => d.Note).HasMaxLength(NoteMaxLength);
        builder.Property(d => d.CreatedByUserId).IsRequired().HasMaxLength(450);
        builder.Property(d => d.DeletedByUserId).HasMaxLength(450);
        builder.Property(d => d.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        // A concurrency token (no column change): of two deletes at the same moment exactly one writes.
        builder.Property(d => d.IsDeleted).HasDefaultValue(false).IsConcurrencyToken();

        // One live row per pair of ends. SQL Server treats NULLs as equal in a unique index, so a
        // project-level end (no milestone) is covered too. Deleted rows are free to repeat.
        builder.HasIndex(d => new { d.PredecessorProjectId, d.PredecessorMilestoneId, d.SuccessorProjectId, d.SuccessorMilestoneId })
            .IsUnique()
            .HasDatabaseName("IX_ProjectDependencies_Ends_Live")
            .HasFilter("[IsDeleted] = 0");
        // The lists by project (both directions) and the cascades read deleted rows too.
        builder.HasIndex(d => d.PredecessorProjectId).HasDatabaseName("IX_ProjectDependencies_PredecessorProjectId");
        builder.HasIndex(d => d.SuccessorProjectId).HasDatabaseName("IX_ProjectDependencies_SuccessorProjectId");
        builder.HasIndex(d => d.PredecessorMilestoneId);
        builder.HasIndex(d => d.SuccessorMilestoneId);

        builder.HasOne(d => d.PredecessorProject)
            .WithMany()
            .HasForeignKey(d => d.PredecessorProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.PredecessorMilestone)
            .WithMany()
            .HasForeignKey(d => d.PredecessorMilestoneId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.SuccessorProject)
            .WithMany()
            .HasForeignKey(d => d.SuccessorProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.SuccessorMilestone)
            .WithMany()
            .HasForeignKey(d => d.SuccessorMilestoneId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.CreatedBy)
            .WithMany()
            .HasForeignKey(d => d.CreatedByUserId)
            .HasPrincipalKey(u => u.Id)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
