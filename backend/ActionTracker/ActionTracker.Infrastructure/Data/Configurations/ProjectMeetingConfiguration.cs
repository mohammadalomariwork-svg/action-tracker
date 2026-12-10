using ActionTracker.Application.Features.ProjectMeetings;
using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ActionTracker.Infrastructure.Data.Configurations;

/// <summary>
/// Project meetings read from uploaded minutes (WO-2026-14 MM-2). The query filter (AppDbContext)
/// follows the project's visibility plus the meeting's own soft delete. Meetings are only ever
/// soft-deleted; projects and users are never hard-deleted, so every foreign key refuses a hard
/// delete instead of erasing meetings.
/// </summary>
public class ProjectMeetingConfiguration : IEntityTypeConfiguration<ProjectMeeting>
{
    public void Configure(EntityTypeBuilder<ProjectMeeting> builder)
    {
        builder.ToTable("ProjectMeetings");

        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(m => m.Title).IsRequired().HasMaxLength(ProjectMeetingRules.TitleMax);
        builder.Property(m => m.UploadTitle).HasMaxLength(ProjectMeetingRules.TitleMax);
        builder.Property(m => m.MeetingNumber).HasMaxLength(ProjectMeetingRules.MeetingNumberMax);
        builder.Property(m => m.MeetingTime).HasMaxLength(ProjectMeetingRules.MeetingTimeMax);
        builder.Property(m => m.Location).HasMaxLength(ProjectMeetingRules.LocationMax);
        builder.Property(m => m.Duration).HasMaxLength(ProjectMeetingRules.DurationMax);
        builder.Property(m => m.Summary).HasMaxLength(ProjectMeetingRules.SummaryMax);
        builder.Property(m => m.IsConfidentialInDocument).HasDefaultValue(false);

        // Status and IsDeleted are concurrency tokens (no column change): the job, a retry, the
        // stale sweep and a removal write only while the row still has the state they read.
        builder.Property(m => m.Status).HasConversion<int>().IsRequired().IsConcurrencyToken();
        builder.Property(m => m.IsDeleted).HasDefaultValue(false).IsConcurrencyToken();

        builder.Property(m => m.FailureKind).HasMaxLength(ProjectMeetingRules.FailureKindMax);
        builder.Property(m => m.FailureMessage).HasMaxLength(ProjectMeetingRules.FailureMessageMax);
        builder.Property(m => m.FileSha256).IsRequired().HasMaxLength(ProjectMeetingRules.Sha256Length).IsFixedLength().IsUnicode(false);
        builder.Property(m => m.ConverterJobId).HasMaxLength(ProjectMeetingRules.JobIdMax);
        builder.Property(m => m.Warning).HasMaxLength(ProjectMeetingRules.WarningMax);
        builder.Property(m => m.Model).HasMaxLength(ProjectMeetingRules.ModelMax);
        builder.Property(m => m.Cost).HasPrecision(18, 6);
        builder.Property(m => m.PromptVersion).IsRequired().HasMaxLength(ProjectMeetingRules.PromptVersionMax);
        builder.Property(m => m.ExtractionJson).HasColumnType("nvarchar(max)");
        builder.Property(m => m.UploadedByUserId).IsRequired().HasMaxLength(450);
        builder.Property(m => m.DeletedByUserId).HasMaxLength(450);
        builder.Property(m => m.CreatedAt).HasDefaultValueSql("GETUTCDATE()");
        builder.Property(m => m.AttemptCount).HasDefaultValue(1);

        // The project's meetings; the same file on a project (Q12); one import in progress per project.
        builder.HasIndex(m => new { m.ProjectId, m.FileSha256 });
        builder.HasIndex(m => new { m.ProjectId, m.Status });
        // The hourly limit: the user's attempts of the last hour.
        builder.HasIndex(m => new { m.UploadedByUserId, m.AttemptStartedAt });

        builder.HasOne(m => m.Project)
            .WithMany()
            .HasForeignKey(m => m.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(m => m.UploadedBy)
            .WithMany()
            .HasForeignKey(m => m.UploadedByUserId)
            .HasPrincipalKey(u => u.Id)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(m => m.Actions)
            .WithOne(a => a.Meeting)
            .HasForeignKey(a => a.MeetingId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
/// The actions proposed from a meeting's minutes (WO-2026-14 MM-2). Follow their meeting (query
/// filter). No foreign key to the milestone or the created action item: MM-3 checks both through
/// their own services, and a removed one must not block anything.
/// </summary>
public class ProjectMeetingActionConfiguration : IEntityTypeConfiguration<ProjectMeetingAction>
{
    public void Configure(EntityTypeBuilder<ProjectMeetingAction> builder)
    {
        builder.ToTable("ProjectMeetingActions");

        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id)
            .HasColumnType("uniqueidentifier")
            .HasDefaultValueSql("NEWID()")
            .ValueGeneratedOnAdd();

        builder.Property(a => a.ExtractedNumber).HasMaxLength(ProjectMeetingRules.ActionNumberMax);
        builder.Property(a => a.ExtractedDescription).HasMaxLength(ProjectMeetingRules.ExtractedTextMax);
        builder.Property(a => a.ExtractedOwner).HasMaxLength(ProjectMeetingRules.OwnerMax);
        builder.Property(a => a.ExtractedStatus).HasDefaultValue(1);
        builder.Property(a => a.ExtractedPriority).HasMaxLength(ProjectMeetingRules.PriorityTextMax);
        builder.Property(a => a.ExtractedNotes).HasMaxLength(ProjectMeetingRules.ExtractedTextMax);
        builder.Property(a => a.RelatedDiscussionItem).HasMaxLength(ProjectMeetingRules.RelatedItemMax);

        builder.Property(a => a.Title).IsRequired().HasMaxLength(ProjectMeetingRules.ActionTitleMax);
        builder.Property(a => a.Description).HasMaxLength(ProjectMeetingRules.ActionDescriptionMax);
        builder.Property(a => a.AssigneeIdsJson).IsRequired().HasMaxLength(4000).HasDefaultValue("[]");
        builder.Property(a => a.Priority).HasConversion<int>().IsRequired();

        // State is a concurrency token (no column change): MM-3's create writes only while the row
        // is still in the state it read, so one action is never created twice.
        builder.Property(a => a.State).HasConversion<int>().IsRequired().IsConcurrencyToken();
        builder.Property(a => a.LastError).HasMaxLength(ProjectMeetingRules.LastErrorMax);

        builder.HasIndex(a => new { a.MeetingId, a.SortOrder });
        builder.HasIndex(a => a.CreatedActionItemId).HasFilter("[CreatedActionItemId] IS NOT NULL");
    }
}
