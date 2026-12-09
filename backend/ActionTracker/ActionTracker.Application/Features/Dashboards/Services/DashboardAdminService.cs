using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Helpers;
using ActionTracker.Application.Permissions.Services;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using DashboardEntity = ActionTracker.Domain.Entities.Dashboard;

namespace ActionTracker.Application.Features.Dashboards.Services;

/// <inheritdoc />
public sealed class DashboardAdminService : IDashboardAdminService
{
    public const int MaxWidgets = 50;
    public const int MaxTargets = 500;
    public const int MaxWorkspaceLinks = 200;

    private const string NotFound       = "Dashboard not found.";
    private const string WidgetNotFound = "Widget not found.";

    private readonly IAppDbContext _db;
    private readonly IWorkspaceAccessResolver _access;
    private readonly IEffectivePermissionService _permissions;
    private readonly IDashboardVersionLock _versionLock;

    public DashboardAdminService(
        IAppDbContext db, IWorkspaceAccessResolver access, IEffectivePermissionService permissions, IDashboardVersionLock versionLock)
    {
        _db          = db;
        _access      = access;
        _permissions = permissions;
        _versionLock = versionLock;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Reads
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<List<DashboardSummaryDto>> GetAllAsync(bool includeDeleted, string userId, CancellationToken ct = default)
    {
        var query = includeDeleted ? _db.Dashboards.IgnoreQueryFilters() : _db.Dashboards;   // Dashboards have no other filter
        var dashboards = await query.AsNoTracking()
            .OrderBy(d => d.SortOrder).ThenBy(d => d.NormalizedName)
            .ToListAsync(ct);
        var ids = dashboards.Select(d => d.Id).ToList();

        var widgetCounts = (await _db.DashboardWidgets.AsNoTracking()
                .Where(w => ids.Contains(w.DashboardId))
                .Select(w => w.DashboardId).ToListAsync(ct))
            .GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        var assignments = (await _db.DashboardAssignments.AsNoTracking()
                .Where(a => ids.Contains(a.DashboardId))
                .Select(a => new { a.DashboardId, a.TargetType }).ToListAsync(ct))
            .ToLookup(a => a.DashboardId, a => a.TargetType);
        var links = (await _db.DashboardWorkspaces.AsNoTracking()
                .Where(x => ids.Contains(x.DashboardId))
                .Select(x => new { x.DashboardId, x.WorkspaceId }).ToListAsync(ct))
            .ToLookup(x => x.DashboardId, x => x.WorkspaceId);

        var visible = await VisibleWorkspacesAsync(userId, links.SelectMany(l => l), ct);

        return dashboards.Select(d =>
        {
            var dto = new DashboardSummaryDto();
            FillSummary(dto, d);
            dto.WidgetCount          = widgetCounts.GetValueOrDefault(d.Id);
            dto.RoleCount            = assignments[d.Id].Count(t => t == DashboardTargetType.Role);
            dto.UserCount            = assignments[d.Id].Count(t => t == DashboardTargetType.User);
            dto.GroupCount           = assignments[d.Id].Count(t => t == DashboardTargetType.Group);
            dto.IsForEveryone        = assignments[d.Id].Contains(DashboardTargetType.Everyone);
            dto.WorkspaceCount       = links[d.Id].Count(visible.Contains);
            dto.HiddenWorkspaceCount = links[d.Id].Count(w => !visible.Contains(w));
            return dto;
        }).ToList();
    }

    public Task<DashboardDetailDto> GetAsync(Guid dashboardId, string userId, CancellationToken ct = default) =>
        DetailAsync(dashboardId, userId, ct);

    private async Task<DashboardDetailDto> DetailAsync(Guid dashboardId, string userId, CancellationToken ct)
    {
        var d = await _db.Dashboards.AsNoTracking().FirstOrDefaultAsync(x => x.Id == dashboardId, ct)
                ?? throw new KeyNotFoundException(NotFound);

        var assignments = await _db.DashboardAssignments.AsNoTracking()
            .Where(a => a.DashboardId == dashboardId)
            .Select(a => new { a.TargetType, a.TargetId })
            .ToListAsync(ct);
        var links = await _db.DashboardWorkspaces.AsNoTracking()
            .Where(x => x.DashboardId == dashboardId)
            .Select(x => x.WorkspaceId)
            .ToListAsync(ct);
        var widgets = await _db.DashboardWidgets.AsNoTracking()
            .Where(w => w.DashboardId == dashboardId)
            .OrderBy(w => w.SortOrder).ThenBy(w => w.Id)
            .ToListAsync(ct);
        var widgetIds = widgets.Select(w => w.Id).ToList();
        var audience = (await _db.DashboardWidgetAudiences.AsNoTracking()
                .Where(a => widgetIds.Contains(a.DashboardWidgetId))
                .Select(a => new { a.DashboardWidgetId, a.TargetType, a.TargetId })
                .ToListAsync(ct))
            .ToLookup(a => a.DashboardWidgetId, a => (a.TargetType, a.TargetId));
        var widgetLinks = (await _db.DashboardWidgetWorkspaces.AsNoTracking()
                .Where(x => widgetIds.Contains(x.DashboardWidgetId))
                .Select(x => new { x.DashboardWidgetId, x.WorkspaceId })
                .ToListAsync(ct))
            .ToLookup(x => x.DashboardWidgetId, x => x.WorkspaceId);

        var allTargets = assignments.Select(a => (a.TargetType, a.TargetId))
            .Concat(audience.SelectMany(g => g))
            .ToList();
        var names = await TargetNamesAsync(allTargets, ct);

        var allLinks = links.Concat(widgetLinks.SelectMany(g => g)).ToList();
        if (d.OfficeWorkspaceId is { } pinned) allLinks.Add(pinned);   // WO-2026-12 F-6
        var visible = await VisibleWorkspacesAsync(userId, allLinks, ct);
        var titles = await WorkspaceTitlesAsync(visible, ct);

        var dto = new DashboardDetailDto
        {
            Version         = DashboardVersion.Of(d.CreatedAt, d.UpdatedAt),
            CreatedByUserId = d.CreatedByUserId,
            UpdatedByUserId = d.UpdatedByUserId,
            Assignments = assignments
                .Select(a => names.View(a.TargetType, a.TargetId))
                .OrderBy(t => t.TargetType).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            Workspaces = WorkspaceViews(links, titles),
        };
        FillSummary(dto, d);
        dto.WidgetCount          = widgets.Count;
        dto.RoleCount            = assignments.Count(a => a.TargetType == DashboardTargetType.Role);
        dto.UserCount            = assignments.Count(a => a.TargetType == DashboardTargetType.User);
        dto.GroupCount           = assignments.Count(a => a.TargetType == DashboardTargetType.Group);
        dto.IsForEveryone        = assignments.Any(a => a.TargetType == DashboardTargetType.Everyone);
        dto.WorkspaceCount       = dto.Workspaces.Count;
        dto.HiddenWorkspaceCount = links.Count(w => !visible.Contains(w));
        if (d.OfficeWorkspaceId is { } office)   // WO-2026-12 F-6: named only when the caller can see it
        {
            var seen = titles.TryGetValue(office, out var t);
            dto.OfficeWorkspaceId     = seen ? office : null;
            dto.OfficeWorkspaceTitle  = seen ? t.Title : null;
            dto.OfficeWorkspaceHidden = !seen;
        }
        dto.Context = DashboardContextSettingsDto.From(   // WO-2026-12 F-8
            d.FilterDepartments, d.FilterProjectType, d.FilterRag, d.FilterPeriod, d.RequiredParameter, d.PrintPaperSize,
            d.DepartmentDashboardId, d.ProjectDashboardId, d.TrackerDashboardId, d.RoadmapDashboardId);
        dto.Widgets = widgets.Select(w =>
        {
            var definition = WidgetCatalog.Find(w.WidgetKey);
            var ownLinks = widgetLinks[w.Id].ToList();
            return new DashboardWidgetAdminDto
            {
                Id                 = w.Id,
                WidgetKey          = w.WidgetKey,
                InCatalog          = definition is not null,
                Category           = definition?.Category,
                CatalogTitle       = definition?.Title,
                RequiredPermission = definition?.RequiredPermission,
                Title              = w.Title,
                ColSpan            = w.ColSpan,
                SortOrder          = w.SortOrder,
                IsVisible          = w.IsVisible,
                Settings           = WidgetSettings.ToElement(w.ConfigJson),
                Audience = audience[w.Id]
                    .Select(a => names.View(a.TargetType, a.TargetId))
                    .OrderBy(t => t.TargetType).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                Workspaces           = WorkspaceViews(ownLinks, titles),
                HiddenWorkspaceCount = ownLinks.Count(l => !visible.Contains(l)),
            };
        }).ToList();
        return dto;
    }

    private static void FillSummary(DashboardSummaryDto dto, DashboardEntity d)
    {
        dto.Id          = d.Id;
        dto.Name        = d.Name;
        dto.Description = d.Description;
        dto.IsSystem    = d.IsSystem;
        dto.SystemKey   = d.SystemKey;
        dto.IsActive    = d.IsActive;
        dto.IsDeleted   = d.IsDeleted;
        dto.SortOrder   = d.SortOrder;
        dto.CreatedAt   = d.CreatedAt;
        dto.UpdatedAt   = d.UpdatedAt;
    }

    private static List<DashboardWorkspaceViewDto> WorkspaceViews(
        IEnumerable<Guid> links, IReadOnlyDictionary<Guid, (string Title, bool IsActive)> titles) =>
        links.Where(titles.ContainsKey)
            .Select(id => new DashboardWorkspaceViewDto { WorkspaceId = id, Title = titles[id].Title, IsActive = titles[id].IsActive })
            .OrderBy(w => w.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

    // ─────────────────────────────────────────────────────────────────────────
    // Dashboard writes
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<DashboardDetailDto> CreateAsync(CreateDashboardDto dto, string userId, CancellationToken ct = default)
    {
        var name = DashboardNameRules.CleanNameOrThrow(dto.Name, "dashboard");
        var description = DashboardNameRules.CleanDescriptionOrThrow(dto.Description, DashboardNameRules.MaxDashboardDescription, "dashboard");
        await EnsureNameFreeAsync(name, null, ct);

        var dashboard = new DashboardEntity
        {
            Id = Guid.NewGuid(),
            Name = name,
            NormalizedName = DashboardNameRules.Normalize(name),
            Description = description,
            IsActive = dto.IsActive,
            SortOrder = dto.SortOrder ?? await NextSortOrderAsync(ct),
            CreatedAt = DateTime.UtcNow,
            CreatedByUserId = userId,
        };
        _db.Dashboards.Add(dashboard);
        await SaveAsync(dashboard, ct);
        return await DetailAsync(dashboard.Id, userId, ct);
    }

    public async Task<DashboardDetailDto> UpdateAsync(Guid dashboardId, UpdateDashboardDto dto, string userId, CancellationToken ct = default)
    {
        var dashboard = await LoadAsync(dashboardId, ct);
        EnsureNotSystem(dashboard, "its name, description and order cannot be changed");

        var name = DashboardNameRules.CleanNameOrThrow(dto.Name, "dashboard");
        var description = DashboardNameRules.CleanDescriptionOrThrow(dto.Description, DashboardNameRules.MaxDashboardDescription, "dashboard");
        await EnsureNameFreeAsync(name, dashboardId, ct);

        dashboard.Name = name;
        dashboard.NormalizedName = DashboardNameRules.Normalize(name);
        dashboard.Description = description;
        dashboard.SortOrder = dto.SortOrder;
        Touch(dashboard, userId);
        await SaveAsync(dashboard, ct);
        return await DetailAsync(dashboardId, userId, ct);
    }

    public async Task<DashboardDetailDto> SetActiveAsync(Guid dashboardId, SetDashboardActiveDto dto, string userId, CancellationToken ct = default)
    {
        var dashboard = await LoadAsync(dashboardId, ct);
        EnsureNotSystem(dashboard, "it cannot be switched on or off");

        if (dashboard.IsActive != dto.IsActive)
        {
            dashboard.IsActive = dto.IsActive;
            Touch(dashboard, userId);
            await _db.SaveChangesAsync(ct);
        }
        return await DetailAsync(dashboardId, userId, ct);
    }

    public async Task DeleteAsync(Guid dashboardId, string userId, CancellationToken ct = default)
    {
        var dashboard = await LoadAsync(dashboardId, ct);
        EnsureNotSystem(dashboard, "it cannot be deleted");

        dashboard.IsDeleted = true;
        Touch(dashboard, userId);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<DashboardDetailDto> RestoreAsync(Guid dashboardId, string userId, CancellationToken ct = default)
    {
        var dashboard = await _db.Dashboards.IgnoreQueryFilters()
                            .FirstOrDefaultAsync(d => d.Id == dashboardId && d.IsDeleted, ct)
                        ?? throw new KeyNotFoundException("Deleted dashboard not found.");

        if (await _db.Dashboards.AnyAsync(d => d.NormalizedName == dashboard.NormalizedName && d.Id != dashboardId, ct))
            throw new DashboardConflictException(
                $"A dashboard named \"{dashboard.Name}\" already exists. Rename that one before restoring this one.");

        dashboard.IsDeleted = false;
        Touch(dashboard, userId);
        await SaveAsync(dashboard, ct);
        return await DetailAsync(dashboardId, userId, ct);
    }

    public async Task<DashboardDetailDto> CloneAsync(Guid dashboardId, CloneDashboardDto dto, string userId, CancellationToken ct = default)
    {
        var source = await _db.Dashboards.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dashboardId, ct)
                     ?? throw new KeyNotFoundException(NotFound);

        string name;
        if (string.IsNullOrWhiteSpace(dto.Name))
        {
            name = await FreeCopyNameAsync(source.Name, ct);
        }
        else
        {
            name = DashboardNameRules.CleanNameOrThrow(dto.Name, "dashboard");
            await EnsureNameFreeAsync(name, null, ct);
        }

        var now = DateTime.UtcNow;
        var cloneId = Guid.NewGuid();
        Guid? Target(Guid? target) => target == source.Id ? cloneId : target;   // F-8: a drill to itself stays one
        var clone = new DashboardEntity
        {
            Id = cloneId,
            Name = name,
            NormalizedName = DashboardNameRules.Normalize(name),
            Description = source.Description,
            IsSystem = false,
            SystemKey = null,
            IsActive = true,
            SortOrder = await NextSortOrderAsync(ct),
            // WO-2026-12 F-6: the pin is copied like the links, also one this administrator cannot see.
            OfficeWorkspaceId = source.OfficeWorkspaceId,
            // WO-2026-12 F-8: the context settings are copied.
            FilterDepartments = source.FilterDepartments,
            FilterProjectType = source.FilterProjectType,
            FilterRag = source.FilterRag,
            FilterPeriod = source.FilterPeriod,
            RequiredParameter = source.RequiredParameter,
            PrintPaperSize = source.PrintPaperSize,
            DepartmentDashboardId = Target(source.DepartmentDashboardId),
            ProjectDashboardId = Target(source.ProjectDashboardId),
            TrackerDashboardId = Target(source.TrackerDashboardId),
            RoadmapDashboardId = Target(source.RoadmapDashboardId),
            CreatedAt = now,
            CreatedByUserId = userId,
        };
        _db.Dashboards.Add(clone);

        // Every workspace link is copied, also the ones this administrator cannot see:
        // dropping a link would make the clone show more than the original.
        var dashboardLinks = await _db.DashboardWorkspaces.AsNoTracking()
            .Where(x => x.DashboardId == dashboardId).Select(x => x.WorkspaceId).ToListAsync(ct);
        foreach (var workspaceId in dashboardLinks)
            _db.DashboardWorkspaces.Add(new DashboardWorkspace { DashboardId = clone.Id, WorkspaceId = workspaceId, AddedAt = now, AddedByUserId = userId });

        var widgets = await _db.DashboardWidgets.AsNoTracking()
            .Where(w => w.DashboardId == dashboardId).OrderBy(w => w.SortOrder).ToListAsync(ct);
        var widgetIds = widgets.Select(w => w.Id).ToList();
        var audience = (await _db.DashboardWidgetAudiences.AsNoTracking()
            .Where(a => widgetIds.Contains(a.DashboardWidgetId)).ToListAsync(ct)).ToLookup(a => a.DashboardWidgetId);
        var widgetLinks = (await _db.DashboardWidgetWorkspaces.AsNoTracking()
            .Where(x => widgetIds.Contains(x.DashboardWidgetId)).ToListAsync(ct)).ToLookup(x => x.DashboardWidgetId);

        foreach (var w in widgets)
        {
            var copy = new DashboardWidget
            {
                Id = Guid.NewGuid(), DashboardId = clone.Id, WidgetKey = w.WidgetKey, Title = w.Title,
                SortOrder = w.SortOrder, ColSpan = w.ColSpan, ConfigJson = w.ConfigJson, IsVisible = w.IsVisible,
                CreatedAt = now, CreatedByUserId = userId,
            };
            _db.DashboardWidgets.Add(copy);
            foreach (var a in audience[w.Id])
                _db.DashboardWidgetAudiences.Add(new DashboardWidgetAudience
                {
                    Id = Guid.NewGuid(), DashboardWidgetId = copy.Id, TargetType = a.TargetType, TargetId = a.TargetId,
                    CreatedAt = now, CreatedByUserId = userId,
                });
            foreach (var l in widgetLinks[w.Id])
                _db.DashboardWidgetWorkspaces.Add(new DashboardWidgetWorkspace
                {
                    DashboardWidgetId = copy.Id, WorkspaceId = l.WorkspaceId, AddedAt = now, AddedByUserId = userId,
                });
        }
        // Assignments are not copied: nobody sees the clone until it is assigned.

        await SaveAsync(clone, ct);
        return await DetailAsync(clone.Id, userId, ct);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Widgets
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<DashboardDetailDto> AddWidgetAsync(Guid dashboardId, AddDashboardWidgetDto dto, string userId, CancellationToken ct = default)
    {
        var dashboard = await LoadAsync(dashboardId, ct);
        EnsureNotSystem(dashboard, "its widgets cannot be changed");

        var definition = WidgetCatalog.Find(dto.WidgetKey?.Trim())
                         ?? throw new ArgumentException($"\"{dto.WidgetKey}\" is not a widget of the catalogue.");
        var colSpan = dto.ColSpan ?? definition.DefaultColSpan;
        EnsureColSpan(colSpan);
        var title = DashboardNameRules.CleanTitleOrThrow(dto.Title);
        var config = WidgetSettings.Normalize(definition, dto.Settings);

        var sortOrders = await _db.DashboardWidgets.Where(w => w.DashboardId == dashboardId).Select(w => w.SortOrder).ToListAsync(ct);
        if (sortOrders.Count >= MaxWidgets)
            throw new ArgumentException($"A dashboard can hold at most {MaxWidgets} widgets.");

        _db.DashboardWidgets.Add(new DashboardWidget
        {
            Id = Guid.NewGuid(), DashboardId = dashboardId, WidgetKey = definition.Key, Title = title,
            SortOrder = sortOrders.Count == 0 ? 1 : sortOrders.Max() + 1,
            ColSpan = colSpan, ConfigJson = config, IsVisible = dto.IsVisible,
            CreatedAt = DateTime.UtcNow, CreatedByUserId = userId,
        });
        Touch(dashboard, userId);
        await _db.SaveChangesAsync(ct);
        return await DetailAsync(dashboardId, userId, ct);
    }

    public async Task<DashboardDetailDto> UpdateWidgetAsync(Guid dashboardId, Guid widgetId, UpdateDashboardWidgetDto dto, string userId, CancellationToken ct = default)
    {
        var dashboard = await LoadAsync(dashboardId, ct);
        EnsureNotSystem(dashboard, "its widgets cannot be changed");
        var widget = await LoadWidgetAsync(dashboardId, widgetId, ct);

        var definition = WidgetCatalog.Find(widget.WidgetKey)
                         ?? throw new ArgumentException($"\"{widget.WidgetKey}\" is no longer in the widget catalogue; remove the widget.");
        EnsureColSpan(dto.ColSpan);

        widget.Title = DashboardNameRules.CleanTitleOrThrow(dto.Title);
        widget.ColSpan = dto.ColSpan;
        widget.ConfigJson = WidgetSettings.Normalize(definition, dto.Settings);
        widget.IsVisible = dto.IsVisible;
        widget.UpdatedAt = DateTime.UtcNow;
        widget.UpdatedByUserId = userId;
        Touch(dashboard, userId);
        await _db.SaveChangesAsync(ct);
        return await DetailAsync(dashboardId, userId, ct);
    }

    public async Task<DashboardDetailDto> DeleteWidgetAsync(Guid dashboardId, Guid widgetId, string userId, CancellationToken ct = default)
    {
        var dashboard = await LoadAsync(dashboardId, ct);
        EnsureNotSystem(dashboard, "its widgets cannot be changed");
        var widget = await LoadWidgetAsync(dashboardId, widgetId, ct);

        // The widget's audience and workspace rows go with it (cascade; removed here too for the InMemory provider).
        _db.DashboardWidgetAudiences.RemoveRange(
            await _db.DashboardWidgetAudiences.Where(a => a.DashboardWidgetId == widgetId).ToListAsync(ct));
        _db.DashboardWidgetWorkspaces.RemoveRange(
            await _db.DashboardWidgetWorkspaces.Where(x => x.DashboardWidgetId == widgetId).ToListAsync(ct));
        _db.DashboardWidgets.Remove(widget);

        var rest = await _db.DashboardWidgets
            .Where(w => w.DashboardId == dashboardId && w.Id != widgetId)
            .OrderBy(w => w.SortOrder).ThenBy(w => w.Id)
            .ToListAsync(ct);
        for (var i = 0; i < rest.Count; i++) rest[i].SortOrder = i + 1;

        Touch(dashboard, userId);
        await _db.SaveChangesAsync(ct);
        return await DetailAsync(dashboardId, userId, ct);
    }

    public async Task<DashboardDetailDto> ReorderWidgetsAsync(Guid dashboardId, ReorderDashboardWidgetsDto dto, string userId, CancellationToken ct = default)
    {
        var dashboard = await LoadAsync(dashboardId, ct);
        EnsureNotSystem(dashboard, "its widgets cannot be changed");

        var widgets = await _db.DashboardWidgets.Where(w => w.DashboardId == dashboardId).ToListAsync(ct);
        var requested = dto.WidgetIds ?? new List<Guid>();
        if (requested.Count != widgets.Count || requested.Distinct().Count() != requested.Count
            || !widgets.All(w => requested.Contains(w.Id)))
            throw new ArgumentException("The new order must list every widget of the dashboard exactly once.");

        var byId = widgets.ToDictionary(w => w.Id);
        for (var i = 0; i < requested.Count; i++) byId[requested[i]].SortOrder = i + 1;
        Touch(dashboard, userId);
        await _db.SaveChangesAsync(ct);
        return await DetailAsync(dashboardId, userId, ct);
    }

    public async Task<DashboardDetailDto> SetWidgetAudienceAsync(Guid dashboardId, Guid widgetId, DashboardTargetsDto dto, string userId, CancellationToken ct = default)
    {
        var dashboard = await LoadAsync(dashboardId, ct);
        EnsureNotSystem(dashboard, "its widgets' audiences cannot be changed");
        await LoadWidgetAsync(dashboardId, widgetId, ct);
        if (dto.Targets?.Any(t => t.TargetType == DashboardTargetType.Everyone) == true)
            throw new ArgumentException("Leave the audience empty to show a widget to everyone who sees the dashboard.");

        var current = await _db.DashboardWidgetAudiences.Where(a => a.DashboardWidgetId == widgetId).ToListAsync(ct);
        var targets = await ValidateTargetsAsync(dto.Targets, current.Select(a => (a.TargetType, a.TargetId)).ToList(), ct);

        var now = DateTime.UtcNow;
        _db.DashboardWidgetAudiences.RemoveRange(current.Where(a => !targets.Contains((a.TargetType, a.TargetId))));
        foreach (var (type, id) in targets.Where(t => !current.Any(a => a.TargetType == t.Type && a.TargetId == t.TargetId)))
            _db.DashboardWidgetAudiences.Add(new DashboardWidgetAudience
            {
                Id = Guid.NewGuid(), DashboardWidgetId = widgetId, TargetType = type, TargetId = id,
                CreatedAt = now, CreatedByUserId = userId,
            });
        Touch(dashboard, userId);
        await _db.SaveChangesAsync(ct);
        return await DetailAsync(dashboardId, userId, ct);
    }

    public async Task<DashboardDetailDto> SetWidgetWorkspacesAsync(Guid dashboardId, Guid widgetId, DashboardWorkspacesDto dto, string userId, CancellationToken ct = default)
    {
        var dashboard = await LoadAsync(dashboardId, ct);
        EnsureNotSystem(dashboard, "its widgets' workspaces cannot be changed");
        await LoadWidgetAsync(dashboardId, widgetId, ct);

        var dashboardLinks = await _db.DashboardWorkspaces.AsNoTracking()
            .Where(x => x.DashboardId == dashboardId).Select(x => x.WorkspaceId).ToListAsync(ct);
        var current = await _db.DashboardWidgetWorkspaces.Where(x => x.DashboardWidgetId == widgetId).ToListAsync(ct);
        var (add, remove) = await PlanLinksAsync(
            current.Select(x => x.WorkspaceId).ToList(), dto.WorkspaceIds, userId,
            dashboardLinks.Count > 0 ? dashboardLinks.ToHashSet() : null, ct);

        var now = DateTime.UtcNow;
        _db.DashboardWidgetWorkspaces.RemoveRange(current.Where(x => remove.Contains(x.WorkspaceId)));
        foreach (var workspaceId in add)
            _db.DashboardWidgetWorkspaces.Add(new DashboardWidgetWorkspace
            {
                DashboardWidgetId = widgetId, WorkspaceId = workspaceId, AddedAt = now, AddedByUserId = userId,
            });
        Touch(dashboard, userId);
        await _db.SaveChangesAsync(ct);
        return await DetailAsync(dashboardId, userId, ct);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Assignments and workspaces
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<DashboardDetailDto> SetAssignmentsAsync(Guid dashboardId, DashboardTargetsDto dto, string userId, CancellationToken ct = default)
    {
        // Allowed on a system dashboard too: assignments are the one thing that can change there.
        var dashboard = await LoadAsync(dashboardId, ct);

        var current = await _db.DashboardAssignments.Where(a => a.DashboardId == dashboardId).ToListAsync(ct);
        var targets = await ValidateTargetsAsync(dto.Targets, current.Select(a => (a.TargetType, a.TargetId)).ToList(), ct);

        var now = DateTime.UtcNow;
        _db.DashboardAssignments.RemoveRange(current.Where(a => !targets.Contains((a.TargetType, a.TargetId))));
        foreach (var (type, id) in targets.Where(t => !current.Any(a => a.TargetType == t.Type && a.TargetId == t.TargetId)))
            _db.DashboardAssignments.Add(new DashboardAssignment
            {
                Id = Guid.NewGuid(), DashboardId = dashboardId, TargetType = type, TargetId = id,
                CreatedAt = now, CreatedByUserId = userId,
            });
        Touch(dashboard, userId);
        await _db.SaveChangesAsync(ct);
        return await DetailAsync(dashboardId, userId, ct);
    }

    public async Task<DashboardDetailDto> SetWorkspacesAsync(Guid dashboardId, DashboardWorkspacesDto dto, string userId, CancellationToken ct = default)
    {
        var dashboard = await LoadAsync(dashboardId, ct);
        EnsureNotSystem(dashboard, "its workspaces cannot be changed");

        var current = await _db.DashboardWorkspaces.Where(x => x.DashboardId == dashboardId).ToListAsync(ct);
        var (add, remove) = await PlanLinksAsync(current.Select(x => x.WorkspaceId).ToList(), dto.WorkspaceIds, userId, null, ct);

        var now = DateTime.UtcNow;
        _db.DashboardWorkspaces.RemoveRange(current.Where(x => remove.Contains(x.WorkspaceId)));
        foreach (var workspaceId in add)
            _db.DashboardWorkspaces.Add(new DashboardWorkspace
            {
                DashboardId = dashboardId, WorkspaceId = workspaceId, AddedAt = now, AddedByUserId = userId,
            });
        Touch(dashboard, userId);
        await _db.SaveChangesAsync(ct);
        return await DetailAsync(dashboardId, userId, ct);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // The builder: the whole definition in one transaction (WO-2026-11 D-4)
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>One widget of a definition save, checked and ready to apply.</summary>
    private sealed class WidgetPlan
    {
        public DashboardWidget? Stored { get; init; }
        public string WidgetKey { get; init; } = string.Empty;
        public string? Title { get; init; }
        public int ColSpan { get; init; }
        public string ConfigJson { get; init; } = WidgetSettings.Empty;
        public bool IsVisible { get; init; }
        public List<Guid> AddLinks { get; init; } = new();
        public HashSet<Guid> RemoveLinks { get; init; } = new();
        public List<DashboardWidgetWorkspace> StoredLinks { get; init; } = new();
        public HashSet<(DashboardTargetType Type, string TargetId)> Audience { get; init; } = new();
        public List<DashboardWidgetAudience> StoredAudience { get; init; } = new();

        /// <summary>Title, width, settings or the visible flag differ from the stored widget (always true for a new one).</summary>
        public bool FieldsChanged { get; init; }
        public bool LinksChanged => AddLinks.Count > 0 || RemoveLinks.Count > 0;
        public bool AudienceChanged { get; init; }
    }

    public async Task<DashboardDetailDto> SaveDefinitionAsync(
        Guid dashboardId, SaveDashboardDefinitionDto dto, string userId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        // The same check the policies make (IEffectivePermissionService); a holder of neither action can save nothing.
        var canEdit   = await _permissions.HasPermissionAsync(userId, "DashboardManagement", "Edit");
        var canAssign = await _permissions.HasPermissionAsync(userId, "DashboardManagement", "Assign");
        if (!canEdit && !canAssign)
            throw new DashboardManagementForbiddenException(
                "Saving a dashboard needs the DashboardManagement.Edit or DashboardManagement.Assign permission.");

        var expected = DashboardVersion.Parse(dto.Version) ?? throw new ArgumentException(DashboardVersion.Missing);

        await using (var claim = await _versionLock.ClaimAsync(dashboardId, expected, userId, ct))
        {
            if (claim.Result == DashboardClaimResult.NotFound) throw new KeyNotFoundException(NotFound);
            if (claim.Result == DashboardClaimResult.Stale) throw new DashboardConflictException(DashboardVersion.Conflict);

            var dashboard = await LoadAsync(dashboardId, ct);

            // ── 1. Check everything; nothing is changed until every rule has passed ──────────
            var name = DashboardNameRules.CleanNameOrThrow(dto.Name, "dashboard");
            var description = DashboardNameRules.CleanDescriptionOrThrow(dto.Description, DashboardNameRules.MaxDashboardDescription, "dashboard");
            var nameChanged = !string.Equals(name, dashboard.Name, StringComparison.Ordinal);
            var detailsChanged = nameChanged
                || !string.Equals(description, dashboard.Description, StringComparison.Ordinal)
                || dto.SortOrder != dashboard.SortOrder;
            var activeChanged = dto.IsActive != dashboard.IsActive;
            if (nameChanged) await EnsureNameFreeAsync(name, dashboardId, ct);

            // Dashboard links: those the caller can see become the requested ones; hidden ones stay.
            var storedLinks = await _db.DashboardWorkspaces.Where(x => x.DashboardId == dashboardId).ToListAsync(ct);
            var (addLinks, removeLinks) = await PlanLinksAsync(
                storedLinks.Select(x => x.WorkspaceId).ToList(), dto.WorkspaceIds, userId, null, ct);
            var finalLinks = storedLinks.Select(x => x.WorkspaceId).Where(id => !removeLinks.Contains(id)).Concat(addLinks).ToHashSet();
            var linksChanged = addLinks.Count > 0 || removeLinks.Count > 0;

            // WO-2026-12 F-6: the office workspace pin.
            var office = await PlanOfficeWorkspaceAsync(dashboard.OfficeWorkspaceId, dto, userId, ct);
            var officeChanged = office != dashboard.OfficeWorkspaceId;

            // WO-2026-12 F-8: the context settings (null = keep).
            var context = await PlanContextAsync(dashboard, dto.Context, ct);
            var contextChanged = context is not null;

            // Assignments.
            var storedAssignments = await _db.DashboardAssignments.Where(a => a.DashboardId == dashboardId).ToListAsync(ct);
            var storedAssignmentKeys = storedAssignments.Select(a => (a.TargetType, a.TargetId)).ToList();
            var assignments = await ValidateTargetsAsync(dto.Assignments, storedAssignmentKeys, ct);
            var assignmentsChanged = !assignments.SetEquals(storedAssignmentKeys);

            // Widgets, in the requested order.
            var storedWidgets = await _db.DashboardWidgets.Where(w => w.DashboardId == dashboardId)
                .OrderBy(w => w.SortOrder).ThenBy(w => w.Id).ToListAsync(ct);
            var storedIds = storedWidgets.Select(w => w.Id).ToList();
            var storedAudience = (await _db.DashboardWidgetAudiences.Where(a => storedIds.Contains(a.DashboardWidgetId)).ToListAsync(ct))
                .ToLookup(a => a.DashboardWidgetId);
            var storedWidgetLinks = (await _db.DashboardWidgetWorkspaces.Where(x => storedIds.Contains(x.DashboardWidgetId)).ToListAsync(ct))
                .ToLookup(x => x.DashboardWidgetId);

            var requested = dto.Widgets ?? new List<DashboardDefinitionWidgetDto>();
            if (requested.Count > MaxWidgets)
                throw new ArgumentException($"A dashboard can hold at most {MaxWidgets} widgets.");

            var byId = storedWidgets.ToDictionary(w => w.Id);
            var kept = new HashSet<Guid>();
            var plans = new List<WidgetPlan>();
            for (var i = 0; i < requested.Count; i++)
            {
                var w = requested[i] ?? throw new ArgumentException($"Widget {i + 1} is empty.");
                DashboardWidget? stored = null;
                if (w.Id is { } id)
                {
                    if (!byId.TryGetValue(id, out stored))
                        throw new ArgumentException($"Widget {i + 1} is not on this dashboard (any more). Reload the dashboard.");
                    if (!kept.Add(id))
                        throw new ArgumentException($"Widget {i + 1} appears more than once.");
                }
                var key = stored?.WidgetKey ?? w.WidgetKey?.Trim() ?? string.Empty;
                var definition = WidgetCatalog.Find(key);
                try
                {
                    plans.Add(await PlanWidgetAsync(w, stored, definition, key, finalLinks,
                        stored is null ? new List<DashboardWidgetAudience>() : storedAudience[stored.Id].ToList(),
                        stored is null ? new List<DashboardWidgetWorkspace>() : storedWidgetLinks[stored.Id].ToList(),
                        userId, ct));
                }
                catch (ArgumentException ex)
                {
                    throw new ArgumentException($"Widget {i + 1} (\"{definition?.Title ?? key}\"): {ex.Message}");
                }
            }
            var removed = storedWidgets.Where(w => !kept.Contains(w.Id)).ToList();
            var keptOrder = plans.Where(p => p.Stored is not null).Select(p => p.Stored!.Id).ToList();
            var layoutChanged = removed.Count > 0
                || plans.Any(p => p.Stored is null || p.FieldsChanged || p.LinksChanged)
                || !keptOrder.SequenceEqual(storedWidgets.Where(w => kept.Contains(w.Id)).Select(w => w.Id));
            var audienceChanged = plans.Any(p => p.AudienceChanged);

            // ── 2. What the changes need ───────────────────────────────────────────────
            var needsEdit   = detailsChanged || activeChanged || linksChanged || layoutChanged || officeChanged || contextChanged;
            var needsAssign = assignmentsChanged || audienceChanged;
            // Nothing changed: the claim is disposed without a commit, so nothing is written, not even the stamp.
            if (needsEdit || needsAssign)
            {
                if (needsEdit && !canEdit)
                    throw new DashboardManagementForbiddenException(
                        "Changing a dashboard's details, layout, widget settings, workspaces, office workspace or filter and print settings needs the DashboardManagement.Edit permission.");
                if (needsAssign && !canAssign)
                    throw new DashboardManagementForbiddenException(
                        "Changing who a dashboard or a widget is shown to needs the DashboardManagement.Assign permission.");
                if (dashboard.IsSystem && (needsEdit || audienceChanged))
                    throw DashboardConflictException.SystemLocked(dashboard.Name, "its details, widgets and workspaces cannot be changed");

                // ── 3. Apply and save, in the claim's transaction ──────────────────────────
                var now = DateTime.UtcNow;
                dashboard.Name = name;
                dashboard.NormalizedName = DashboardNameRules.Normalize(name);
                dashboard.Description = description;
                dashboard.SortOrder = dto.SortOrder;
                dashboard.IsActive = dto.IsActive;
                dashboard.OfficeWorkspaceId = office;
                if (context is not null) ApplyContext(dashboard, context);

                _db.DashboardWorkspaces.RemoveRange(storedLinks.Where(x => removeLinks.Contains(x.WorkspaceId)));
                foreach (var workspaceId in addLinks)
                    _db.DashboardWorkspaces.Add(new DashboardWorkspace { DashboardId = dashboardId, WorkspaceId = workspaceId, AddedAt = now, AddedByUserId = userId });

                _db.DashboardAssignments.RemoveRange(storedAssignments.Where(a => !assignments.Contains((a.TargetType, a.TargetId))));
                foreach (var (type, id) in assignments.Where(t => !storedAssignmentKeys.Contains(t)))
                    _db.DashboardAssignments.Add(new DashboardAssignment
                    {
                        Id = Guid.NewGuid(), DashboardId = dashboardId, TargetType = type, TargetId = id, CreatedAt = now, CreatedByUserId = userId,
                    });

                foreach (var widget in removed)
                {
                    _db.DashboardWidgetAudiences.RemoveRange(storedAudience[widget.Id]);
                    _db.DashboardWidgetWorkspaces.RemoveRange(storedWidgetLinks[widget.Id]);
                    _db.DashboardWidgets.Remove(widget);
                }

                for (var i = 0; i < plans.Count; i++)
                {
                    var plan = plans[i];
                    var widget = plan.Stored;
                    if (widget is null)
                    {
                        widget = new DashboardWidget
                        {
                            Id = Guid.NewGuid(), DashboardId = dashboardId, WidgetKey = plan.WidgetKey, CreatedAt = now, CreatedByUserId = userId,
                        };
                        _db.DashboardWidgets.Add(widget);
                    }
                    else if (plan.FieldsChanged || plan.LinksChanged || plan.AudienceChanged)
                    {
                        widget.UpdatedAt = now;
                        widget.UpdatedByUserId = userId;
                    }
                    widget.Title = plan.Title;
                    widget.ColSpan = plan.ColSpan;
                    widget.ConfigJson = plan.ConfigJson;
                    widget.IsVisible = plan.IsVisible;
                    widget.SortOrder = i + 1;

                    _db.DashboardWidgetWorkspaces.RemoveRange(plan.StoredLinks.Where(x => plan.RemoveLinks.Contains(x.WorkspaceId)));
                    foreach (var workspaceId in plan.AddLinks)
                        _db.DashboardWidgetWorkspaces.Add(new DashboardWidgetWorkspace
                        {
                            DashboardWidgetId = widget.Id, WorkspaceId = workspaceId, AddedAt = now, AddedByUserId = userId,
                        });

                    var storedKeys = plan.StoredAudience.Select(a => (a.TargetType, a.TargetId)).ToList();
                    _db.DashboardWidgetAudiences.RemoveRange(plan.StoredAudience.Where(a => !plan.Audience.Contains((a.TargetType, a.TargetId))));
                    foreach (var (type, id) in plan.Audience.Where(t => !storedKeys.Contains(t)))
                        _db.DashboardWidgetAudiences.Add(new DashboardWidgetAudience
                        {
                            Id = Guid.NewGuid(), DashboardWidgetId = widget.Id, TargetType = type, TargetId = id, CreatedAt = now, CreatedByUserId = userId,
                        });
                }

                Touch(dashboard, userId);
                await SaveAsync(dashboard, ct);
                await claim.CommitAsync(ct);
            }
        }
        return await DetailAsync(dashboardId, userId, ct);
    }

    /// <summary>
    /// One widget of a definition save, checked with the rules of the widget routes: a catalogue key, a span of
    /// 1–3, settings valid for the key, a title of at most 100 characters, links within the dashboard's (new ones
    /// only, as <c>PUT …/widgets/{id}/workspaces</c>), an audience of existing roles, active users and live groups
    /// (never "everyone"). A widget whose key left the catalogue can only stay as it is or be removed.
    /// </summary>
    private async Task<WidgetPlan> PlanWidgetAsync(
        DashboardDefinitionWidgetDto w, DashboardWidget? stored, WidgetDefinition? definition, string key, HashSet<Guid> finalDashboardLinks,
        List<DashboardWidgetAudience> currentAudience, List<DashboardWidgetWorkspace> currentLinks, string userId, CancellationToken ct)
    {
        if (stored is not null && !string.Equals(w.WidgetKey?.Trim(), stored.WidgetKey, StringComparison.Ordinal))
            throw new ArgumentException("a widget's kind cannot change; remove it and add another.");

        string? title;
        int colSpan;
        string config;
        if (definition is null)
        {
            if (stored is null)
                throw new ArgumentException($"\"{key}\" is not a widget of the catalogue.");
            title = DashboardNameRules.CleanTitleOrThrow(w.Title);
            if (!string.Equals(title, stored.Title, StringComparison.Ordinal) || w.ColSpan != stored.ColSpan || w.IsVisible != stored.IsVisible)
                throw new ArgumentException("it is no longer in the widget catalogue; it can only be removed.");
            colSpan = stored.ColSpan;
            config = stored.ConfigJson;
        }
        else
        {
            EnsureColSpan(w.ColSpan);
            title = DashboardNameRules.CleanTitleOrThrow(w.Title);
            colSpan = w.ColSpan;
            config = WidgetSettings.Normalize(definition, w.Settings);
        }

        var (addLinks, removeLinks) = await PlanLinksAsync(
            currentLinks.Select(x => x.WorkspaceId).ToList(), w.WorkspaceIds, userId,
            finalDashboardLinks.Count > 0 ? finalDashboardLinks : null, ct);

        if (w.Audience?.Any(t => t.TargetType == DashboardTargetType.Everyone) == true)
            throw new ArgumentException("leave the audience empty to show a widget to everyone who sees the dashboard.");
        var currentKeys = currentAudience.Select(a => (a.TargetType, a.TargetId)).ToList();
        var audience = await ValidateTargetsAsync(w.Audience, currentKeys, ct);

        var fieldsChanged = stored is null
            || !string.Equals(title, stored.Title, StringComparison.Ordinal)
            || colSpan != stored.ColSpan
            || w.IsVisible != stored.IsVisible
            || !string.Equals(config, StoredConfig(definition, stored.ConfigJson), StringComparison.Ordinal);

        return new WidgetPlan
        {
            Stored = stored, WidgetKey = definition?.Key ?? key, Title = title, ColSpan = colSpan, ConfigJson = config,
            IsVisible = definition is null ? stored!.IsVisible : w.IsVisible,
            AddLinks = addLinks, RemoveLinks = removeLinks, StoredLinks = currentLinks,
            Audience = audience, StoredAudience = currentAudience,
            FieldsChanged = fieldsChanged,
            AudienceChanged = !audience.SetEquals(currentKeys),
        };
    }

    /// <summary>A stored widget's settings in the form <see cref="WidgetSettings.Normalize"/> writes (so an unchanged widget compares equal).</summary>
    private static string StoredConfig(WidgetDefinition? definition, string stored)
    {
        if (definition is null) return stored;
        try { return WidgetSettings.Normalize(definition, WidgetSettings.ToElement(stored)); }
        catch (ArgumentException) { return stored; }
    }

    /// <summary>
    /// WO-2026-12 F-8: the context settings after the save — null when the draft leaves them out or sends what is stored
    /// (nothing to change). 400 for a value that is not one, or a changed drill target that is not a live dashboard (the
    /// dashboard itself may be one). A target left as stored is kept, whatever its state now.
    /// </summary>
    private async Task<DashboardContextSettingsDto?> PlanContextAsync(
        DashboardEntity dashboard, DashboardContextSettingsDto? wanted, CancellationToken ct)
    {
        if (wanted is null) return null;
        if (wanted.FilterBar is null || wanted.DrillTargets is null)
            throw new ArgumentException("Send the filter bar and the drill targets with the context settings.");
        if (!Enum.IsDefined(wanted.Requires))
            throw new ArgumentException("A dashboard is opened with no parameter, a department or a project.");
        if (!Enum.IsDefined(wanted.PaperSize))
            throw new ArgumentException("A dashboard prints on A4 or A3 landscape.");

        var stored = new (Guid? Stored, Guid? Wanted, string What)[]
        {
            (dashboard.DepartmentDashboardId, wanted.DrillTargets.Department, "department"),
            (dashboard.ProjectDashboardId,    wanted.DrillTargets.Project,    "project"),
            (dashboard.TrackerDashboardId,    wanted.DrillTargets.Tracker,    "tracker"),
            (dashboard.RoadmapDashboardId,    wanted.DrillTargets.Roadmap,    "roadmap"),
        };
        if (stored.Any(t => t.Wanted == Guid.Empty))
            throw new ArgumentException("A drill target's dashboard id is empty.");
        var changedTargets = stored.Where(t => t.Wanted != t.Stored && t.Wanted is not null && t.Wanted != dashboard.Id).ToList();
        if (changedTargets.Count > 0)
        {
            var ids = changedTargets.Select(t => t.Wanted!.Value).Distinct().ToList();
            var live = await _db.Dashboards.AsNoTracking()   // query filter: not deleted
                .Where(d => ids.Contains(d.Id)).Select(d => d.Id).ToListAsync(ct);
            var dead = changedTargets.FirstOrDefault(t => !live.Contains(t.Wanted!.Value));
            if (dead.What is not null)
                throw new ArgumentException($"The {dead.What} drill target is not a dashboard (any more).");
        }

        var current = DashboardContextSettingsDto.From(
            dashboard.FilterDepartments, dashboard.FilterProjectType, dashboard.FilterRag, dashboard.FilterPeriod,
            dashboard.RequiredParameter, dashboard.PrintPaperSize, dashboard.DepartmentDashboardId, dashboard.ProjectDashboardId,
            dashboard.TrackerDashboardId, dashboard.RoadmapDashboardId);
        return SameContext(current, wanted) ? null : wanted;
    }

    private static bool SameContext(DashboardContextSettingsDto a, DashboardContextSettingsDto b) =>
        a.FilterBar.Departments == b.FilterBar.Departments && a.FilterBar.ProjectType == b.FilterBar.ProjectType
        && a.FilterBar.Rag == b.FilterBar.Rag && a.FilterBar.Period == b.FilterBar.Period
        && a.Requires == b.Requires && a.PaperSize == b.PaperSize
        && a.DrillTargets.Department == b.DrillTargets.Department && a.DrillTargets.Project == b.DrillTargets.Project
        && a.DrillTargets.Tracker == b.DrillTargets.Tracker && a.DrillTargets.Roadmap == b.DrillTargets.Roadmap;

    private static void ApplyContext(DashboardEntity dashboard, DashboardContextSettingsDto context)
    {
        dashboard.FilterDepartments     = context.FilterBar.Departments;
        dashboard.FilterProjectType     = context.FilterBar.ProjectType;
        dashboard.FilterRag             = context.FilterBar.Rag;
        dashboard.FilterPeriod          = context.FilterBar.Period;
        dashboard.RequiredParameter     = context.Requires;
        dashboard.PrintPaperSize        = context.PaperSize;
        dashboard.DepartmentDashboardId = context.DrillTargets.Department;
        dashboard.ProjectDashboardId    = context.DrillTargets.Project;
        dashboard.TrackerDashboardId    = context.DrillTargets.Tracker;
        dashboard.RoadmapDashboardId    = context.DrillTargets.Roadmap;
    }

    /// <summary>
    /// WO-2026-12 F-6 (R8): the office workspace after the save. Missing keeps the stored one, <c>clearOfficeWorkspace</c>
    /// removes it; a new one must be a live, active workspace the caller can see (400). A stored one the caller cannot
    /// see is never named and cannot be changed or cleared by them (400) — re-sending nothing keeps it.
    /// </summary>
    private async Task<Guid?> PlanOfficeWorkspaceAsync(Guid? stored, DashboardDraftDto dto, string userId, CancellationToken ct)
    {
        if (dto.ClearOfficeWorkspace && dto.OfficeWorkspaceId is not null)
            throw new ArgumentException("Choose an office workspace or clear it, not both.");
        if (dto.OfficeWorkspaceId == Guid.Empty)
            throw new ArgumentException("The office workspace id is empty.");

        var wanted = dto.ClearOfficeWorkspace ? null : dto.OfficeWorkspaceId ?? stored;
        if (wanted == stored) return stored;

        var check = new List<Guid>();
        if (stored is { } s) check.Add(s);
        if (wanted is { } w) check.Add(w);
        var visible = await VisibleWorkspacesAsync(userId, check, ct);
        if (stored is { } current && !visible.Contains(current))
            throw new ArgumentException(
                "This dashboard's office workspace is one you cannot see, so you cannot change it. Leave it out of the save to keep it.");
        if (wanted is { } id)
        {
            if (!visible.Contains(id))
                throw new ArgumentException("The office workspace does not exist or you cannot see it.");
            var active = await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.Id == id).Select(x => x.IsActive).FirstOrDefaultAsync(ct);
            if (!active)
                throw new ArgumentException("An archived workspace cannot be the office workspace.");
        }
        return wanted;
    }

    /// <summary>
    /// The links to add and remove so that the links the caller can see become
    /// <paramref name="requested"/>. Links the caller cannot see are kept — they cannot
    /// remove a narrowing they do not know about — and a new link must be to a workspace
    /// they can see (400 otherwise, without saying which). With
    /// <paramref name="withinDashboardLinks"/>, a new widget link must be one of the
    /// dashboard's links (a widget only narrows its dashboard).
    /// </summary>
    private async Task<(List<Guid> Add, HashSet<Guid> Remove)> PlanLinksAsync(
        List<Guid> current, List<Guid>? requested, string userId, HashSet<Guid>? withinDashboardLinks, CancellationToken ct)
    {
        var wanted = (requested ?? new List<Guid>()).Distinct().ToList();
        if (wanted.Any(id => id == Guid.Empty))
            throw new ArgumentException("The workspace list contains an empty id.");
        if (wanted.Count > MaxWorkspaceLinks)
            throw new ArgumentException($"At most {MaxWorkspaceLinks} workspaces can be linked.");

        var newOnes = wanted.Except(current).ToList();
        var visible = await VisibleWorkspacesAsync(userId, current.Concat(newOnes), ct);

        if (newOnes.Any(id => !visible.Contains(id)))
            throw new ArgumentException("One of the workspaces does not exist or you cannot see it.");
        if (newOnes.Count > 0)
        {
            var archived = await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
                .Where(w => newOnes.Contains(w.Id) && !w.IsActive)
                .Select(w => w.Title)
                .ToListAsync(ct);
            if (archived.Count > 0)
                throw new ArgumentException($"Archived workspaces cannot be linked: {string.Join(", ", archived)}.");
        }
        if (withinDashboardLinks is not null && newOnes.Any(id => !withinDashboardLinks.Contains(id)))
            throw new ArgumentException("A widget can only be limited to workspaces the dashboard is limited to.");

        var remove = current.Where(id => visible.Contains(id) && !wanted.Contains(id)).ToHashSet();
        return (newOnes, remove);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Targets (roles, users, groups, everyone)
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The requested targets in stored form, de-duplicated. A target the row set already
    /// has is kept as it is (also a deleted role, an inactive user or a deleted group, so
    /// re-saving a list never fails on them); a new one must be an existing role, an
    /// active user or a live group (400 otherwise).
    /// </summary>
    private async Task<HashSet<(DashboardTargetType Type, string TargetId)>> ValidateTargetsAsync(
        List<DashboardTargetInputDto>? requested, IReadOnlyCollection<(DashboardTargetType Type, string TargetId)> existing, CancellationToken ct)
    {
        var result = new HashSet<(DashboardTargetType, string)>();
        var newRoles = new List<string>();
        var newUsers = new List<string>();
        var newGroups = new List<Guid>();

        foreach (var t in requested ?? new List<DashboardTargetInputDto>())
        {
            if (!Enum.IsDefined(t.TargetType))
                throw new ArgumentException("A target must be a role, a user, a group or everyone.");
            var id = DashboardAudience.NormalizeTargetId(t.TargetType, t.TargetId)
                     ?? throw new ArgumentException($"\"{t.TargetId}\" is not a valid {t.TargetType.ToString().ToLowerInvariant()} id.");
            var key = (t.TargetType, id);
            if (!result.Add(key) || existing.Contains(key)) continue;
            switch (t.TargetType)
            {
                case DashboardTargetType.Role:  newRoles.Add(id); break;
                case DashboardTargetType.User:  newUsers.Add(id); break;
                case DashboardTargetType.Group: newGroups.Add(Guid.Parse(id)); break;
                case DashboardTargetType.Everyone: break;   // nothing to look up
            }
        }
        if (result.Count > MaxTargets)
            throw new ArgumentException($"At most {MaxTargets} roles, users and groups can be chosen.");

        if (newRoles.Count > 0)
        {
            var roles = await _db.Roles.AsNoTracking().Where(r => newRoles.Contains(r.Id)).Select(r => r.Id).ToListAsync(ct);
            var missing = newRoles.Where(r => !roles.Contains(r, StringComparer.Ordinal)).ToList();
            if (missing.Count > 0) throw new ArgumentException($"Role {missing[0]} does not exist.");
        }
        if (newUsers.Count > 0)
        {
            var users = await _db.Users.AsNoTracking().Where(u => newUsers.Contains(u.Id))
                .Select(u => new { u.Id, u.IsActive, u.FirstName, u.LastName }).ToListAsync(ct);
            foreach (var id in newUsers)
            {
                var user = users.FirstOrDefault(u => string.Equals(u.Id, id, StringComparison.Ordinal))
                           ?? throw new ArgumentException($"User {id} does not exist.");
                if (!user.IsActive)
                    throw new ArgumentException($"{$"{user.FirstName} {user.LastName}".Trim()} is inactive and cannot be chosen.");
            }
        }
        if (newGroups.Count > 0)
        {
            var groups = await _db.UserGroups.AsNoTracking().Where(g => newGroups.Contains(g.Id)).Select(g => g.Id).ToListAsync(ct);
            var missing = newGroups.Where(g => !groups.Contains(g)).ToList();
            if (missing.Count > 0) throw new ArgumentException($"Group {missing[0]} does not exist or is deleted.");
        }
        return result;
    }

    private sealed class TargetNames
    {
        public Dictionary<string, string> Roles { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, (string Name, string? Email, bool IsActive)> Users { get; } = new(StringComparer.Ordinal);
        public Dictionary<Guid, (string Name, bool IsDeleted)> Groups { get; } = new();

        public DashboardTargetViewDto View(DashboardTargetType type, string id)
        {
            var dto = new DashboardTargetViewDto { TargetType = type, TargetId = id, Name = id };
            switch (type)
            {
                case DashboardTargetType.Role when Roles.TryGetValue(id, out var role):
                    dto.Name = role; dto.IsAvailable = true; break;
                case DashboardTargetType.Role:
                    dto.Note = "This role no longer exists."; break;
                case DashboardTargetType.User when Users.TryGetValue(id, out var user):
                    dto.Name = user.Name; dto.Email = user.Email; dto.IsAvailable = user.IsActive;
                    dto.Note = user.IsActive ? null : "This user is inactive.";
                    break;
                case DashboardTargetType.User:
                    dto.Note = "This user does not exist."; break;
                case DashboardTargetType.Everyone:
                    dto.Name = "Everyone"; dto.IsAvailable = true; break;
                case DashboardTargetType.Group when Guid.TryParse(id, out var g) && Groups.TryGetValue(g, out var group):
                    dto.Name = group.Name; dto.IsAvailable = !group.IsDeleted;
                    dto.Note = group.IsDeleted ? "This group is deleted." : null;
                    break;
                default:
                    dto.Note = "This group does not exist."; break;
            }
            return dto;
        }
    }

    private async Task<TargetNames> TargetNamesAsync(
        IReadOnlyCollection<(DashboardTargetType Type, string TargetId)> targets, CancellationToken ct)
    {
        var names = new TargetNames();
        var roleIds = targets.Where(t => t.Type == DashboardTargetType.Role).Select(t => t.TargetId).Distinct().ToList();
        var userIds = targets.Where(t => t.Type == DashboardTargetType.User).Select(t => t.TargetId).Distinct().ToList();
        var groupIds = targets.Where(t => t.Type == DashboardTargetType.Group)
            .Select(t => Guid.TryParse(t.TargetId, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).Distinct().ToList();

        if (roleIds.Count > 0)
            foreach (var r in await _db.Roles.AsNoTracking().Where(r => roleIds.Contains(r.Id)).Select(r => new { r.Id, r.Name }).ToListAsync(ct))
                names.Roles[r.Id] = r.Name ?? r.Id;
        if (userIds.Count > 0)
            foreach (var u in await _db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
                         .Select(u => new { u.Id, u.FirstName, u.LastName, u.Email, u.IsActive }).ToListAsync(ct))
                names.Users[u.Id] = ($"{u.FirstName} {u.LastName}".Trim(), u.Email, u.IsActive);
        if (groupIds.Count > 0)
            foreach (var g in await _db.UserGroups.IgnoreQueryFilters().AsNoTracking().Where(g => groupIds.Contains(g.Id))
                         .Select(g => new { g.Id, g.Name, g.IsDeleted }).ToListAsync(ct))
                names.Groups[g.Id] = (g.Name, g.IsDeleted);
        return names;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The caller's visible workspaces among <paramref name="ids"/> — the same rule as the data scope.</summary>
    private async Task<HashSet<Guid>> VisibleWorkspacesAsync(string userId, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        if (list.Count == 0) return new HashSet<Guid>();
        var own = await _access.GetVisibleWorkspaceIdsAsync(userId);
        return await DashboardWorkspaceAccess.VisibleAsync(_db, own, userId, list, ct);
    }

    /// <summary>Titles of workspaces already found visible (read without the filters, which would also let project people's workspaces through).</summary>
    private async Task<Dictionary<Guid, (string Title, bool IsActive)>> WorkspaceTitlesAsync(HashSet<Guid> visible, CancellationToken ct)
    {
        if (visible.Count == 0) return new Dictionary<Guid, (string, bool)>();
        var ids = visible.ToList();
        return (await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
                .Where(w => ids.Contains(w.Id))
                .Select(w => new { w.Id, w.Title, w.IsActive })
                .ToListAsync(ct))
            .ToDictionary(w => w.Id, w => (w.Title, w.IsActive));
    }

    private async Task<DashboardEntity> LoadAsync(Guid dashboardId, CancellationToken ct) =>
        await _db.Dashboards.FirstOrDefaultAsync(d => d.Id == dashboardId, ct)   // query filter: not deleted
        ?? throw new KeyNotFoundException(NotFound);

    private async Task<DashboardWidget> LoadWidgetAsync(Guid dashboardId, Guid widgetId, CancellationToken ct) =>
        await _db.DashboardWidgets.FirstOrDefaultAsync(w => w.Id == widgetId && w.DashboardId == dashboardId, ct)
        ?? throw new KeyNotFoundException(WidgetNotFound);

    /// <summary>The system lock: everything but assignments (and cloning) is refused with 409.</summary>
    private static void EnsureNotSystem(DashboardEntity dashboard, string what)
    {
        if (dashboard.IsSystem) throw DashboardConflictException.SystemLocked(dashboard.Name, what);
    }

    private static void EnsureColSpan(int colSpan)
    {
        if (colSpan < WidgetCatalog.MinColSpan || colSpan > WidgetCatalog.MaxColSpan)
            throw new ArgumentException($"A widget spans {WidgetCatalog.MinColSpan} to {WidgetCatalog.MaxColSpan} columns.");
    }

    private static void Touch(DashboardEntity dashboard, string userId)
    {
        dashboard.UpdatedAt = DateTime.UtcNow;
        dashboard.UpdatedByUserId = userId;
    }

    private async Task<int> NextSortOrderAsync(CancellationToken ct)
    {
        var max = await _db.Dashboards.Select(d => (int?)d.SortOrder).MaxAsync(ct);
        return (max ?? 0) + 1;
    }

    private async Task EnsureNameFreeAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        var normalized = DashboardNameRules.Normalize(name);
        if (await _db.Dashboards.AnyAsync(d => d.NormalizedName == normalized && (exceptId == null || d.Id != exceptId), ct))
            throw new DashboardConflictException(DashboardNameRules.DuplicateDashboardName(name));
    }

    private async Task<string> FreeCopyNameAsync(string sourceName, CancellationToken ct)
    {
        var taken = (await _db.Dashboards.AsNoTracking().Select(d => d.NormalizedName).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        for (var n = 1; ; n++)
        {
            var candidate = DashboardNameRules.CopyName(sourceName, n);
            if (!taken.Contains(DashboardNameRules.Normalize(candidate))) return candidate;
        }
    }

    /// <summary>Saves; a clash on the unique name index (another request took the name at the same moment) becomes the 409.</summary>
    private async Task SaveAsync(DashboardEntity dashboard, CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            var taken = await _db.Dashboards.AsNoTracking()
                .AnyAsync(d => d.NormalizedName == dashboard.NormalizedName && d.Id != dashboard.Id, ct);
            if (!taken) throw;
            throw new DashboardConflictException(DashboardNameRules.DuplicateDashboardName(dashboard.Name));
        }
    }
}
