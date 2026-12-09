using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

/// <summary>
/// Weekly project snapshots (WO-2026-12 F-7). One row per project and week; the query filter
/// (AppDbContext) follows the project. <see cref="Project"/> has no navigation to its snapshots, so
/// no existing project query can join the table.
/// </summary>
public class ProjectSnapshotConfiguration : IEntityTypeConfiguration<ProjectSnapshot>
{
    public const int RagMaxLength = 5;

    public void Configure(EntityTypeBuilder<ProjectSnapshot> builder)
    {
        builder.ToTable("ProjectSnapshots");

        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(s => s.SnapshotDate).HasColumnType("date");
        builder.Property(s => s.PercentComplete).HasPrecision(5, 1);
        builder.Property(s => s.PlannedPercent).HasPrecision(5, 1);
        builder.Property(s => s.Rag).HasMaxLength(RagMaxLength);
        builder.Property(s => s.CreatedAt).HasDefaultValueSql("GETUTCDATE()");

        // One row per project and week: a second run of the week updates it; the last guard
        // when two API instances run the job at once (the writer also takes an application lock).
        builder.HasIndex(s => new { s.ProjectId, s.SnapshotDate })
            .IsUnique()
            .HasDatabaseName("IX_ProjectSnapshots_ProjectId_SnapshotDate");

        // Projects are never hard-deleted; refuse a hard delete instead of erasing history.
        builder.HasOne(s => s.Project)
            .WithMany()
            .HasForeignKey(s => s.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
