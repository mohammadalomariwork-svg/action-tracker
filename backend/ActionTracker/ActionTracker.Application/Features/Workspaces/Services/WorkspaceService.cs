using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Notifications.DTOs;
using ActionTracker.Application.Features.Workspaces.DTOs;
using ActionTracker.Application.Features.Workspaces.Interfaces;
using ActionTracker.Application.Helpers;
using ActionTracker.Application.RoleManagement.DTOs;
using ActionTracker.Application.RoleManagement.Services;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ActionTracker.Application.Features.Workspaces.Services;

/// <summary>
/// Implements <see cref="IWorkspaceService"/> using EF Core via
/// <see cref="IAppDbContext"/>. All mapping between the <see cref="Workspace"/>
/// entity and DTOs is done manually.
/// </summary>
public class WorkspaceService : IWorkspaceService
{
    private readonly IAppDbContext _db;
    private readonly ILogger<WorkspaceService> _logger;
    private readonly IEmailSender _emailSender;
    private readonly INotificationService _notificationService;
    private readonly AppSettings _appSettings;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IRoleManagementService _roleManagementService;
    private readonly IProjectAccessService _access;   // WO-2026-11 P-2b
    private readonly IWorkspaceAccessResolver _resolver;          // WO-2026-16 SW-1
    private readonly IWorkspaceHierarchyWriteLock _hierarchyLock;  // WO-2026-16 SW-1

    /// <summary>
    /// Initialises a new instance of <see cref="WorkspaceService"/>.
    /// </summary>
    public WorkspaceService(
        IAppDbContext db,
        ILogger<WorkspaceService> logger,
        IEmailSender emailSender,
        INotificationService notificationService,
        IOptions<AppSettings> appSettings,
        IServiceScopeFactory scopeFactory,
        IRoleManagementService roleManagementService,
        IWorkspaceAccessResolver resolver,
        IWorkspaceHierarchyWriteLock hierarchyLock)
    {
        _db                     = db;
        _logger                 = logger;
        _emailSender            = emailSender;
        _notificationService    = notificationService;
        _appSettings            = appSettings.Value;
        _scopeFactory           = scopeFactory;
        _roleManagementService  = roleManagementService;
        _access                 = new ProjectAccessService(db);
        _resolver               = resolver;
        _hierarchyLock          = hierarchyLock;
    }

    /// <summary>
    /// WO-2026-16 SW-1: the workspaces the caller sees in the workspace list (null = not restricted) — what
    /// decides whether a parent or a sub-workspace is shown to them.
    /// </summary>
    private async Task<List<Guid>?> VisibleIdsAsync() =>
        _db.CurrentUserId is { } userId ? await _resolver.GetVisibleWorkspaceIdsAsync(userId) : null;

    private async Task FillHierarchyAsync(IReadOnlyCollection<IWorkspaceHierarchyFields> responses) =>
        await new WorkspaceHierarchyLinks(_db).FillAsync(responses, _access, await VisibleIdsAsync());

