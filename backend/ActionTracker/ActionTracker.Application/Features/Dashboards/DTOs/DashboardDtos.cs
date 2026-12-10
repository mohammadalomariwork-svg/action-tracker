using System.Text.Json;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboards.DTOs;

// ═════════════════════════════════════════════════════════════════════════════
// Viewer (GET /api/dashboards/mine, /api/dashboards/{id}, /api/dashboards/{id}/data)
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>One dashboard assigned to the caller, with the closest way it reaches them.</summary>
public class MyDashboardDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public string? SystemKey { get; set; }
    public int SortOrder { get; set; }

    /// <summary>User, Group, Role or Everyone — the best-ranked assignment that names the caller.</summary>
    public DashboardTargetType AssignedVia { get; set; }
}

/// <summary>
/// A dashboard as the caller may see it: only the widgets shown to them. None = nothing on it is
/// for them; the client lists no tab for it and never opens it as the first one (WO-2026-11 D-3).
/// </summary>
public class DashboardViewDto : MyDashboardDto
{
    public List<DashboardViewWidgetDto> Widgets { get; set; } = new();

    /// <summary>
    /// WO-2026-12 F-8: the context settings; null (left out of the JSON) when every one is at its default, so a
    /// dashboard without them answers exactly as before.
    /// </summary>
    public DashboardContextSettingsDto? Context { get; set; }

    /// <summary>
    /// WO-2026-15 DB-3: true when <see cref="Widgets"/> are in the caller's own order (saved with
    /// <c>PUT /api/dashboards/{id}/my-layout</c>); null — left out of the JSON — in the standard order, so a dashboard
    /// nobody arranged answers exactly as before. Each widget's <c>sortOrder</c> stays the standard one.
    /// </summary>
    public bool? OwnOrder { get; set; }
}

/// <summary>
/// WO-2026-15 DB-3: <c>PUT /api/dashboards/{id}/my-layout</c> — the caller's widget ids in the order they want. An id
/// that is not a widget shown to them on this dashboard is ignored, never refused; the ones left out follow in the
/// standard order.
/// </summary>
public class DashboardMyLayoutDto
{
    public List<Guid>? WidgetIds { get; set; }
}

/// <summary>
/// WO-2026-12 F-8: a dashboard's context settings — the filter-bar controls it shows, the parameter it must be opened
/// with, the dashboards it drills to and the paper it prints on. On <c>GET /api/dashboards/…</c> the drill targets are
/// only dashboards the caller has (with at least one widget for them); any other is left out and the client falls back
/// (a department click filters the dashboard, a project click opens the project page).
/// </summary>
public class DashboardContextSettingsDto
{
    public DashboardFilterBarDto FilterBar { get; set; } = new();

    /// <summary>None, Department or Project: opened without it, the dashboard shows a picker instead of figures.</summary>
    public DashboardParameter Requires { get; set; }

    public DashboardDrillTargetsDto DrillTargets { get; set; } = new();

    /// <summary>A4 landscape (default) or A3 landscape.</summary>
    public DashboardPaperSize PaperSize { get; set; }

    /// <summary>The settings from the stored columns (a database projection calls it with the columns it read).</summary>
    public static DashboardContextSettingsDto From(
        bool departments, bool projectType, bool rag, bool period, DashboardParameter requires, DashboardPaperSize paperSize,
        Guid? departmentDashboardId, Guid? projectDashboardId, Guid? trackerDashboardId, Guid? roadmapDashboardId) => new()
    {
        FilterBar = new DashboardFilterBarDto { Departments = departments, ProjectType = projectType, Rag = rag, Period = period },
        Requires = requires,
        PaperSize = paperSize,
        DrillTargets = new DashboardDrillTargetsDto
        {
            Department = departmentDashboardId, Project = projectDashboardId, Tracker = trackerDashboardId, Roadmap = roadmapDashboardId,
        },
    };

