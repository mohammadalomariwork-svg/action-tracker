using ActionTracker.Domain.Enums;

namespace ActionTracker.Domain.Entities;

/// <summary>
/// A project status update (WO-2026-12 F-2): what was done, what comes next, what
/// blocks, the headline issue and the ask of the sponsor, as of
/// <see cref="ReportDate"/>.
/// <para>
/// Rules (mirroring action updates, WO-2026-11 A-3): a
/// <see cref="ProjectStatusUpdateStatus.Draft"/> is visible to its author only
/// (enforced by the query filter), can be edited and deleted by its author — one
/// draft per author per project; <c>Submit</c> is one-way; a
/// <see cref="ProjectStatusUpdateStatus.Submitted"/> update cannot be changed or
/// deleted by anyone, Admin included. Written by whoever may manage the project,
/// read by whoever sees it. Not an action item; never counted by the existing
/// dashboards.
/// </para>
/// </summary>
public class ProjectStatusUpdate
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }

    /// <summary>The day the update describes (a calendar day at midnight; not after today).</summary>
    public DateTime ReportDate { get; set; }

    public string? Done { get; set; }
    public string? Next { get; set; }
    public string? Blockers { get; set; }
    public string? HeadlineIssue { get; set; }
    public string? AskOfSponsor { get; set; }

    public ProjectStatusUpdateStatus Status { get; set; } = ProjectStatusUpdateStatus.Draft;

    /// <summary>When the update was submitted (UTC); null while it is a draft.</summary>
    public DateTime? SubmittedAt { get; set; }

    public string AuthorUserId { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    /// <summary>Soft delete — only drafts are ever deleted.</summary>
    public bool IsDeleted { get; set; }

    // Navigation
    public Project Project { get; set; } = null!;
    public ApplicationUser Author { get; set; } = null!;
}

/// <summary>
/// One "Request status update" (WO-2026-12 F-2, Q8): who asked, when. Holds the
/// once-per-project-in-24-hours rule and the "last request" a project shows. Never
/// changed or deleted by the app; follows the project's visibility.
/// </summary>
public class ProjectStatusUpdateRequest
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string RequestedByUserId { get; set; } = string.Empty;
    public DateTime RequestedAt { get; set; }

    // Navigation
    public Project Project { get; set; } = null!;
    public ApplicationUser RequestedBy { get; set; } = null!;
}
