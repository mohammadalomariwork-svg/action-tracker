using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

/// <summary>
/// Project status updates (WO-2026-12 F-2). The query filter (AppDbContext) hides
/// other users' drafts and follows the project's visibility. Rows are only ever
/// soft-deleted (drafts) — the project's are kept with it.
/// </summary>
public class ProjectStatusUpdateConfiguration : IEntityTypeConfiguration<ProjectStatusUpdate>
{
    public const int TextMaxLength = 4000;
    public const int ShortTextMaxLength = 200;

    /// <summary>The filtered unique index that allows one live draft per author per project.</summary>
    public const string OneDraftIndexName = "IX_ProjectStatusUpdates_OneDraftPerAuthor";

    public void Configure(EntityTypeBuilder<ProjectStatusUpdate> builder)
    {
        builder.ToTable("ProjectStatusUpdates");

        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(u => u.Done).HasMaxLength(TextMaxLength);
        builder.Property(u => u.Next).HasMaxLength(TextMaxLength);
        builder.Property(u => u.Blockers).HasMaxLength(TextMaxLength);
        builder.Property(u => u.HeadlineIssue).HasMaxLength(ShortTextMaxLength);
        builder.Property(u => u.AskOfSponsor).HasMaxLength(ShortTextMaxLength);

        builder.Property(u => u.Status).HasConversion<int>().IsRequired();
        builder.Property(u => u.AuthorUserId).IsRequired().HasMaxLength(450);
        builder.Property(u => u.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(u => u.IsDeleted).HasDefaultValue(false);

        // Latest submitted update per project (project responses, the list).
        builder.HasIndex(u => new { u.ProjectId, u.Status, u.SubmittedAt });
        builder.HasIndex(u => u.AuthorUserId);

        // One live draft per author per project — two concurrent creates cannot both win.
        builder.HasIndex(u => new { u.ProjectId, u.AuthorUserId })
            .IsUnique()
            .HasFilter("[Status] = 0 AND [IsDeleted] = 0")
            .HasDatabaseName(OneDraftIndexName);

        // Projects are only soft-deleted; a hard delete is refused rather than erase updates.
        builder.HasOne(u => u.Project)
            .WithMany()
            .HasForeignKey(u => u.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(u => u.Author)
            .WithMany()
            .HasForeignKey(u => u.AuthorUserId)
            .HasPrincipalKey(x => x.Id)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// "Request status update" log (WO-2026-12 F-2). The 24-hour rule is a conditional
/// insert over the (ProjectId, RequestedAt) index (<c>StatusUpdateRequestRecorder</c>).
/// </summary>
public class ProjectStatusUpdateRequestConfiguration : IEntityTypeConfiguration<ProjectStatusUpdateRequest>
{
    public void Configure(EntityTypeBuilder<ProjectStatusUpdateRequest> builder)
    {
        builder.ToTable("ProjectStatusUpdateRequests");

        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(r => r.RequestedByUserId).IsRequired().HasMaxLength(450);
        builder.Property(r => r.RequestedAt).HasDefaultValueSql("GETUTCDATE()");

        builder.HasIndex(r => new { r.ProjectId, r.RequestedAt });
        builder.HasIndex(r => r.RequestedByUserId);

        builder.HasOne(r => r.Project)
            .WithMany()
            .HasForeignKey(r => r.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(r => r.RequestedBy)
            .WithMany()
            .HasForeignKey(r => r.RequestedByUserId)
            .HasPrincipalKey(x => x.Id)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