    /// <summary>Every setting at its default (no control, no parameter, no target, A4): the view leaves the block out.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsDefault =>
        !FilterBar.Departments && !FilterBar.ProjectType && !FilterBar.Rag && !FilterBar.Period
        && Requires == DashboardParameter.None && PaperSize == DashboardPaperSize.A4Landscape
        && DrillTargets.Department is null && DrillTargets.Project is null
        && DrillTargets.Tracker is null && DrillTargets.Roadmap is null;

    /// <summary>The block a data request answers with: a filter-bar control shown or a parameter required.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool UsesContext =>
        FilterBar.Departments || FilterBar.ProjectType || FilterBar.Rag || FilterBar.Period
        || Requires != DashboardParameter.None;
}

/// <summary>
/// WO-2026-12 F-8: what a data request needs to answer with the context: the dashboard's settings and the scope the
/// dashboard covers for the caller without a chosen workspace (its own links only) — the tabs and the picker are
/// worked out on it, as a portfolio widget without links of its own works.
/// </summary>
public sealed record DashboardContextSetup(DashboardContextSettingsDto Settings, DashboardDataScope Covered);

/// <summary>Which filter-bar controls a dashboard shows (F-8).</summary>
public class DashboardFilterBarDto
{
    public bool Departments { get; set; }
    public bool ProjectType { get; set; }
    public bool Rag { get; set; }
    public bool Period { get; set; }
}

/// <summary>The dashboards a dashboard drills to (F-8); null = none (the fall-back applies).</summary>
public class DashboardDrillTargetsDto
{
    /// <summary>Opened with the department when a department is clicked.</summary>
    public Guid? Department { get; set; }

    /// <summary>Opened with the project when a project is clicked.</summary>
    public Guid? Project { get; set; }

    /// <summary>"Open tracker".</summary>
    public Guid? Tracker { get; set; }

    /// <summary>"Open roadmap".</summary>
    public Guid? Roadmap { get; set; }
}

public class DashboardViewWidgetDto
{
    public Guid Id { get; set; }
    public string WidgetKey { get; set; } = string.Empty;
    public WidgetCategory Category { get; set; }

    /// <summary>The override, else the catalogue's title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The override alone (WO-2026-11 D-3); null = the widget keeps the title it draws itself.</summary>
    public string? CustomTitle { get; set; }

    /// <summary>The widget measures the year of the data request (the strategy widgets).</summary>
    public bool TakesYear { get; set; }

    /// <summary>How its figures relate to a chosen workspace (WO-2026-15 DB-1): follows, partly (project figures only), none.</summary>
    public WidgetWorkspaceFilter WorkspaceFilter { get; set; }
    public int ColSpan { get; set; }
    public int SortOrder { get; set; }
    public JsonElement Settings { get; set; }
}

/// <summary>
/// The data a dashboard or widget may show to the caller (WO-2026-11 D-1, for D-2).
/// Never wider than the caller's own access: <see cref="WorkspaceIds"/> ⊆ what
/// <c>IWorkspaceAccessResolver</c> returns for them and <see cref="ProjectIds"/> ⊆ their
/// project-role projects.
/// </summary>
public sealed class DashboardDataScope
{
    /// <summary>
    /// Null = not narrowed: no workspace is linked and the resolver itself answered
    /// "unrestricted", so the caller's own scope applies exactly as today. Otherwise
    /// the workspaces (possibly none) whose data may be shown.
    /// </summary>
    public IReadOnlyList<Guid>? WorkspaceIds { get; init; }

    /// <summary>Projects the caller reaches only through a project role (lead PM, sponsor, project member), inside the scope.</summary>
    public IReadOnlyList<Guid> ProjectIds { get; init; } = Array.Empty<Guid>();

    /// <summary>
    /// True when the dashboard or the widget is limited to workspaces (WO-2026-11 D-2). False =
    /// no link: the widget shows exactly what the caller sees today, whatever
    /// <see cref="WorkspaceIds"/> holds (for a restricted caller it is their own list).
    /// </summary>
    public bool IsLinked { get; init; }

    public bool IsEmpty => WorkspaceIds is { Count: 0 } && ProjectIds.Count == 0;
}

