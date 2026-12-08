using System.ComponentModel.DataAnnotations.Schema;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Domain.Entities;

public class ActionItem
{
    public Guid Id { get; set; }

    /// <summary>Human-readable identifier in format ACT-001.</summary>
    public string ActionId { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    /// <summary>The workspace this action item belongs to.</summary>
    public Guid WorkspaceId { get; set; }

    /// <summary>Optional link to a project.</summary>
    public Guid? ProjectId { get; set; }

    /// <summary>Optional link to a milestone within a project.</summary>
    public Guid? MilestoneId { get; set; }

    /// <summary>True when the action item is standalone (not linked to any project/milestone). Default true for backward compatibility.</summary>
    public bool IsStandalone { get; set; } = true;

    public ActionPriority Priority { get; set; }
    public ActionStatus Status { get; set; } = ActionStatus.ToDo;

    /// <summary>Planned start (optional). Shown as "Planned start" in the UI.</summary>
    public DateTime? StartDate { get; set; }

    /// <summary>Planned end (required). Shown as "Planned end" in the UI.</summary>
    public DateTime DueDate { get; set; }

    /// <summary>
    /// The day work actually started (WO-2026-11 A-1). Set automatically on the
    /// first move into In Progress; editable. Not subject to the planned-date
    /// freeze, the date-change workflow or the working-day rule.
    /// </summary>
    public DateTime? ActualStartDate { get; set; }

    /// <summary>
    /// The day the item was actually completed (WO-2026-11 A-1). Set
    /// automatically on the move into Done and cleared when the item leaves
    /// Done; editable while Done. Not subject to the planned-date freeze, the
    /// date-change workflow or the working-day rule.
    /// </summary>
    public DateTime? ActualEndDate { get; set; }

    /// <summary>
    /// The planned start when the item's project got its baseline (approval, or an
    /// operational submit) — WO-2026-11 P-4b (AM-6). Never changed by a later edit;
    /// cleared when the item moves to another project (D8). Standalone items have none.
    /// </summary>
    public DateTime? BaselineStartDate { get; set; }

    /// <summary>
    /// The planned end at the baseline (P-4b). Non-null = the item has a baseline; a
    /// project item without one in a baselined project was added after approval.
    /// </summary>
    public DateTime? BaselineDueDate { get; set; }

    private int _progress;

    /// <summary>Completion percentage. Must be between 0 and 100.</summary>
    public int Progress
    {
        get => _progress;
        set => _progress = value < 0 ? 0 : value > 100 ? 100 : value;
    }

    public bool IsEscalated { get; set; }

    /// <summary>
    /// Where the item came from (WO-2026-12 F-5); Manual for every item that existed before.
    /// Chosen on create, correctable by whoever may work on the item (<c>ActionItemSourceRules</c>).
    /// </summary>
    public ActionSource Source { get; set; } = ActionSource.Manual;

    /// <summary>A short reference to the source, e.g. "MoM 03-Nov" (F-5); at most 200 characters, trimmed.</summary>
    public string? SourceReference { get; set; }

    /// <summary>
    /// The day of the meeting or e-mail (F-5), stored as a calendar day at midnight. A recorded
    /// fact like the actual dates: not after today, outside the working-day rule.
    /// </summary>
    public DateTime? SourceDate { get; set; }

    /// <summary>The user who created this action item.</summary>
    public string? CreatedByUserId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }

    // Navigation properties
    public Workspace Workspace { get; set; } = null!;
    public Project? Project { get; set; }
    public Milestone? Milestone { get; set; }
    public ICollection<ActionItemAssignee> Assignees { get; set; } = new List<ActionItemAssignee>();
    public ICollection<ActionItemEscalation> Escalations { get; set; } = new List<ActionItemEscalation>();
    /// <summary>Action updates (WO-2026-11 A-3), including the ones on sub-items.</summary>
    public ICollection<ActionItemUpdate> Updates { get; set; } = new List<ActionItemUpdate>();
    public ICollection<ActionItemWorkflowRequest> WorkflowRequests { get; set; } = new List<ActionItemWorkflowRequest>();

    /// <summary>Sub-items (WO-2026-11 A-2). Never counted as action items.</summary>
    public ICollection<ActionItemSubItem> SubItems { get; set; } = new List<ActionItemSubItem>();

    /// <summary>Tags (WO-2026-11 A-5), all of this item's workspace. Loaded on their own, never included.</summary>
    public ICollection<ActionItemTag> Tags { get; set; } = new List<ActionItemTag>();

    /// <summary>
    /// Planned dates are locked once the action item has been created (Id != Guid.Empty).
    /// Changes require a workflow request. Actual dates are not locked.
    /// </summary>
    [NotMapped]
    public bool AreDatesLocked => Id != Guid.Empty;
}
