namespace ActionTracker.Application.Features.Documents;

/// <summary>
/// The owning-record types the documents service accepts (WO-2026-11 A-4).
/// Anything else is refused (400) — a document must always belong to a record
/// whose visibility can be checked.
/// </summary>
public static class DocumentEntityTypes
{
    public const string ActionItem        = "ActionItem";
    public const string ActionItemSubItem = "ActionItemSubItem";
    public const string ActionItemUpdate  = "ActionItemUpdate";
    public const string Project           = "Project";
    public const string Milestone         = "Milestone";
    public const string ProjectRisk       = "ProjectRisk";
    public const string KpiTarget         = "KpiTarget";
    public const string KpiActual         = "KpiActual";
    /// <summary>A project status update (2026-12-08; WO-2026-12 F-2).</summary>
    public const string ProjectStatusUpdate = "ProjectStatusUpdate";
    /// <summary>A project decision (2026-12-08; WO-2026-12 F-3).</summary>
    public const string ProjectDecision   = "ProjectDecision";
    /// <summary>The minutes file of a project meeting (WO-2026-14 MM-2) — written only by the meeting upload.</summary>
    public const string ProjectMeeting    = "ProjectMeeting";

    public static readonly IReadOnlyList<string> All = new[]
    {
        ActionItem, ActionItemSubItem, ActionItemUpdate, Project, Milestone, ProjectRisk, KpiTarget, KpiActual,
        ProjectStatusUpdate, ProjectDecision, ProjectMeeting,
    };

    /// <summary>The canonical spelling of a supported type (case-insensitive), or null.</summary>
    public static string? Normalize(string? entityType) =>
        All.FirstOrDefault(t => string.Equals(t, entityType?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Types that need <c>ActionItems.View</c> to read and <c>ActionItems.Edit</c> to write.</summary>
    public static bool IsActionItemType(string entityType) =>
        entityType is ActionItem or ActionItemSubItem or ActionItemUpdate;

    /// <summary>
    /// Types that need <c>Projects.View</c> to read and <c>Projects.Edit</c> to write — the policies of
    /// the status-update and decision routes themselves (2026-12-08).
    /// </summary>
    public static bool IsProjectRecordType(string entityType) =>
        entityType is ProjectStatusUpdate or ProjectDecision or ProjectMeeting;

    public static bool IsKpiType(string entityType) => entityType is KpiTarget or KpiActual;

    /// <summary>
    /// 2026-12-08: files on the project itself are read-only — earlier ones stay readable, new
    /// ones go to a status update or a decision. Refused with 400, like the action-item comments
    /// of WO-2026-11 A-3.
    /// </summary>
    public const string ProjectFilesClosedMessage =
        "Files can no longer be added to or removed from a project itself. " +
        "Earlier project files stay readable; attach new files to a status update or a decision of the project.";

    /// <summary>
    /// WO-2026-14 MM-2: a meeting's minutes file is the file that was read — it is stored by the
    /// meeting upload and cannot be added, replaced or removed here (400).
    /// </summary>
    public const string MeetingFileClosedMessage =
        "The minutes file of a meeting is kept as it was read and cannot be added, replaced or removed here. " +
        "To read another file, import it as a new meeting.";
}