/// <summary>
/// A widget shown to the caller, with what its data needs (WO-2026-11 D-2): key, stored
/// settings and the data scope worked out by the server.
/// </summary>
public sealed class ShownWidget
{
    public Guid Id { get; init; }
    public string WidgetKey { get; init; } = string.Empty;
    public string ConfigJson { get; init; } = "{}";

    /// <summary>What the widget's data covers in this request: <see cref="Covered"/>, narrowed to the chosen workspace if any.</summary>
    public DashboardDataScope Scope { get; init; } = new();

    /// <summary>What it covers when no workspace is chosen (WO-2026-11 D-3: the workspaces offered in the selector).</summary>
    public DashboardDataScope Covered { get; init; } = new();
}

/// <summary>A workspace the caller can narrow a dashboard to (WO-2026-11 D-3).</summary>
public sealed class DashboardWorkspaceOptionDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
}

// ═════════════════════════════════════════════════════════════════════════════
// Widget catalogue (GET /api/dashboards/widget-catalog)
// ═════════════════════════════════════════════════════════════════════════════

public class WidgetCatalogEntryDto
{
    public string Key { get; set; } = string.Empty;
    public WidgetCategory Category { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string RequiredPermission { get; set; } = string.Empty;
    public int DefaultColSpan { get; set; }
    public List<WidgetSettingDto> Settings { get; set; } = new();
}

/// <summary>
/// One setting of a catalogue entry. A whole-number setting (<c>integer</c>) reads exactly as before
/// WO-2026-12 F-6: <see cref="Min"/>, <see cref="Max"/> and a number <see cref="Default"/>, no options. The F-6
/// types leave out min / max: <c>boolean</c> — a true / false default; <c>choice</c> — <see cref="Options"/> and
/// one option value as default; <c>multiChoice</c> — <see cref="Options"/> and an array of option values.
/// </summary>
public class WidgetSettingDto
{
    public string Name { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public WidgetSettingType Type { get; set; }
    public int? Min { get; set; }
    public int? Max { get; set; }

    /// <summary>A number, true / false, an option value, or an array of option values — by <see cref="Type"/>.</summary>
    public object Default { get; set; } = 0;

    /// <summary>The fixed list of a choice setting; null (left out) for the other types.</summary>
    public List<WidgetSettingOptionDto>? Options { get; set; }

    public static WidgetSettingDto From(WidgetSettingDefinition s) => s.Type switch
    {
        WidgetSettingType.Integer => new() { Name = s.Name, Label = s.Label, Type = s.Type, Min = s.Min, Max = s.Max, Default = s.Default },
        WidgetSettingType.Boolean => new() { Name = s.Name, Label = s.Label, Type = s.Type, Default = s.DefaultBoolean },
        WidgetSettingType.Choice  => new()
        {
            Name = s.Name, Label = s.Label, Type = s.Type, Default = s.DefaultChoice!,
            Options = s.Options.Select(o => new WidgetSettingOptionDto { Value = o.Value, Label = o.Label }).ToList(),
        },
        _ => new()
        {
            Name = s.Name, Label = s.Label, Type = s.Type, Default = s.DefaultChoices.ToList(),
            Options = s.Options.Select(o => new WidgetSettingOptionDto { Value = o.Value, Label = o.Label }).ToList(),
        },
    };
}

/// <summary>One option of a choice setting (WO-2026-12 F-6): the stored value and the words shown.</summary>
public class WidgetSettingOptionDto
{
    public string Value { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}

// ═════════════════════════════════════════════════════════════════════════════
// Administration (/api/admin/dashboards)
// ═════════════════════════════════════════════════════════════════════════════

public class CreateDashboardDto
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Null = after the last dashboard.</summary>
    public int? SortOrder { get; set; }
}

public class UpdateDashboardDto
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int SortOrder { get; set; }
}

public class SetDashboardActiveDto
{
    public bool IsActive { get; set; }
}

public class CloneDashboardDto
{
    /// <summary>Null or empty = "Copy of …".</summary>
    public string? Name { get; set; }
}

public class AddDashboardWidgetDto
{
    public string WidgetKey { get; set; } = string.Empty;
    public string? Title { get; set; }

