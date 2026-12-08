using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

/// <summary>
/// Project decisions (WO-2026-12 F-3). The query filter (AppDbContext) follows the project's
/// visibility. Rows are only ever soft-deleted; projects, milestones and users are never
/// hard-deleted, so every foreign key refuses a hard delete instead of erasing decisions.
/// </summary>
public class ProjectDecisionConfiguration : IEntityTypeConfiguration<ProjectDecision>
{
    public const int CodeMaxLength = 20;
    public const int TitleMaxLength = 255;
    public const int TextMaxLength = 4000;
    public const int ImpactMaxLength = 500;

    public void Configure(EntityTypeBuilder<ProjectDecision> builder)
    {
        builder.ToTable("ProjectDecisions");

        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(d => d.DecisionCode).IsRequired().HasMaxLength(CodeMaxLength);
        builder.Property(d => d.Title).IsRequired().HasMaxLength(TitleMaxLength);
        builder.Property(d => d.Description).HasMaxLength(TextMaxLength);
        builder.Property(d => d.ImpactIfLate).HasMaxLength(ImpactMaxLength);
        builder.Property(d => d.DecisionText).HasMaxLength(TextMaxLength);

        // Status and IsDeleted are concurrency tokens (no column change): an edit, decide, withdraw,
        // delete or restore writes only while the row still has the state it was read with, so two
        // people deciding at the same moment cannot both win (the second gets 409 / 404).
        builder.Property(d => d.Status).HasConversion<int>().IsRequired().IsConcurrencyToken();
        builder.Property(d => d.DecisionOwnerUserId).IsRequired().HasMaxLength(450);
        builder.Property(d => d.RaisedByUserId).IsRequired().HasMaxLength(450);
        builder.Property(d => d.DecidedByUserId).HasMaxLength(450);
        builder.Property(d => d.WithdrawnByUserId).HasMaxLength(450);
        builder.Property(d => d.RaisedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(d => d.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(d => d.IsDeleted).HasDefaultValue(false).IsConcurrencyToken();

        // DEC-NNN is unique per project over every row, deleted ones included (codes are never reused).
        builder.HasIndex(d => new { d.ProjectId, d.DecisionCode }).IsUnique();
        builder.HasIndex(d => new { d.ProjectId, d.Status });
        // "Mine": the caller's pending decisions.
        builder.HasIndex(d => new { d.DecisionOwnerUserId, d.Status });

        builder.HasOne(d => d.Project)
            .WithMany()
            .HasForeignKey(d => d.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.Milestone)
            .WithMany()
            .HasForeignKey(d => d.MilestoneId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.DecisionOwner)
            .WithMany()
            .HasForeignKey(d => d.DecisionOwnerUserId)
            .HasPrincipalKey(u => u.Id)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.RaisedBy)
            .WithMany()
            .HasForeignKey(d => d.RaisedByUserId)
            .HasPrincipalKey(u => u.Id)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.DecidedBy)
            .WithMany()
            .HasForeignKey(d => d.DecidedByUserId)
            .HasPrincipalKey(u => u.Id)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.WithdrawnBy)
            .WithMany()
            .HasForeignKey(d => d.WithdrawnByUserId)
            .HasPrincipalKey(u => u.Id)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