    /// <summary>
    /// WO-2026-11 P-2b (fix 5): the user a PM-list or approver row is for must exist and be
    /// active (<see cref="ArgumentException"/>, 400 with the reason).
    /// </summary>
    private async Task<(string Id, string Name)> RequireActiveUserAsync(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
            throw new ArgumentException("Choose a user.");
        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => new { u.Id, u.FirstName, u.LastName, u.UserName })
            .FirstOrDefaultAsync()
            ?? throw new ArgumentException("The selected user does not exist or is inactive.");
        var name = $"{user.FirstName} {user.LastName}".Trim();
        return (user.Id, string.IsNullOrWhiteSpace(name) ? user.UserName ?? user.Id : name);
    }

    /// <summary>
    /// WO-2026-11 P-2b: <c>CanManageSettings</c> on each workspace of a response —
    /// the rule of the settings writes (this workspace's admins or an Admin).
    /// </summary>
    private async Task FillCanManageSettingsAsync(IReadOnlyCollection<WorkspaceListDto> list)
    {
        var manageable = await _access.GetManageableWorkspaceIdsAsync(list.Select(w => w.Id).ToList());
        foreach (var w in list) w.CanManageSettings = manageable.Contains(w.Id);
    }

    private async Task FillCanManageSettingsAsync(WorkspaceResponseDto dto)
    {
        dto.CanManageSettings = (await _access.GetManageableWorkspaceIdsAsync(new[] { dto.Id })).Contains(dto.Id);
        // P-2b (B2): the workspace page's New Project / New Action follow the create rule.
        dto.CanCreateProjects = await _access.CanCreateInWorkspaceAsync(dto.Id, project: true);
        dto.CanCreateActionItems = await _access.CanCreateInWorkspaceAsync(dto.Id, project: false);
    }

    // -------------------------------------------------------------------------
    // Queries
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns all workspaces (active and inactive) ordered alphabetically by title.
    /// </summary>
    public Task<IEnumerable<WorkspaceListDto>> GetAllWorkspacesAsync(List<Guid>? visibleWorkspaceIds = null)
        => ListAsync(visibleWorkspaceIds, parentWorkspaceId: null);

    /// <inheritdoc />
    public async Task<IEnumerable<WorkspaceListDto>?> GetSubWorkspacesAsync(Guid workspaceId)
    {
        // A division outside the caller's workspace list answers as an unknown id, also when it is public:
        // otherwise its sub-workspaces would show the link their own responses leave out.
        var visible = await VisibleIdsAsync();
        if ((await new WorkspaceHierarchyLinks(_db).SeenAsync(new[] { workspaceId }, visible)).Count == 0) return null;
        return (await ListAsync(visible, workspaceId))
            .OrderBy(w => w.Title, StringComparer.OrdinalIgnoreCase).ThenBy(w => w.Id).ToList();
    }

    /// <inheritdoc />
    public async Task<List<InheritedPersonDto>?> GetInheritedPeopleAsync(Guid workspaceId, CancellationToken ct = default)
    {
        // As the sub-workspaces: someone outside the workspace does not read who its division's people are.
        if ((await new WorkspaceHierarchyLinks(_db).SeenAsync(new[] { workspaceId }, await VisibleIdsAsync(), ct)).Count == 0) return null;
        var people = await InheritedWorkspaceAccess.PeopleAsync(_db, workspaceId, ct);
        var ids = people.Select(p => p.UserId).ToList();
        var users = await _db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id) && u.IsActive)
            .Select(u => new
            {
                u.Id, u.FirstName, u.LastName, u.Email,
                OrgUnitName = _db.OrgUnits.Where(o => o.Id == u.OrgUnitId).Select(o => o.Name).FirstOrDefault(),
            })
            .ToDictionaryAsync(u => u.Id, StringComparer.OrdinalIgnoreCase, ct);
        return people.Where(p => users.ContainsKey(p.UserId))
            .Select(p => (Person: p, User: users[p.UserId]))
            .Select(x => new InheritedPersonDto
            {
                UserId      = x.User.Id,
                UserName    = $"{x.User.FirstName} {x.User.LastName}".Trim(),
                Email       = x.User.Email ?? string.Empty,
                OrgUnitName = x.User.OrgUnitName,
                Role        = x.Person.IsAdmin ? "admin" : "member",
            })
            .OrderBy(p => p.Role, StringComparer.Ordinal).ThenBy(p => p.UserName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.UserId, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>The workspace list, or — with <paramref name="parentWorkspaceId"/> — that workspace's sub-workspaces.</summary>
    private async Task<IEnumerable<WorkspaceListDto>> ListAsync(List<Guid>? visibleWorkspaceIds, Guid? parentWorkspaceId)
    {
        try
        {
            // P-2: the Workspace filter also lets project people's workspaces
            // through (for joins); a workspace list keeps the workspace-level rule.
            var baseQuery = _db.Workspaces
                .Include(w => w.Admins)
                .WhereWorkspaceLevelVisibleTo(_db.CurrentUserId)
                .AsQueryable();

            // Workspace-membership scoping: regular users only see workspaces
            // where they're a member or admin. A null list means no restriction.
            if (visibleWorkspaceIds != null)
            {
                if (visibleWorkspaceIds.Count == 0)
                    baseQuery = baseQuery.Where(_ => false);
                else
                    baseQuery = baseQuery.Where(w => visibleWorkspaceIds.Contains(w.Id));
            }
            if (parentWorkspaceId is { } parentId)
                baseQuery = baseQuery.Where(w => w.ParentWorkspaceId == parentId);

            var list = await baseQuery
                .OrderByDescending(w => w.CreatedAt)
                .Select(w => new WorkspaceListDto
                {
                    Id               = w.Id,
                    Title            = w.Title,
                    OrganizationUnit = w.OrganizationUnit,
                    OrgUnitId        = w.OrgUnitId,
                    AdminUserNames   = string.Join(", ", w.Admins.Select(a => a.AdminUserName)),
                    IsActive         = w.IsActive,
                    IsPrivate        = w.IsPrivate,
                    CreatedAt        = w.CreatedAt,
                    ProjectCount     = _db.Projects.Count(p => p.WorkspaceId == w.Id && !p.IsDeleted),
                    MilestoneCount   = _db.Milestones.Count(m => _db.Projects.Any(p => p.Id == m.ProjectId && p.WorkspaceId == w.Id && !p.IsDeleted) && !m.IsDeleted),
                    ActionItemCount  = _db.ActionItems.Count(a => a.WorkspaceId == w.Id && !a.IsDeleted),
                    OpenActionItemCount = _db.ActionItems.Count(a => a.WorkspaceId == w.Id && !a.IsDeleted && a.Status != ActionStatus.Done)
                })
                .ToListAsync();

            await EnrichListAdminsAsync(list);
            await FillCanManageSettingsAsync(list);
            await FillHierarchyAsync(list);   // WO-2026-16 SW-1
            return list;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving all workspaces");
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<WorkspaceSummaryDto> GetSummaryAsync(List<Guid>? visibleWorkspaceIds = null)
    {
        try
        {
            // Short-circuit: caller explicitly passed an empty scope list → no access.
            if (visibleWorkspaceIds != null && visibleWorkspaceIds.Count == 0)
                return new WorkspaceSummaryDto();

            // Build the scoped workspace query (mirrors GetAllWorkspacesAsync logic).
            // P-2: workspace-level rule (project people's workspaces are not theirs to count).
            IQueryable<Workspace> workspaceScope = _db.Workspaces.WhereWorkspaceLevelVisibleTo(_db.CurrentUserId);
            if (visibleWorkspaceIds != null)
                workspaceScope = workspaceScope.Where(w => visibleWorkspaceIds.Contains(w.Id));

            // All project / action-item counts are filtered through the scoped workspace IDs.
            var scopedWorkspaceIds = workspaceScope.Select(w => w.Id);

            var totalWorkspaces  = await workspaceScope.CountAsync();
            var activeWorkspaces = await workspaceScope.CountAsync(w => w.IsActive);

            var strategicProjects = await _db.Projects
                .CountAsync(p => !p.IsDeleted
                    && p.ProjectType == ProjectType.Strategic
                    && scopedWorkspaceIds.Contains(p.WorkspaceId));
            var operationalProjects = await _db.Projects
                .CountAsync(p => !p.IsDeleted
                    && p.ProjectType == ProjectType.Operational
                    && scopedWorkspaceIds.Contains(p.WorkspaceId));

            var standaloneActionItems = await _db.ActionItems
                .CountAsync(a => !a.IsDeleted && a.IsStandalone
                    && scopedWorkspaceIds.Contains(a.WorkspaceId));
            var projectActionItems = await _db.ActionItems
                .CountAsync(a => !a.IsDeleted && !a.IsStandalone
                    && scopedWorkspaceIds.Contains(a.WorkspaceId));
            var strategicActionItems = await _db.ActionItems
                .CountAsync(a => !a.IsDeleted && !a.IsStandalone
                    && scopedWorkspaceIds.Contains(a.WorkspaceId)
                    && a.Project != null && a.Project.ProjectType == ProjectType.Strategic);

            // Project completion & on-time delivery rates
            var totalProjects = strategicProjects + operationalProjects;
            var completedProjects = await _db.Projects
                .CountAsync(p => !p.IsDeleted
                    && p.Status == ProjectStatus.Completed
                    && scopedWorkspaceIds.Contains(p.WorkspaceId));
            var completedProjectsOnTime = await _db.Projects
                .CountAsync(p => !p.IsDeleted
                    && p.Status == ProjectStatus.Completed
                    && p.UpdatedAt != null && p.UpdatedAt <= p.PlannedEndDate
                    && scopedWorkspaceIds.Contains(p.WorkspaceId));

            decimal projectCompletionRate = totalProjects > 0
                ? Math.Round((decimal)completedProjects / totalProjects * 100, 1) : 0;
            decimal projectOnTimeRate = completedProjects > 0
                ? Math.Round((decimal)completedProjectsOnTime / completedProjects * 100, 1) : 0;

            // Standalone action items completion & on-time delivery rates
            var standaloneDone = await _db.ActionItems
                .CountAsync(a => !a.IsDeleted && a.IsStandalone
                    && scopedWorkspaceIds.Contains(a.WorkspaceId)
                    && a.Status == ActionStatus.Done);
            var standaloneDoneOnTime = await _db.ActionItems
                .CountAsync(a => !a.IsDeleted && a.IsStandalone
                    && scopedWorkspaceIds.Contains(a.WorkspaceId)
                    && a.Status == ActionStatus.Done && a.UpdatedAt <= a.DueDate);

            decimal standaloneCompletionRate = standaloneActionItems > 0
                ? Math.Round((decimal)standaloneDone / standaloneActionItems * 100, 1) : 0;
            decimal standaloneOnTimeRate = standaloneDone > 0
                ? Math.Round((decimal)standaloneDoneOnTime / standaloneDone * 100, 1) : 0;

            return new WorkspaceSummaryDto
            {
                TotalWorkspaces              = totalWorkspaces,
                ActiveWorkspaces             = activeWorkspaces,
                StrategicProjects            = strategicProjects,
                OperationalProjects          = operationalProjects,
                StandaloneActionItems        = standaloneActionItems,
                ProjectActionItems           = projectActionItems,
                StrategicActionItems         = strategicActionItems,
                ProjectCompletionRate        = projectCompletionRate,
                ProjectOnTimeDeliveryRate    = projectOnTimeRate,
                StandaloneCompletionRate     = standaloneCompletionRate,
                StandaloneOnTimeDeliveryRate = standaloneOnTimeRate
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error computing workspace summary");
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<WorkspaceStatsDto?> GetWorkspaceStatsAsync(Guid workspaceId)
    {
        try
        {
            var exists = await _db.Workspaces.AnyAsync(w => w.Id == workspaceId);
            if (!exists) return null;

            var totalProjects = await _db.Projects
                .CountAsync(p => p.WorkspaceId == workspaceId && !p.IsDeleted);
            var strategicProjects = await _db.Projects
                .CountAsync(p => p.WorkspaceId == workspaceId && !p.IsDeleted && p.ProjectType == ProjectType.Strategic);
            var baselinedProjects = await _db.Projects
                .CountAsync(p => p.WorkspaceId == workspaceId && !p.IsDeleted && p.IsBaselined);
            var nonBaselinedProjects = await _db.Projects
                .CountAsync(p => p.WorkspaceId == workspaceId && !p.IsDeleted && !p.IsBaselined);

            // Project completion & on-time rates
            var completedProjects = await _db.Projects
                .CountAsync(p => p.WorkspaceId == workspaceId && !p.IsDeleted && p.Status == ProjectStatus.Completed);
            var completedProjectsOnTime = await _db.Projects
                .CountAsync(p => p.WorkspaceId == workspaceId && !p.IsDeleted
                    && p.Status == ProjectStatus.Completed
                    && p.UpdatedAt != null && p.UpdatedAt <= p.PlannedEndDate);

            decimal projectCompletionRate = totalProjects > 0
                ? Math.Round((decimal)completedProjects / totalProjects * 100, 1) : 0;
            decimal projectOnTimeRate = completedProjects > 0
                ? Math.Round((decimal)completedProjectsOnTime / completedProjects * 100, 1) : 0;

            var totalActionItems = await _db.ActionItems
                .CountAsync(a => a.WorkspaceId == workspaceId && !a.IsDeleted);
            var standaloneActionItems = await _db.ActionItems
                .CountAsync(a => a.WorkspaceId == workspaceId && !a.IsDeleted && a.IsStandalone);
            var escalatedActionItems = await _db.ActionItems
                .CountAsync(a => a.WorkspaceId == workspaceId && !a.IsDeleted && a.IsEscalated);

            // Standalone action items completion & on-time rates
            var standaloneDone = await _db.ActionItems
                .CountAsync(a => a.WorkspaceId == workspaceId && !a.IsDeleted && a.IsStandalone
                    && a.Status == ActionStatus.Done);
            var standaloneDoneOnTime = await _db.ActionItems
                .CountAsync(a => a.WorkspaceId == workspaceId && !a.IsDeleted && a.IsStandalone
                    && a.Status == ActionStatus.Done && a.UpdatedAt <= a.DueDate);

            decimal standaloneCompletionRate = standaloneActionItems > 0
                ? Math.Round((decimal)standaloneDone / standaloneActionItems * 100, 1) : 0;
            decimal standaloneOnTimeRate = standaloneDone > 0
                ? Math.Round((decimal)standaloneDoneOnTime / standaloneDone * 100, 1) : 0;

            return new WorkspaceStatsDto
            {
                TotalProjects                = totalProjects,
                StrategicProjects            = strategicProjects,
                BaselinedProjects            = baselinedProjects,
                NonBaselinedProjects         = nonBaselinedProjects,
                ProjectCompletionRate        = projectCompletionRate,
                ProjectOnTimeDeliveryRate    = projectOnTimeRate,
                TotalActionItems             = totalActionItems,
                StandaloneActionItems        = standaloneActionItems,
                EscalatedActionItems         = escalatedActionItems,
                StandaloneCompletionRate     = standaloneCompletionRate,
                StandaloneOnTimeDeliveryRate = standaloneOnTimeRate
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error computing stats for workspace {WorkspaceId}", workspaceId);
            throw;
        }
    }

    /// <summary>
    /// Returns the full details of a single workspace, or <c>null</c> if not found.
    /// </summary>
    /// <param name="id">Primary key of the workspace.</param>
    public async Task<WorkspaceResponseDto?> GetWorkspaceByIdAsync(Guid id)
    {
        try
        {
            var workspace = await _db.Workspaces
                .Include(w => w.Admins)
                .Include(w => w.Members)
                .Include(w => w.ProjectManagers)
                .Include(w => w.StrategicProjectApprovers)
                .FirstOrDefaultAsync(w => w.Id == id);

            if (workspace is null) return null;

            var dto = ToResponseDto(workspace);
            await EnrichAdminDtosAsync(dto.Admins);
            await EnrichMemberDtosAsync(dto.Members);
            await EnrichProjectManagerDtosAsync(dto.ProjectManagers);
            await EnrichStrategicApproverDtosAsync(dto.StrategicProjectApprovers);
            await new WorkspaceStrategyLinks(_db).FillAsync(dto);   // WO-2026-15 ST-1

            await FillCanManageSettingsAsync(dto);
            await FillHierarchyAsync(new[] { dto });   // WO-2026-16 SW-1
            return dto;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving workspace {WorkspaceId}", id);
            throw;
        }
    }

    /// <summary>
    /// Returns the active workspaces where the given user is one of the admins — of those in the
    /// caller's own workspace list (WO-2026-16 SW-2b).
    /// </summary>
    /// <param name="adminUserId">The AspNetUsers.Id of the admin user.</param>
    public async Task<IEnumerable<WorkspaceListDto>> GetWorkspacesByAdminUserIdAsync(string adminUserId)
    {
        try
        {
            var workspaces = _db.Workspaces.Include(w => w.Admins).WhereWorkspaceLevelVisibleTo(_db.CurrentUserId);   // P-2
            if (await VisibleIdsAsync() is { } listed) workspaces = workspaces.Where(w => listed.Contains(w.Id));   // SW-2b
            var list = await workspaces
                .Where(w => w.IsActive && w.Admins.Any(a => a.AdminUserId == adminUserId))
                .OrderByDescending(w => w.CreatedAt)
                .Select(w => new WorkspaceListDto
                {
                    Id               = w.Id,
                    Title            = w.Title,
                    OrganizationUnit = w.OrganizationUnit,
                    AdminUserNames   = string.Join(", ", w.Admins.Select(a => a.AdminUserName)),
                    IsActive         = w.IsActive,
                    IsPrivate        = w.IsPrivate,
                    CreatedAt        = w.CreatedAt,
                    ProjectCount     = _db.Projects.Count(p => p.WorkspaceId == w.Id && !p.IsDeleted),
                    MilestoneCount   = _db.Milestones.Count(m => _db.Projects.Any(p => p.Id == m.ProjectId && p.WorkspaceId == w.Id && !p.IsDeleted) && !m.IsDeleted),
                    ActionItemCount  = _db.ActionItems.Count(a => a.WorkspaceId == w.Id && !a.IsDeleted),
                    OpenActionItemCount = _db.ActionItems.Count(a => a.WorkspaceId == w.Id && !a.IsDeleted && a.Status != ActionStatus.Done)
                })
                .ToListAsync();

            await EnrichListAdminsAsync(list);
            await FillCanManageSettingsAsync(list);
            await FillHierarchyAsync(list);   // WO-2026-16 SW-1
            return list;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving workspaces for admin user {AdminUserId}", adminUserId);
            throw;
        }
    }

    /// <summary>
    /// Returns <c>true</c> if an active workspace with the given id exists.
    /// </summary>
    /// <param name="id">Primary key to check.</param>
    public async Task<bool> WorkspaceExistsAsync(Guid id)
    {
        try
        {
            return await _db.Workspaces
                .AnyAsync(w => w.Id == id && w.IsActive);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking existence of workspace {WorkspaceId}", id);
            throw;
        }
    }

    // -------------------------------------------------------------------------
    // Commands
    // -------------------------------------------------------------------------

    /// <summary>
    /// Creates a new workspace and returns its full representation.
    /// </summary>
    /// <param name="dto">Creation payload.</param>
    public async Task<WorkspaceResponseDto> CreateWorkspaceAsync(CreateWorkspaceDto dto)
    {
        try
        {
            // WO-2026-16 SW-2b: a top-level workspace is the Admin's and the PMO Head's (403), before anything else.
            if (dto.ParentWorkspaceId is null)
                _access.EnsureCanCreateTopLevelWorkspace();

            // WO-2026-15 ST-1: a sent plan becomes the first link, under the rules of any new
            // link (unknown / deleted 404, Archived 409) — checked before anything is written.
            // The old column Workspace.StrategicPlanId is no longer written.
            // WO-2026-16 SW-1: under a parent — seen (404), its settings the caller's (403), then the rules (409 / 400).
            await using var claim = dto.ParentWorkspaceId is null ? null : await _hierarchyLock.AcquireAsync();
            if (dto.ParentWorkspaceId is { } newParentId)
                await EnsureNewSubWorkspaceAsync(newParentId, dto);

            var strategyLinks = new WorkspaceStrategyLinks(_db);
            if (dto.StrategicPlanId is { } firstPlanId)
                await strategyLinks.EnsureCanLinkNewAsync(firstPlanId);

            var workspace = new Workspace
            {
                Id               = Guid.NewGuid(),
                Title            = dto.Title,
                OrganizationUnit = dto.OrganizationUnit,
                OrgUnitId        = dto.OrgUnitId,
                CreatedAt        = DateTime.UtcNow,
                IsActive         = true,
                IsPrivate        = dto.IsPrivate,
                ParentWorkspaceId = dto.ParentWorkspaceId
            };

            foreach (var a in dto.Admins)
            {
                workspace.Admins.Add(new WorkspaceAdmin
                {
                    AdminUserId   = a.UserId,
                    AdminUserName = a.UserName
                });
            }

            _db.Workspaces.Add(workspace);
            if (dto.StrategicPlanId is { } linkPlanId)
                strategyLinks.AddNew(workspace.Id, linkPlanId, _db.CurrentUserId);
            await _db.SaveChangesAsync();
            if (claim is not null) await claim.CommitAsync();

            _logger.LogInformation("Workspace {WorkspaceId} created with {AdminCount} admin(s)",
                workspace.Id, workspace.Admins.Count);

            // Fire-and-forget email notification
            var capturedWorkspace = workspace;
            _ = Task.Run(async () =>
            {
                using var scope = _scopeFactory.CreateScope();
                var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
                var notifService = scope.ServiceProvider.GetRequiredService<INotificationService>();
                var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

                try
                {
                    var placeholders = new Dictionary<string, string>
                    {
                        ["WorkspaceName"] = capturedWorkspace.Title,
                        ["OrgUnit"]       = capturedWorkspace.OrganizationUnit,
                        ["CreatedBy"]     = string.Empty,
                        ["ItemUrl"]       = $"{_appSettings.FrontendBaseUrl}/workspaces/{capturedWorkspace.Id}",
                    };

                    var adminUserIds = capturedWorkspace.Admins.Select(a => a.AdminUserId).ToList();
                    var adminEmails = await db.Users
                        .Where(u => adminUserIds.Contains(u.Id) && u.IsActive && u.Email != null)
                        .Select(u => u.Email!)
                        .Distinct()
                        .ToListAsync();

                    if (adminEmails.Count > 0)
                    {
                        await emailSender.SendEmailAsync("Workspace.Created", placeholders,
                            adminEmails, "Workspace", capturedWorkspace.Id);
                    }
                }
                catch (Exception ex2)
                {
                    _logger.LogError(ex2, "Error sending email for Workspace.Created {Id}", capturedWorkspace.Id);
                }

                // In-app notifications
                try
                {
                    var url = $"{_appSettings.FrontendBaseUrl}/workspaces/{capturedWorkspace.Id}";
                    var notifications = capturedWorkspace.Admins
                        .Select(a => new CreateNotificationDto
                        {
                            UserId               = a.AdminUserId,
                            Title                = "New Workspace",
                            Message              = $"Workspace {capturedWorkspace.Title} has been created",
                            Type                 = "Workspace",
                            ActionType           = "Created",
                            RelatedEntityType    = "Workspace",
                            RelatedEntityId      = capturedWorkspace.Id,
                            Url                  = url,
                        }).ToList();
                    if (notifications.Count > 0)
                        await notifService.CreateBulkAsync(notifications);
                }
                catch (Exception ex3)
                {
                    _logger.LogError(ex3, "Error creating notifications for Workspace.Created {Id}", capturedWorkspace.Id);
                }
            });

            var responseDto = ToResponseDto(workspace);
            await EnrichAdminDtosAsync(responseDto.Admins);
            await strategyLinks.FillAsync(responseDto);
            await FillHierarchyAsync(new[] { responseDto });
            return responseDto;
        }
        catch (Exception ex) when (ex is not IUserFacingException)
        {
            _logger.LogError(ex, "Error creating workspace");
            throw;
        }
    }

    /// <summary>
    /// Updates an existing workspace. Returns the updated representation, or
    /// <c>null</c> if the workspace does not exist.
    /// </summary>
    /// <param name="id">Primary key of the workspace to update.</param>
    /// <param name="dto">Update payload.</param>
    public async Task<WorkspaceResponseDto?> UpdateWorkspaceAsync(Guid id, UpdateWorkspaceDto dto)
    {
        try
        {
            await using var claim = await _hierarchyLock.AcquireAsync();   // WO-2026-16 SW-1
            var workspace = await _db.Workspaces
                .Include(w => w.Admins)
                .FirstOrDefaultAsync(w => w.Id == id);

            if (workspace is null)
            {
                _logger.LogWarning("UpdateWorkspaceAsync: workspace {WorkspaceId} not found", id);
                return null;
            }

            await EnsureLinkAllowsAsync(workspace, dto.IsActive, dto.IsPrivate ?? workspace.IsPrivate, dto.OrgUnitId);

            workspace.Title            = dto.Title;
            workspace.OrganizationUnit = dto.OrganizationUnit;
            workspace.OrgUnitId        = dto.OrgUnitId;
            // WO-2026-15 ST-1: dto.StrategicPlanId is ignored — links change only through
            // PUT …/strategies (or …/strategy); screens send back the value they read.
            workspace.IsActive         = dto.IsActive;
            workspace.IsPrivate        = dto.IsPrivate ?? workspace.IsPrivate;
            workspace.UpdatedAt        = DateTime.UtcNow;

            // Replace admin list
            _db.WorkspaceAdmins.RemoveRange(workspace.Admins);
            workspace.Admins.Clear();

            foreach (var a in dto.Admins)
            {
                workspace.Admins.Add(new WorkspaceAdmin
                {
                    WorkspaceId   = id,
                    AdminUserId   = a.UserId,
                    AdminUserName = a.UserName
                });
            }

            await _db.SaveChangesAsync();
            await claim.CommitAsync();

            _logger.LogInformation("Workspace {WorkspaceId} updated with {AdminCount} admin(s)",
                id, workspace.Admins.Count);

            var responseDto = ToResponseDto(workspace);
            await EnrichAdminDtosAsync(responseDto.Admins);
            await new WorkspaceStrategyLinks(_db).FillAsync(responseDto);   // WO-2026-15 ST-1
            await FillHierarchyAsync(new[] { responseDto });
            return responseDto;
        }
        catch (Exception ex) when (ex is not IUserFacingException)
        {
            _logger.LogError(ex, "Error updating workspace {WorkspaceId}", id);
            throw;
        }
    }

    /// <summary>
    /// Soft-deletes a workspace by setting <c>IsActive = false</c>.
    /// Returns <c>false</c> if the workspace does not exist.
    /// </summary>
    /// <param name="id">Primary key of the workspace to delete.</param>
    public async Task<bool> DeleteWorkspaceAsync(Guid id)
    {
        try
        {
            await using var claim = await _hierarchyLock.AcquireAsync();   // WO-2026-16 SW-1
            var workspace = await _db.Workspaces
                .FirstOrDefaultAsync(w => w.Id == id);

            if (workspace is null)
            {
                _logger.LogWarning("DeleteWorkspaceAsync: workspace {WorkspaceId} not found", id);
                return false;
            }

            await EnsureLinkAllowsAsync(workspace, isActive: false, workspace.IsPrivate, workspace.OrgUnitId);

            workspace.IsActive  = false;
            workspace.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            await claim.CommitAsync();

            _logger.LogInformation("Workspace {WorkspaceId} soft-deleted", id);

            return true;
        }
        catch (Exception ex) when (ex is not IUserFacingException)
        {
            _logger.LogError(ex, "Error deleting workspace {WorkspaceId}", id);
            throw;
        }
    }

    /// <summary>
    /// Restores a soft-deleted workspace by setting <c>IsActive = true</c>.
    /// Returns <c>false</c> if the workspace does not exist.
    /// </summary>
    /// <param name="id">Primary key of the workspace to restore.</param>
    public async Task<bool> RestoreWorkspaceAsync(Guid id)
    {
        try
        {
            await using var claim = await _hierarchyLock.AcquireAsync();   // WO-2026-16 SW-1
            var workspace = await _db.Workspaces
                .FirstOrDefaultAsync(w => w.Id == id);

            if (workspace is null)
            {
                _logger.LogWarning("RestoreWorkspaceAsync: workspace {WorkspaceId} not found", id);
                return false;
            }

            await EnsureLinkAllowsAsync(workspace, isActive: true, workspace.IsPrivate, workspace.OrgUnitId);

            workspace.IsActive  = true;
            workspace.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            await claim.CommitAsync();

            _logger.LogInformation("Workspace {WorkspaceId} restored", id);

            return true;
        }
        catch (Exception ex) when (ex is not IUserFacingException)
        {
            _logger.LogError(ex, "Error restoring workspace {WorkspaceId}", id);
            throw;
        }
    }

    // -------------------------------------------------------------------------
    // The parent link (WO-2026-16 SW-1; rules: WorkspaceHierarchyRules)
    // -------------------------------------------------------------------------

    /// <inheritdoc />
    public async Task<WorkspaceResponseDto?> SetParentAsync(Guid id, Guid? parentWorkspaceId)
    {
        await using (var claim = await _hierarchyLock.AcquireAsync())
        {
            var workspace = await _db.Workspaces.FirstOrDefaultAsync(w => w.Id == id);
            if (workspace is null) return null;

            // Who before what: a caller without the right learns nothing about the parent they named.
            await _access.EnsureCanChangeParentAsync(id, clearing: true);
            var parentId = WorkspaceHierarchyRules.EnsureParentId(id, parentWorkspaceId);
            var links = new WorkspaceHierarchyLinks(_db);
            if (!(await links.SeenAsync(new[] { parentId }, await VisibleIdsAsync())).Contains(parentId))
                throw new ParentWorkspaceNotFoundException();

            // The parent it already has: nothing changes, so nothing is checked.
            if (workspace.ParentWorkspaceId != parentId)
            {
                var nodes = await links.NodesAsync(new[] { id, parentId });
                WorkspaceHierarchyRules.EnsureCanPlace(nodes[id], nodes[parentId], await links.LiveUnitsAsync());
                workspace.ParentWorkspaceId = parentId;
                workspace.UpdatedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync();
                await claim.CommitAsync();
                _logger.LogInformation("Workspace {WorkspaceId} put under {ParentWorkspaceId}", id, parentId);
            }
        }
        return await GetWorkspaceByIdAsync(id);
    }

    /// <inheritdoc />
    public async Task<bool> ClearParentAsync(Guid id)
    {
        await using var claim = await _hierarchyLock.AcquireAsync();
        var workspace = await _db.Workspaces.FirstOrDefaultAsync(w => w.Id == id);
        if (workspace is null) return false;
        await _access.EnsureCanChangeParentAsync(id, clearing: true);
        if (workspace.ParentWorkspaceId is null) return true;

        workspace.ParentWorkspaceId = null;
        workspace.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await claim.CommitAsync();
        _logger.LogInformation("Workspace {WorkspaceId} made top-level", id);
        return true;
    }

    private async Task EnsureNewSubWorkspaceAsync(Guid parentId, CreateWorkspaceDto dto)
    {
        var links = new WorkspaceHierarchyLinks(_db);
        if (!(await links.SeenAsync(new[] { parentId }, await VisibleIdsAsync())).Contains(parentId))
            throw new ParentWorkspaceNotFoundException();
        await _access.EnsureCanAddSubWorkspaceAsync(parentId);
        var parent = await links.NodeAsync(parentId) ?? throw new ParentWorkspaceNotFoundException();
        WorkspaceHierarchyRules.EnsureNewSubWorkspace(dto.IsPrivate, dto.OrgUnitId, parent, await links.LiveUnitsAsync());
    }

    /// <summary>
    /// What an edit, delete or restore would make of a workspace that has a parent or sub-workspaces. Only what
    /// changes is checked; a workspace without a link passes everything.
    /// </summary>
    private async Task EnsureLinkAllowsAsync(Workspace stored, bool isActive, bool isPrivate, Guid? orgUnitId)
    {
        var links = new WorkspaceHierarchyLinks(_db);
        if (await links.NodeAsync(stored.Id) is not { } node || (node.ParentWorkspaceId is null && node.SubWorkspaceCount == 0))
            return;
        if (isPrivate && !stored.IsPrivate) WorkspaceHierarchyRules.EnsureCanBePrivate(node);
        if (!isActive && stored.IsActive) WorkspaceHierarchyRules.EnsureCanDeactivate(node);

        var parent = node.ParentWorkspaceId is { } parentId ? await links.NodeAsync(parentId) : null;
        if (isActive && !stored.IsActive) WorkspaceHierarchyRules.EnsureCanReactivate(parent?.IsActive);
        if (orgUnitId != stored.OrgUnitId)
            WorkspaceHierarchyRules.EnsureCanChangeUnit(
                node, orgUnitId, parent?.OrgUnitId, await links.SubWorkspaceUnitsAsync(node.Id), await links.LiveUnitsAsync());
    }

    // -------------------------------------------------------------------------
    // Dropdown helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns all non-deleted org units in tree-traversal order (parent before
    /// children, siblings sorted alphabetically) with Level and Code so the
    /// frontend can render a visually indented hierarchy.
    /// </summary>
    public async Task<IEnumerable<OrgUnitDropdownItemDto>> GetOrgUnitsForDropdownAsync()
    {
        try
        {
            var all = await _db.OrgUnits
                .Where(o => !o.IsDeleted)
                .Select(o => new { o.Id, o.Name, o.Code, o.Level, o.ParentId })
                .ToListAsync();

            var lookup = all.ToLookup(o => o.ParentId);
            var result = new List<OrgUnitDropdownItemDto>(all.Count);

            void Flatten(Guid? parentId)
            {
                foreach (var o in lookup[parentId].OrderBy(o => o.Name))
                {
                    result.Add(new OrgUnitDropdownItemDto
                    {
                        Id    = o.Id.ToString(),
                        Name  = o.Name,
                        Code  = o.Code,
                        Level = o.Level
                    });
                    Flatten(o.Id);
                }
            }

            Flatten(null);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving org units for dropdown");
            throw;
        }
    }

    /// <summary>
    /// Returns active users ordered by display name for use in the admin dropdown.
    /// </summary>
    public async Task<IEnumerable<UserDropdownItemDto>> GetActiveUsersForDropdownAsync()
    {
        try
        {
            return await _db.Users
                .Where(u => u.IsActive)
                .OrderBy(u => u.DisplayName ?? (u.FirstName + " " + u.LastName))
                .Select(u => new UserDropdownItemDto
                {
                    Id          = u.Id,
                    DisplayName = u.DisplayName ?? (u.FirstName + " " + u.LastName),
                    Email       = u.Email,
                    OrgUnitName = u.OrgUnitId == null
                        ? null
                        : _db.OrgUnits
                            .Where(o => o.Id == u.OrgUnitId)
                            .Select(o => o.Name)
                            .FirstOrDefault()
                })
                .ToListAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving active users for dropdown");
            throw;
        }
    }

    // -------------------------------------------------------------------------
    // Private helpers
    // -------------------------------------------------------------------------

    /// <summary>
    /// Populates <see cref="WorkspaceAdminDto.Email"/> and
    /// <see cref="WorkspaceAdminDto.OrgUnitName"/> by joining with the Users
    /// and OrgUnits tables.
    /// </summary>
    private async Task EnrichAdminDtosAsync(List<WorkspaceAdminDto> admins)
    {
        if (admins.Count == 0) return;

        var userIds = admins.Select(a => a.UserId).ToList();

        _logger.LogDebug("EnrichAdminDtosAsync: looking up {Count} user(s): {UserIds}",
            userIds.Count, string.Join(", ", userIds));

        var users = await _db.Users
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Email, u.OrgUnitId })
            .ToListAsync();

        _logger.LogDebug("EnrichAdminDtosAsync: found {FoundCount} of {RequestedCount} user(s)",
            users.Count, userIds.Count);

        var orgUnitIds = users
            .Where(u => u.OrgUnitId.HasValue)
            .Select(u => u.OrgUnitId!.Value)
            .Distinct()
            .ToList();

        var orgUnits = orgUnitIds.Count > 0
            ? await _db.OrgUnits
                .Where(o => orgUnitIds.Contains(o.Id))
                .Select(o => new { o.Id, o.Name })
                .ToDictionaryAsync(o => o.Id, o => o.Name)
            : new Dictionary<Guid, string>();

        _logger.LogDebug("EnrichAdminDtosAsync: resolved {OrgUnitCount} org unit(s)", orgUnits.Count);

        foreach (var admin in admins)
        {
            var user = users.FirstOrDefault(u => u.Id == admin.UserId);
            if (user is null)
            {
                _logger.LogWarning("EnrichAdminDtosAsync: user {UserId} not found in AspNetUsers", admin.UserId);
                continue;
            }

            admin.Email = user.Email ?? string.Empty;
            admin.OrgUnitName = user.OrgUnitId.HasValue && orgUnits.TryGetValue(user.OrgUnitId.Value, out var name)
                ? name
                : string.Empty;
        }
    }

    /// <summary>
    /// Populates <see cref="WorkspaceListDto.Admins"/> with admin name + department
    /// by looking up workspace admins and joining with Users/OrgUnits.
    /// </summary>
    private async Task EnrichListAdminsAsync(List<WorkspaceListDto> list)
    {
        if (list.Count == 0) return;

        var workspaceIds = list.Select(w => w.Id).ToList();

        // Get all workspace admins for the workspaces in question
        var admins = await _db.WorkspaceAdmins
            .Where(wa => workspaceIds.Contains(wa.WorkspaceId))
            .Select(wa => new { wa.WorkspaceId, wa.AdminUserId, wa.AdminUserName })
            .ToListAsync();

        var userIds = admins.Select(a => a.AdminUserId).Distinct().ToList();

        // Get user org unit mapping
        var users = await _db.Users
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.OrgUnitId })
            .ToListAsync();

        var orgUnitIds = users
            .Where(u => u.OrgUnitId.HasValue)
            .Select(u => u.OrgUnitId!.Value)
            .Distinct()
            .ToList();

        var orgUnits = orgUnitIds.Count > 0
            ? await _db.OrgUnits
                .Where(o => orgUnitIds.Contains(o.Id))
                .Select(o => new { o.Id, o.Name })
                .ToDictionaryAsync(o => o.Id, o => o.Name)
            : new Dictionary<Guid, string>();

        foreach (var dto in list)
        {
            dto.Admins = admins
                .Where(a => a.WorkspaceId == dto.Id)
                .Select(a =>
                {
                    var user = users.FirstOrDefault(u => u.Id == a.AdminUserId);
                    var dept = user?.OrgUnitId.HasValue == true && orgUnits.TryGetValue(user.OrgUnitId!.Value, out var name)
                        ? name
                        : string.Empty;
                    return new WorkspaceListAdminDto { Name = a.AdminUserName, Department = dept };
                })
                .ToList();
        }
    }

    // -------------------------------------------------------------------------
    // Private mapping helpers
    // -------------------------------------------------------------------------

    private static WorkspaceResponseDto ToResponseDto(Workspace w) => new()
    {
        Id               = w.Id,
        Title            = w.Title,
        OrganizationUnit = w.OrganizationUnit,
        OrgUnitId        = w.OrgUnitId,
        // StrategicPlanId / StrategicPlanName / StrategicPlans: WorkspaceStrategyLinks.FillAsync (ST-1).
        Admins           = w.Admins
                            .Select(a => new WorkspaceAdminDto { UserId = a.AdminUserId, UserName = a.AdminUserName })
                            .ToList(),
        Members          = w.Members
                            .Select(m => new WorkspaceMemberDto
                            {
                                UserId   = m.UserId,
                                UserName = m.UserName,
                                AddedAt  = m.AddedAt,
                            })
                            .ToList(),
        ProjectManagers  = w.ProjectManagers
                            .Select(p => new WorkspaceProjectManagerDto
                            {
                                UserId   = p.UserId,
                                UserName = p.UserName,
                                AddedAt  = p.AddedAt,
                            })
                            .ToList(),
        StrategicProjectApprovers = w.StrategicProjectApprovers
                            .OrderBy(a => a.Order)
                            .Select(a => new WorkspaceStrategicProjectApproverDto
                            {
                                UserId   = a.UserId,
                                UserName = a.UserName,
                                Order    = a.Order,
                                AddedAt  = a.AddedAt,
                            })
                            .ToList(),
        IsActive         = w.IsActive,
        IsPrivate        = w.IsPrivate,
        CreatedAt        = w.CreatedAt,
        UpdatedAt        = w.UpdatedAt
    };

    private static WorkspaceListDto ToListDto(Workspace w) => new()
    {
        Id               = w.Id,
        Title            = w.Title,
        OrganizationUnit = w.OrganizationUnit,
        AdminUserNames   = string.Join(", ", w.Admins.Select(a => a.AdminUserName)),
        IsActive         = w.IsActive,
        IsPrivate        = w.IsPrivate,
        CreatedAt        = w.CreatedAt
    };

    // -------------------------------------------------------------------------
    // Members CRUD
    // -------------------------------------------------------------------------

    /// <inheritdoc />
    public async Task<IEnumerable<WorkspaceMemberDto>> GetMembersAsync(Guid workspaceId)
    {
        var members = await _db.WorkspaceMembers
            .Where(m => m.WorkspaceId == workspaceId)
            .OrderBy(m => m.UserName)
            .Select(m => new WorkspaceMemberDto
            {
                UserId   = m.UserId,
                UserName = m.UserName,
                AddedAt  = m.AddedAt,
            })
            .ToListAsync();

        await EnrichMemberDtosAsync(members);
        return members;
    }

    /// <inheritdoc />
    public async Task<WorkspaceMemberDto?> AddMemberAsync(Guid workspaceId, AddWorkspaceMemberDto dto, string? addedByUserId)
    {
        var workspaceExists = await _db.Workspaces.AnyAsync(w => w.Id == workspaceId);
        if (!workspaceExists) return null;

        var alreadyExists = await _db.WorkspaceMembers
            .AnyAsync(m => m.WorkspaceId == workspaceId && m.UserId == dto.UserId);
        if (alreadyExists) return null;

        var member = new WorkspaceMember
        {
            WorkspaceId   = workspaceId,
            UserId        = dto.UserId,
            UserName      = dto.UserName,
            AddedAt       = DateTime.UtcNow,
            AddedByUserId = addedByUserId,
        };
        _db.WorkspaceMembers.Add(member);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Added user {UserId} to workspace {WorkspaceId}", dto.UserId, workspaceId);

        var result = new WorkspaceMemberDto
        {
            UserId   = member.UserId,
            UserName = member.UserName,
            AddedAt  = member.AddedAt,
        };
        await EnrichMemberDtosAsync(new List<WorkspaceMemberDto> { result });
        return result;
    }

    /// <inheritdoc />
    public async Task<bool> RemoveMemberAsync(Guid workspaceId, string userId)
    {
        var member = await _db.WorkspaceMembers
            .FirstOrDefaultAsync(m => m.WorkspaceId == workspaceId && m.UserId == userId);
        if (member is null) return false;

        _db.WorkspaceMembers.Remove(member);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Removed user {UserId} from workspace {WorkspaceId}", userId, workspaceId);
        return true;
    }

    /// <inheritdoc />
    public async Task<IEnumerable<AssignableUserDto>> GetAssignableUsersAsync(Guid workspaceId)
    {
        var adminIds = await _db.WorkspaceAdmins
            .Where(a => a.WorkspaceId == workspaceId)
            .Select(a => a.AdminUserId)
            .ToListAsync();

        var memberIds = await _db.WorkspaceMembers
            .Where(m => m.WorkspaceId == workspaceId)
            .Select(m => m.UserId)
            .ToListAsync();

        var pmIds = await _db.WorkspaceProjectManagers
            .Where(p => p.WorkspaceId == workspaceId)
            .Select(p => p.UserId)
            .ToListAsync();

        // Build userId → sources map so provenance survives the union.
        var sourcesByUserId = new Dictionary<string, List<string>>();
        foreach (var id in adminIds)
            (sourcesByUserId.TryGetValue(id, out var l) ? l : (sourcesByUserId[id] = new List<string>())).Add("Admin");
        foreach (var id in memberIds)
            (sourcesByUserId.TryGetValue(id, out var l) ? l : (sourcesByUserId[id] = new List<string>())).Add("Member");
        foreach (var id in pmIds)
            (sourcesByUserId.TryGetValue(id, out var l) ? l : (sourcesByUserId[id] = new List<string>())).Add("ProjectManager");

        if (sourcesByUserId.Count == 0)
            return Array.Empty<AssignableUserDto>();

        var allIds = sourcesByUserId.Keys.ToList();

        var users = await _db.Users
            .Where(u => allIds.Contains(u.Id) && u.IsActive)
            .Select(u => new
            {
                u.Id,
                u.FirstName,
                u.LastName,
                u.Email,
                u.OrgUnitId,
            })
            .ToListAsync();

        var orgUnitIds = users.Where(u => u.OrgUnitId.HasValue).Select(u => u.OrgUnitId!.Value).Distinct().ToList();
        var orgUnitNames = orgUnitIds.Count > 0
            ? await _db.OrgUnits
                .Where(o => orgUnitIds.Contains(o.Id))
                .Select(o => new { o.Id, o.Name })
                .ToDictionaryAsync(o => o.Id, o => o.Name)
            : new Dictionary<Guid, string>();

        return users
            .Select(u => new AssignableUserDto
            {
                UserId      = u.Id,
                UserName    = (u.FirstName + " " + u.LastName).Trim(),
                Email       = u.Email ?? string.Empty,
                OrgUnitName = u.OrgUnitId.HasValue && orgUnitNames.TryGetValue(u.OrgUnitId.Value, out var name) ? name : null,
                Sources     = sourcesByUserId[u.Id],
            })
            .OrderBy(u => u.UserName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<AddMembersFromOrgUnitResultDto?> AddMembersFromOrgUnitAsync(
        Guid workspaceId, Guid orgUnitId, string? addedByUserId)
    {
        var workspaceExists = await _db.Workspaces.AnyAsync(w => w.Id == workspaceId);
        if (!workspaceExists) return null;

        var orgUnitExists = await _db.OrgUnits.AnyAsync(o => o.Id == orgUnitId);
        if (!orgUnitExists) return null;

        // Active users in this org unit (does not include the workspace's admins —
        // those are tracked separately and intentionally not auto-added as members).
        var candidateUsers = await _db.Users
            .Where(u => u.OrgUnitId == orgUnitId && u.IsActive)
            .Select(u => new { u.Id, FullName = u.FirstName + " " + u.LastName })
            .ToListAsync();

        if (candidateUsers.Count == 0)
        {
            return new AddMembersFromOrgUnitResultDto
            {
                Added                  = new List<WorkspaceMemberDto>(),
                SkippedAlreadyMembers  = 0,
                TotalUsersInOrgUnit    = 0,
            };
        }

        var candidateIds = candidateUsers.Select(u => u.Id).ToList();
        var existingMemberIds = await _db.WorkspaceMembers
            .Where(m => m.WorkspaceId == workspaceId && candidateIds.Contains(m.UserId))
            .Select(m => m.UserId)
            .ToListAsync();

        var existingSet = new HashSet<string>(existingMemberIds, StringComparer.Ordinal);
        var now = DateTime.UtcNow;

        var newMembers = candidateUsers
            .Where(u => !existingSet.Contains(u.Id))
            .Select(u => new WorkspaceMember
            {
                WorkspaceId   = workspaceId,
                UserId        = u.Id,
                UserName      = u.FullName.Trim(),
                AddedAt       = now,
                AddedByUserId = addedByUserId,
            })
            .ToList();

        if (newMembers.Count > 0)
        {
            _db.WorkspaceMembers.AddRange(newMembers);
            await _db.SaveChangesAsync();
        }

        _logger.LogInformation(
            "Bulk-added {Added} members from org unit {OrgUnitId} to workspace {WorkspaceId} " +
            "(skipped {Skipped} already-members out of {Total} users in unit).",
            newMembers.Count, orgUnitId, workspaceId, existingSet.Count, candidateUsers.Count);

        var addedDtos = newMembers.Select(m => new WorkspaceMemberDto
        {
            UserId   = m.UserId,
            UserName = m.UserName,
            AddedAt  = m.AddedAt,
        }).ToList();

        await EnrichMemberDtosAsync(addedDtos);

        return new AddMembersFromOrgUnitResultDto
        {
            Added                  = addedDtos,
            SkippedAlreadyMembers  = existingSet.Count,
            TotalUsersInOrgUnit    = candidateUsers.Count,
        };
    }

    /// <inheritdoc />
    public async Task<WorkspaceResponseDto?> SetStrategyAsync(Guid workspaceId, Guid? strategicPlanId)
    {
        // WO-2026-15 ST-1: kept for one release as "replace the list with this one plan or none".
        if (await SetStrategiesAsync(workspaceId, strategicPlanId is { } planId ? new[] { planId } : Array.Empty<Guid>()) is null)
            return null;

        _logger.LogInformation("Workspace {WorkspaceId} strategic plans set to {StrategicPlanId} (single-plan route)",
            workspaceId, strategicPlanId);
        return await GetWorkspaceByIdAsync(workspaceId);
    }

    /// <inheritdoc />
    public async Task<List<WorkspaceStrategicPlanDto>?> GetStrategiesAsync(Guid workspaceId, CancellationToken ct = default)
    {
        // The link table has no query filter: the workspace first, at workspace level (P-2).
        var visible = await _db.Workspaces.WhereWorkspaceLevelVisibleTo(_db.CurrentUserId)
            .AnyAsync(w => w.Id == workspaceId, ct);
        if (!visible) return null;
        return await new WorkspaceStrategyLinks(_db).GetAsync(workspaceId, ct);
    }

    /// <inheritdoc />
    public async Task<List<WorkspaceStrategicPlanDto>?> SetStrategiesAsync(
        Guid workspaceId, IReadOnlyCollection<Guid> strategicPlanIds, CancellationToken ct = default)
    {
        var visible = await _db.Workspaces.WhereWorkspaceLevelVisibleTo(_db.CurrentUserId)
            .AnyAsync(w => w.Id == workspaceId, ct);
        if (!visible) return null;

        var links = new WorkspaceStrategyLinks(_db);
        await links.ReplaceAsync(workspaceId, strategicPlanIds, _db.CurrentUserId, ct);
        _logger.LogInformation("Workspace {WorkspaceId} strategic plans set ({Count})", workspaceId, strategicPlanIds.Count);
        return await links.GetAsync(workspaceId, ct);
    }

    /// <inheritdoc />
    public async Task<IEnumerable<StrategicPlanDropdownItemDto>> GetStrategicPlansForDropdownAsync()
    {
        return await _db.StrategicPlans
            .OrderByDescending(p => p.StartYear)
            .ThenBy(p => p.Name)
            .Select(p => new StrategicPlanDropdownItemDto
            {
                Id          = p.Id,
                Name        = p.Name,
                OrgUnitId   = p.OrgUnitId,
                OrgUnitName = p.OrgUnit != null ? p.OrgUnit.Name : string.Empty,
                StartYear   = p.StartYear,
                EndYear     = p.StartYear + p.DurationYears - 1,
                Status      = p.Status.ToString(),
            })
            .ToListAsync();
    }

    private async Task EnrichMemberDtosAsync(List<WorkspaceMemberDto> members)
    {
        if (members.Count == 0) return;

        var userIds = members.Select(m => m.UserId).ToList();
        var users = await _db.Users
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Email, u.OrgUnitId })
            .ToListAsync();

        var orgUnitIds = users
            .Where(u => u.OrgUnitId.HasValue)
            .Select(u => u.OrgUnitId!.Value)
            .Distinct()
            .ToList();

        var orgUnits = orgUnitIds.Count > 0
            ? await _db.OrgUnits
                .Where(o => orgUnitIds.Contains(o.Id))
                .Select(o => new { o.Id, o.Name })
                .ToDictionaryAsync(o => o.Id, o => o.Name)
            : new Dictionary<Guid, string>();

        foreach (var m in members)
        {
            var u = users.FirstOrDefault(x => x.Id == m.UserId);
            if (u is null) continue;
            m.Email       = u.Email ?? string.Empty;
            m.OrgUnitName = u.OrgUnitId.HasValue && orgUnits.TryGetValue(u.OrgUnitId.Value, out var name)
                ? name : string.Empty;
        }
    }

    // -------------------------------------------------------------------------
    // Project Managers CRUD
    // -------------------------------------------------------------------------

    /// <inheritdoc />
    public async Task<IEnumerable<WorkspaceProjectManagerDto>> GetProjectManagersAsync(Guid workspaceId)
    {
        var rows = await _db.WorkspaceProjectManagers
            .Where(p => p.WorkspaceId == workspaceId)
            .OrderBy(p => p.UserName)
            .Select(p => new WorkspaceProjectManagerDto
            {
                UserId   = p.UserId,
                UserName = p.UserName,
                AddedAt  = p.AddedAt,
            })
            .ToListAsync();

        await EnrichProjectManagerDtosAsync(rows);
        return rows;
    }

    /// <inheritdoc />
    public async Task<WorkspaceProjectManagerDto?> AddProjectManagerAsync(
        Guid workspaceId, AddWorkspaceProjectManagerDto dto, string? addedByUserId)
    {
        var workspaceExists = await _db.Workspaces.AnyAsync(w => w.Id == workspaceId);
        if (!workspaceExists) return null;

        var user = await RequireActiveUserAsync(dto.UserId);   // WO-2026-11 P-2b (fix 5)

        var alreadyExists = await _db.WorkspaceProjectManagers
            .AnyAsync(p => p.WorkspaceId == workspaceId && p.UserId == dto.UserId);
        if (alreadyExists) return null;

        var row = new WorkspaceProjectManager
        {
            WorkspaceId   = workspaceId,
            UserId        = user.Id,
            UserName      = string.IsNullOrWhiteSpace(dto.UserName) ? user.Name : dto.UserName,
            AddedAt       = DateTime.UtcNow,
            AddedByUserId = addedByUserId,
        };
        _db.WorkspaceProjectManagers.Add(row);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Added PM {UserId} to workspace {WorkspaceId}", dto.UserId, workspaceId);

        try
        {
            await _roleManagementService.AssignUsersToRoleAsync(
                new AssignUsersToRoleDto
                {
                    RoleName = AppRoles.ProjectManager,
                    UserIds  = new List<string> { dto.UserId },
                },
                addedByUserId ?? "system");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Failed to assign Project Manager role to {UserId} when adding to workspace {WorkspaceId}",
                dto.UserId, workspaceId);
        }

        var result = new WorkspaceProjectManagerDto
        {
            UserId   = row.UserId,
            UserName = row.UserName,
            AddedAt  = row.AddedAt,
        };
        await EnrichProjectManagerDtosAsync(new List<WorkspaceProjectManagerDto> { result });
        return result;
    }

    /// <inheritdoc />
    public async Task<bool> RemoveProjectManagerAsync(Guid workspaceId, string userId)
    {
        var row = await _db.WorkspaceProjectManagers
            .FirstOrDefaultAsync(p => p.WorkspaceId == workspaceId && p.UserId == userId);
        if (row is null) return false;

        _db.WorkspaceProjectManagers.Remove(row);
        await _db.SaveChangesAsync();

        _logger.LogInformation("Removed PM {UserId} from workspace {WorkspaceId}", userId, workspaceId);
        return true;
    }

    /// <inheritdoc />
    public Task<bool> IsProjectManagerAsync(Guid workspaceId, string userId)
        => _db.WorkspaceProjectManagers
            .AnyAsync(p => p.WorkspaceId == workspaceId && p.UserId == userId);

    private async Task EnrichProjectManagerDtosAsync(List<WorkspaceProjectManagerDto> rows)
    {
        if (rows.Count == 0) return;

        var userIds = rows.Select(r => r.UserId).ToList();
        var users = await _db.Users
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Email, u.OrgUnitId })
            .ToListAsync();

        var orgUnitIds = users
            .Where(u => u.OrgUnitId.HasValue)
            .Select(u => u.OrgUnitId!.Value)
            .Distinct()
            .ToList();

        var orgUnits = orgUnitIds.Count > 0
            ? await _db.OrgUnits
                .Where(o => orgUnitIds.Contains(o.Id))
                .Select(o => new { o.Id, o.Name })
                .ToDictionaryAsync(o => o.Id, o => o.Name)
            : new Dictionary<Guid, string>();

        foreach (var r in rows)
        {
            var u = users.FirstOrDefault(x => x.Id == r.UserId);
            if (u is null) continue;
            r.Email       = u.Email ?? string.Empty;
            r.OrgUnitName = u.OrgUnitId.HasValue && orgUnits.TryGetValue(u.OrgUnitId.Value, out var name)
                ? name : string.Empty;
        }
    }

    // -------------------------------------------------------------------------
    // Strategic Project Approvers CRUD
    // -------------------------------------------------------------------------

    /// <inheritdoc />
    public async Task<IEnumerable<WorkspaceStrategicProjectApproverDto>> GetStrategicProjectApproversAsync(Guid workspaceId)
    {
        var rows = await _db.WorkspaceStrategicProjectApprovers
            .Where(a => a.WorkspaceId == workspaceId)
            .OrderBy(a => a.Order)
            .Select(a => new WorkspaceStrategicProjectApproverDto
            {
                UserId   = a.UserId,
                UserName = a.UserName,
                Order    = a.Order,
                AddedAt  = a.AddedAt,
            })
            .ToListAsync();

        await EnrichStrategicApproverDtosAsync(rows);
        return rows;
    }

    /// <inheritdoc />
    public async Task<WorkspaceStrategicProjectApproverDto?> AddStrategicProjectApproverAsync(
        Guid workspaceId, AddWorkspaceStrategicProjectApproverDto dto, string? addedByUserId)
    {
        var workspaceExists = await _db.Workspaces.AnyAsync(w => w.Id == workspaceId);
        if (!workspaceExists) return null;

        var user = await RequireActiveUserAsync(dto.UserId);   // WO-2026-11 P-2b (fix 5)

        var alreadyExists = await _db.WorkspaceStrategicProjectApprovers
            .AnyAsync(a => a.WorkspaceId == workspaceId && a.UserId == dto.UserId);
        if (alreadyExists) return null;

        // Append at the end of the chain.
        var maxOrder = await _db.WorkspaceStrategicProjectApprovers
            .Where(a => a.WorkspaceId == workspaceId)
            .Select(a => (int?)a.Order)
            .MaxAsync() ?? 0;

        var row = new WorkspaceStrategicProjectApprover
        {
            WorkspaceId   = workspaceId,
            UserId        = user.Id,
            UserName      = string.IsNullOrWhiteSpace(dto.UserName) ? user.Name : dto.UserName,
            Order         = maxOrder + 1,
            AddedAt       = DateTime.UtcNow,
            AddedByUserId = addedByUserId,
        };
        _db.WorkspaceStrategicProjectApprovers.Add(row);
        await _db.SaveChangesAsync();

        _logger.LogInformation(
            "Added strategic-project approver {UserId} at order {Order} for workspace {WorkspaceId}",
            dto.UserId, row.Order, workspaceId);

        var result = new WorkspaceStrategicProjectApproverDto
        {
            UserId   = row.UserId,
            UserName = row.UserName,
            Order    = row.Order,
            AddedAt  = row.AddedAt,
        };
        await EnrichStrategicApproverDtosAsync(new List<WorkspaceStrategicProjectApproverDto> { result });
        return result;
    }

    /// <inheritdoc />
    public async Task<bool> RemoveStrategicProjectApproverAsync(Guid workspaceId, string userId)
    {
        var row = await _db.WorkspaceStrategicProjectApprovers
            .FirstOrDefaultAsync(a => a.WorkspaceId == workspaceId && a.UserId == userId);
        if (row is null) return false;

        _db.WorkspaceStrategicProjectApprovers.Remove(row);

        // Re-densify Order on the remaining rows.
        var remaining = await _db.WorkspaceStrategicProjectApprovers
            .Where(a => a.WorkspaceId == workspaceId && a.UserId != userId)
            .OrderBy(a => a.Order)
            .ToListAsync();
        for (var i = 0; i < remaining.Count; i++)
            remaining[i].Order = i + 1;

        await _db.SaveChangesAsync();

        _logger.LogInformation(
            "Removed strategic-project approver {UserId} from workspace {WorkspaceId} (chain re-densified)",
            userId, workspaceId);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> ReorderStrategicProjectApproversAsync(
        Guid workspaceId, List<string> orderedUserIds)
    {
        var workspaceExists = await _db.Workspaces.AnyAsync(w => w.Id == workspaceId);
        if (!workspaceExists) return false;

        var rows = await _db.WorkspaceStrategicProjectApprovers
            .Where(a => a.WorkspaceId == workspaceId)
            .ToListAsync();

        // Reject if the payload doesn't cover the existing chain exactly.
        var existingIds = rows.Select(r => r.UserId).ToHashSet();
        if (orderedUserIds.Count != existingIds.Count
            || !orderedUserIds.All(id => existingIds.Contains(id)))
            return false;

        for (var i = 0; i < orderedUserIds.Count; i++)
        {
            var row = rows.First(r => r.UserId == orderedUserIds[i]);
            row.Order = i + 1;
        }

        await _db.SaveChangesAsync();
        _logger.LogInformation(
            "Reordered strategic-project approver chain for workspace {WorkspaceId} ({Count} entries)",
            workspaceId, orderedUserIds.Count);
        return true;
    }

    private async Task EnrichStrategicApproverDtosAsync(List<WorkspaceStrategicProjectApproverDto> rows)
    {
        if (rows.Count == 0) return;

        var userIds = rows.Select(r => r.UserId).ToList();
        var users = await _db.Users
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Email, u.OrgUnitId })
            .ToListAsync();

        var orgUnitIds = users
            .Where(u => u.OrgUnitId.HasValue)
            .Select(u => u.OrgUnitId!.Value)
            .Distinct()
            .ToList();

        var orgUnits = orgUnitIds.Count > 0
            ? await _db.OrgUnits
                .Where(o => orgUnitIds.Contains(o.Id))
                .Select(o => new { o.Id, o.Name })
                .ToDictionaryAsync(o => o.Id, o => o.Name)
            : new Dictionary<Guid, string>();

        foreach (var r in rows)
        {
            var u = users.FirstOrDefault(x => x.Id == r.UserId);
            if (u is null) continue;
            r.Email       = u.Email ?? string.Empty;
            r.OrgUnitName = u.OrgUnitId.HasValue && orgUnits.TryGetValue(u.OrgUnitId.Value, out var name)
                ? name : string.Empty;
        }
    }
}