    /// <summary>Null = the catalogue's default width.</summary>
    public int? ColSpan { get; set; }
    public JsonElement? Settings { get; set; }
    public bool IsVisible { get; set; } = true;
}

public class UpdateDashboardWidgetDto
{
    public string? Title { get; set; }
    public int ColSpan { get; set; }
    public JsonElement? Settings { get; set; }
    public bool IsVisible { get; set; } = true;
}

public class ReorderDashboardWidgetsDto
{
    public List<Guid> WidgetIds { get; set; } = new();
}

public class DashboardTargetInputDto
{
    public DashboardTargetType TargetType { get; set; }
    public string TargetId { get; set; } = string.Empty;
}

/// <summary>The full list of assignments, or of a widget's audience (empty = everyone who sees the dashboard).</summary>
public class DashboardTargetsDto
{
    public List<DashboardTargetInputDto> Targets { get; set; } = new();
}

/// <summary>The workspaces the caller can see that the dashboard / widget should be limited to; links the caller cannot see are kept.</summary>
public class DashboardWorkspacesDto
{
    public List<Guid> WorkspaceIds { get; set; } = new();
}

public class DashboardSummaryDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public string? SystemKey { get; set; }
    public bool IsActive { get; set; }
    public bool IsDeleted { get; set; }
    public int SortOrder { get; set; }
    public int WidgetCount { get; set; }
    public int RoleCount { get; set; }
    public int UserCount { get; set; }
    public int GroupCount { get; set; }

    /// <summary>Assigned to everyone (WO-2026-11 D-3).</summary>
    public bool IsForEveryone { get; set; }

    /// <summary>Linked workspaces the caller can see.</summary>
    public int WorkspaceCount { get; set; }

    /// <summary>Linked workspaces the caller cannot see (private ones they are not part of) — counted, never named.</summary>
    public int HiddenWorkspaceCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class DashboardDetailDto : DashboardSummaryDto
{
    /// <summary>
    /// The stored definition's version (WO-2026-11 D-4): every write to the dashboard changes it. The
    /// builder sends it back with <c>PUT /{id}/definition</c>; a save against an older version is 409.
    /// </summary>
    public string Version { get; set; } = string.Empty;
    public string? CreatedByUserId { get; set; }
    public string? UpdatedByUserId { get; set; }
    public List<DashboardTargetViewDto> Assignments { get; set; } = new();
    public List<DashboardWorkspaceViewDto> Workspaces { get; set; } = new();
    public List<DashboardWidgetAdminDto> Widgets { get; set; } = new();

    /// <summary>
    /// WO-2026-12 F-6 (AM-1): the office workspace this dashboard is pinned to — its portfolio widgets work on
    /// it and viewers get no picker. Only when the caller can see it; null = not pinned or hidden.
    /// </summary>
    public Guid? OfficeWorkspaceId { get; set; }
    public string? OfficeWorkspaceTitle { get; set; }

    /// <summary>Pinned to a workspace the caller cannot see: it stays on save and is never named.</summary>
    public bool OfficeWorkspaceHidden { get; set; }

    /// <summary>WO-2026-12 F-8: the context settings as stored (drill targets by id, whatever their state now).</summary>
    public DashboardContextSettingsDto Context { get; set; } = new();
}

/// <summary>An assignment or audience row with the name of what it points at.</summary>
public class DashboardTargetViewDto
{
    public DashboardTargetType TargetType { get; set; }
    public string TargetId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }

    /// <summary>False = matches nobody now: the role no longer exists, the user is inactive or missing, the group is deleted.</summary>
    public bool IsAvailable { get; set; }
    public string? Note { get; set; }
}

public class DashboardWorkspaceViewDto
{
    public Guid WorkspaceId { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}

public class DashboardWidgetAdminDto
{
    public Guid Id { get; set; }
    public string WidgetKey { get; set; } = string.Empty;

    /// <summary>False = the key is no longer in the catalogue; the widget is shown to nobody.</summary>
    public bool InCatalog { get; set; }
    public WidgetCategory? Category { get; set; }
    public string? CatalogTitle { get; set; }
    public string? RequiredPermission { get; set; }
    public string? Title { get; set; }
    public int ColSpan { get; set; }
    public int SortOrder { get; set; }
    public bool IsVisible { get; set; }
    public JsonElement Settings { get; set; }
    public List<DashboardTargetViewDto> Audience { get; set; } = new();
    public List<DashboardWorkspaceViewDto> Workspaces { get; set; } = new();
    public int HiddenWorkspaceCount { get; set; }
}

// ═════════════════════════════════════════════════════════════════════════════
// The builder (WO-2026-11 D-4): one save, one preview
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>
/// A whole dashboard as the builder holds it: details, workspaces, assignments and the widgets in
/// their order. Lists are complete — a stored widget left out is removed — except that workspace
/// links the caller cannot see are kept (they are never sent and never named).
/// </summary>
public class DashboardDraftDto
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>The workspaces (of those the caller can see) the dashboard is limited to; empty = each viewer's own.</summary>
    public List<Guid> WorkspaceIds { get; set; } = new();

    /// <summary>Who gets the dashboard: roles, users, groups or everyone.</summary>
    public List<DashboardTargetInputDto> Assignments { get; set; } = new();

    /// <summary>The widgets in display order.</summary>
    public List<DashboardDefinitionWidgetDto> Widgets { get; set; } = new();

    /// <summary>
    /// WO-2026-12 F-6 (AM-1): pin the dashboard to this office workspace (one the caller can see). Null = keep
    /// what is stored; <see cref="ClearOfficeWorkspace"/> removes the pin. A change needs DashboardManagement.Edit.
    /// </summary>
    public Guid? OfficeWorkspaceId { get; set; }

    /// <summary>Remove the pin (with an <see cref="OfficeWorkspaceId"/> as well: 400).</summary>
    public bool ClearOfficeWorkspace { get; set; }

    /// <summary>
    /// WO-2026-12 F-8: the context settings, all of them; null = keep what is stored. A change needs
    /// DashboardManagement.Edit (a system dashboard: 409); a changed drill target must be a live dashboard (this one included).
    /// </summary>
    public DashboardContextSettingsDto? Context { get; set; }
}

/// <summary>One widget of a <see cref="DashboardDraftDto"/>.</summary>
public class DashboardDefinitionWidgetDto
{
    /// <summary>A stored widget of this dashboard; null = a new one.</summary>
    public Guid? Id { get; set; }
    public string WidgetKey { get; set; } = string.Empty;

    /// <summary>Null or empty = the catalogue's title.</summary>
    public string? Title { get; set; }
    public int ColSpan { get; set; }
    public JsonElement? Settings { get; set; }
    public bool IsVisible { get; set; } = true;

    /// <summary>Narrows the widget to some of the dashboard's workspaces (of those the caller can see).</summary>
    public List<Guid> WorkspaceIds { get; set; } = new();

    /// <summary>Who the widget is shown to; empty = everyone who sees the dashboard.</summary>
    public List<DashboardTargetInputDto> Audience { get; set; } = new();
}

/// <summary>
/// <c>PUT /api/admin/dashboards/{id}/definition</c>: the draft and the <see cref="DashboardDetailDto.Version"/>
/// it was built on. Saved in one transaction — all of it or nothing.
/// </summary>
public class SaveDashboardDefinitionDto : DashboardDraftDto
{
    public string Version { get; set; } = string.Empty;
}

/// <summary>
/// <c>POST /api/admin/dashboards/preview</c>: the draft, the stored dashboard it replaces (so its
/// links the caller cannot see still narrow, and so "preview as" shows it in place of the stored one)
/// and optionally the role or user to preview it as. Figures are always the caller's own.
/// </summary>
public class DashboardPreviewRequestDto : DashboardDraftDto
{
    public Guid? DashboardId { get; set; }

    /// <summary>A role (<c>AspNetRoles.Id</c>) or a user; null = every switched-on widget.</summary>
    public DashboardTargetInputDto? As { get; set; }
}

/// <summary>Why a widget of the draft is not drawn in the preview.</summary>
public enum DashboardPreviewHiddenReason
{
    /// <summary>Switched off: drawn for nobody.</summary>
    SwitchedOff  = 1,
    /// <summary>The key is no longer in the catalogue.</summary>
    NotInCatalog = 2,
    /// <summary>Its audience does not name the person previewed.</summary>
    Audience     = 3,
    /// <summary>The person previewed lacks its required permission.</summary>
    Permission   = 4,
    /// <summary>Not shown to the person previewed; the caller may not see why (their permissions).</summary>
    NotShown     = 5,
}

public class DashboardPreviewDto
{
    public int Year { get; set; }

    /// <summary>Who the layout is for; null = every switched-on widget.</summary>
    public DashboardTargetViewDto? As { get; set; }

    /// <summary>With <see cref="As"/>: whether the dashboard is one of their tabs; <see cref="NotShownReason"/> says why not.</summary>
    public bool? GetsThisDashboard { get; set; }
    public string? NotShownReason { get; set; }

    /// <summary>With <see cref="As"/>: the tabs they would get, in order — this draft in place of the stored dashboard.</summary>
    public List<DashboardPreviewTabDto> Tabs { get; set; } = new();

    /// <summary>One entry per widget of the draft, in its order.</summary>
    public List<DashboardPreviewWidgetDto> Widgets { get; set; } = new();

    /// <summary>The workspaces the caller can narrow the preview to (their own).</summary>
    public List<DashboardWorkspaceOptionDto> Workspaces { get; set; } = new();
}

public class DashboardPreviewTabDto
{
    /// <summary>Null for the draft of a dashboard that is not saved.</summary>
    public Guid? DashboardId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsSystem { get; set; }
    public string? SystemKey { get; set; }

    /// <summary>The draft being previewed.</summary>
    public bool IsThis { get; set; }
    public DashboardTargetType AssignedVia { get; set; }
    public int WidgetCount { get; set; }
}

public class DashboardPreviewWidgetDto
{
    /// <summary>Position in the draft (0-based).</summary>
    public int Index { get; set; }
    public Guid? WidgetId { get; set; }
    public string WidgetKey { get; set; } = string.Empty;
    public WidgetCategory? Category { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? CustomTitle { get; set; }
    public bool TakesYear { get; set; }

    /// <summary>As on the dashboard page (WO-2026-15 DB-1); null for a key that is not in the catalogue.</summary>
    public WidgetWorkspaceFilter? WorkspaceFilter { get; set; }
    public int ColSpan { get; set; }
    public JsonElement Settings { get; set; }

    /// <summary>Drawn in this preview: for the person previewed, or — without one — switched on and in the catalogue.</summary>
    public bool Shown { get; set; }
    public DashboardPreviewHiddenReason? HiddenReason { get; set; }

    /// <summary>With <see cref="DashboardPreviewHiddenReason.Permission"/>: the permission they lack.</summary>
    public string? RequiredPermission { get; set; }

    /// <summary>The caller's own figures are included (shown, and the caller holds the widget's permission).</summary>
    public bool DataShown { get; set; }
    public object? Data { get; set; }
    public string? Note { get; set; }
    public bool Failed { get; set; }
}

// ═════════════════════════════════════════════════════════════════════════════
// User groups (/api/admin/user-groups)
// ═════════════════════════════════════════════════════════════════════════════

public class CreateUserGroupDto
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public class UpdateUserGroupDto
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public class AddUserGroupMembersDto
{
    public List<string> UserIds { get; set; } = new();
}

public class UserGroupSummaryDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int MemberCount { get; set; }
    public int ActiveMemberCount { get; set; }

    /// <summary>Live dashboards whose assignments or widget audiences name the group.</summary>
    public int DashboardCount { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class UserGroupDetailDto : UserGroupSummaryDto
{
    public List<UserGroupMemberDto> Members { get; set; } = new();
}

public class UserGroupMemberDto
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public bool IsActive { get; set; }
    public DateTime AddedAt { get; set; }
}
