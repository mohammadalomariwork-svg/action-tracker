using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Calendars;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Documents;
using ActionTracker.Application.Features.ProjectDecisions.DTOs;
using ActionTracker.Application.Features.ProjectDecisions.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Workflow.Interfaces;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ActionTracker.Application.Features.ProjectDecisions.Services;

/// <inheritdoc />
/// <remarks>
/// Visibility comes from the query filters on <see cref="Project"/>, <see cref="Milestone"/> and
/// <see cref="ProjectDecision"/>: a deleted or hidden project and its decisions are not found.
/// <c>IgnoreQueryFilters()</c> is used only to reach deleted decisions (the deleted list, restore,
/// the code sequence), each time with <c>WhereWorkspaceVisibleTo</c> re-applied. Rights come from
/// <see cref="IProjectAccessService"/>; the state rules from <see cref="ProjectDecisionRules"/>.
/// The order of the answers: 404 (hidden) → 409 (decided / withdrawn, every role) → 403 (no
/// right) → 409 (closed project) → 400 (the values).
/// </remarks>
public class ProjectDecisionService : IProjectDecisionService
{
    public const string CodePrefix = "DEC-";
    public const string NeededByField = "Needed by";

    public const string ChangedMeanwhileMessage =
        "This decision was changed by someone else at the same time. Reload it and try again.";

    private readonly IAppDbContext _db;
    private readonly IWorkCalendarService _calendars;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ProjectDecisionService> _logger;
    private readonly PortfolioOptions _options;
    private readonly TimeProvider _clock;
    private readonly IProjectAccessService _access;

    public ProjectDecisionService(
        IAppDbContext db,
        IWorkCalendarService calendars,
        IServiceScopeFactory scopeFactory,
        ILogger<ProjectDecisionService> logger,
        IOptions<PortfolioOptions> options,
        TimeProvider? clock = null)
    {
        _db           = db;
        _calendars    = calendars;
        _scopeFactory = scopeFactory;
        _logger       = logger;
        _options      = options.Value;
        _clock        = clock ?? TimeProvider.System;
        _access       = new ProjectAccessService(db);
    }

    private DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;
    private int OldAfterDays => _options.EffectiveDecisionOldAfterDays;

    // ── Read ─────────────────────────────────────────────────────────────────

    public async Task<ProjectDecisionListDto> GetListAsync(Guid projectId, string? status, bool deleted, CancellationToken ct = default)
    {
        var access = await VisibleAsync(projectId);
        var filter = ParseStatus(status);

        IQueryable<ProjectDecision> query;
        if (deleted)
        {
            await _access.EnsureCanManageAsync(projectId);
            query = _db.ProjectDecisions.IgnoreQueryFilters().WhereWorkspaceVisibleTo(_db)
                .Where(d => d.IsDeleted && d.ProjectId == projectId);
        }
        else
        {
            query = _db.ProjectDecisions.Where(d => d.ProjectId == projectId);
        }
        if (filter is { } s) query = query.Where(d => d.Status == s);

        return new ProjectDecisionListDto
        {
            ProjectId    = projectId,
            Items        = Order(await ToDtosAsync(query, ct)),
            CanRaise     = ProjectDecisionRules.CanRaise(access),
            ClosedReason = access.CanManage ? ProjectDecisionRules.ClosedReason(access.Status) : null,
            OldAfterDays = OldAfterDays,
        };
    }

    public async Task<ProjectDecisionDto> GetAsync(Guid projectId, Guid decisionId, CancellationToken ct = default)
    {
        await VisibleAsync(projectId);
        var items = await ToDtosAsync(_db.ProjectDecisions.Where(d => d.Id == decisionId && d.ProjectId == projectId), ct);
        return items.FirstOrDefault() ?? throw NotFound(decisionId);
    }

    public async Task<ProjectDecisionStatsDto> GetStatsAsync(Guid projectId, CancellationToken ct = default)
    {
        await VisibleAsync(projectId);
        var query = _db.ProjectDecisions.AsNoTracking().Where(d => d.ProjectId == projectId);
        var byStatus = await query.GroupBy(d => d.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        int Count(ProjectDecisionStatus s) => byStatus.FirstOrDefault(x => x.Status == s)?.Count ?? 0;

        var today = UtcNow.Date;
        return new ProjectDecisionStatsDto
        {
            ProjectId      = projectId,
            Total          = byStatus.Sum(x => x.Count),
            Pending        = Count(ProjectDecisionStatus.Pending),
            Decided        = Count(ProjectDecisionStatus.Decided),
            Withdrawn      = Count(ProjectDecisionStatus.Withdrawn),
            OldPending     = await query.CountAsync(DecisionRules.OldPredicate(today, OldAfterDays), ct),
            OverduePending = await query.CountAsync(DecisionRules.OverduePredicate(today), ct),
            OldAfterDays   = OldAfterDays,
        };
    }

    public async Task<List<DecisionOwnerOptionDto>> GetOwnerCandidatesAsync(Guid projectId, CancellationToken ct = default)
    {
        var access = await _access.EnsureCanManageAsync(projectId);
        var links = await DecisionPeople.OwnerCandidatesAsync(_db, projectId, access.WorkspaceId, access.WorkspaceLevel, ct);
        if (links.Count == 0) return new List<DecisionOwnerOptionDto>();

        var ids = links.Keys.ToList();
        var users = await _db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.Email })
            .ToListAsync(ct);
        return users
            .Select(u => new DecisionOwnerOptionDto
            {
                UserId   = u.Id,
                FullName = PersonName(u.DisplayName, u.FirstName, u.LastName, u.Email),
                Email    = u.Email,
                Links    = links[u.Id],
            })
            .OrderBy(o => o.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<List<ProjectDecisionDto>> GetMineAsync(string userId, CancellationToken ct = default) =>
        Order(await ToDtosAsync(
            _db.ProjectDecisions.Where(d => d.DecisionOwnerUserId == userId && d.Status == ProjectDecisionStatus.Pending), ct));

    // ── Write ────────────────────────────────────────────────────────────────

    public async Task<ProjectDecisionDto> CreateAsync(
        Guid projectId, CreateProjectDecisionDto dto, string userId, CancellationToken ct = default)
    {
        var access = await _access.EnsureCanManageAsync(projectId);
        ProjectDecisionRules.EnsureOpen(access.Status);
        ProjectDecisionFieldRules.EnsureValid(dto.Title, dto.Description, dto.ImpactIfLate, dto.DecisionOwnerUserId);
        var owner = await EnsureOwnerAsync(access, dto.DecisionOwnerUserId, ct);
        if (dto.MilestoneId is { } milestoneId) await EnsureMilestoneAsync(projectId, milestoneId, ct);
        await _calendars.EnsureWorkingDaysAsync(access.WorkspaceId, new[]
        {
            WorkingDateCheck.New(NeededByField, dto.NeededByDate),
        }, ct);

        var now = UtcNow;
        var decision = new ProjectDecision
        {
            Id                  = Guid.NewGuid(),
            ProjectId           = projectId,
            Title               = dto.Title.Trim(),
            Description         = Clean(dto.Description),
            ImpactIfLate        = Clean(dto.ImpactIfLate),
            NeededByDate        = DateOnlyUtc(dto.NeededByDate),
            MilestoneId         = dto.MilestoneId,
            DecisionOwnerUserId = owner,
            Status              = ProjectDecisionStatus.Pending,
            RaisedByUserId      = userId,
            RaisedAt            = now,
            CreatedAt           = now,
        };
        await SaveNewAsync(decision, ct);

        _logger.LogInformation("Decision {Code} ({DecisionId}) raised on Project {ProjectId} by {UserId}",
            decision.DecisionCode, decision.Id, projectId, userId);
        QueueNotification(h => h.NotifyDecisionRaisedAsync(decision.Id, userId), decision.Id);
        return await LoadDtoAsync(projectId, decision.Id, ct);
    }

    public async Task<ProjectDecisionDto> UpdateAsync(
        Guid projectId, Guid decisionId, UpdateProjectDecisionDto dto, string userId, CancellationToken ct = default)
    {
        var (decision, access) = await LoadForManagerAsync(projectId, decisionId, ct);
        ProjectDecisionRules.EnsureOpen(access.Status);
        ProjectDecisionFieldRules.EnsureValid(dto.Title, dto.Description, dto.ImpactIfLate, dto.DecisionOwnerUserId);

        // Only a change is checked (a person who has since left the project does not block other edits).
        var ownerChanged = !string.Equals(dto.DecisionOwnerUserId.Trim(), decision.DecisionOwnerUserId, StringComparison.OrdinalIgnoreCase);
        var owner = ownerChanged ? await EnsureOwnerAsync(access, dto.DecisionOwnerUserId, ct) : decision.DecisionOwnerUserId;
        if (dto.MilestoneId is { } milestoneId && milestoneId != decision.MilestoneId)
            await EnsureMilestoneAsync(projectId, milestoneId, ct);
        await _calendars.EnsureWorkingDaysAsync(access.WorkspaceId, new[]
        {
            WorkingDateCheck.Changed(NeededByField, dto.NeededByDate, decision.NeededByDate),
        }, ct);

        decision.Title               = dto.Title.Trim();
        decision.Description         = Clean(dto.Description);
        decision.ImpactIfLate        = Clean(dto.ImpactIfLate);
        decision.NeededByDate        = DateOnlyUtc(dto.NeededByDate);
        decision.MilestoneId         = dto.MilestoneId;
        decision.DecisionOwnerUserId = owner;
        decision.UpdatedAt           = UtcNow;
        await SaveStateAsync(decision, ct);

        _logger.LogInformation("Decision {DecisionId} of Project {ProjectId} edited by {UserId}", decisionId, projectId, userId);
        if (ownerChanged)
            QueueNotification(h => h.NotifyDecisionRaisedAsync(decision.Id, userId), decision.Id);
        return await LoadDtoAsync(projectId, decision.Id, ct);
    }

    public async Task<ProjectDecisionDto> WithdrawAsync(Guid projectId, Guid decisionId, string userId, CancellationToken ct = default)
    {
        // Allowed in every project status (owner's F-3 go-ahead, change 2).
        var (decision, _) = await LoadForManagerAsync(projectId, decisionId, ct);

        var now = UtcNow;
        decision.Status            = ProjectDecisionStatus.Withdrawn;
        decision.WithdrawnByUserId = userId;
        decision.WithdrawnAt       = now;
        decision.UpdatedAt         = now;
        await SaveStateAsync(decision, ct);

        _logger.LogInformation("Decision {DecisionId} of Project {ProjectId} withdrawn by {UserId}", decisionId, projectId, userId);
        QueueNotification(h => h.NotifyDecisionWithdrawnAsync(decision.Id), decision.Id);
        return await LoadDtoAsync(projectId, decision.Id, ct);
    }

    public async Task<ProjectDecisionDto> DecideAsync(
        Guid projectId, Guid decisionId, DecideProjectDecisionDto dto, string userId, CancellationToken ct = default)
    {
        // Allowed in every project status (owner's F-3 go-ahead, change 2).
        await VisibleAsync(projectId);
        var decision = await _db.ProjectDecisions
            .FirstOrDefaultAsync(d => d.Id == decisionId && d.ProjectId == projectId, ct)
            ?? throw NotFound(decisionId);
        ProjectDecisionRules.EnsurePending(decision.Status);
        await _access.EnsureCanDecideAsync(projectId, decision.DecisionOwnerUserId);
        ProjectDecisionFieldRules.EnsureDecisionText(dto.DecisionText);

        var now = UtcNow;
        decision.Status          = ProjectDecisionStatus.Decided;
        decision.DecisionText    = dto.DecisionText.Trim();
        decision.DecidedByUserId = userId;
        decision.DecidedAt       = now;
        decision.UpdatedAt       = now;
        await SaveStateAsync(decision, ct);

        _logger.LogInformation("Decision {DecisionId} of Project {ProjectId} decided by {UserId}", decisionId, projectId, userId);
        QueueNotification(h => h.NotifyDecisionDecidedAsync(decision.Id), decision.Id);
        return await LoadDtoAsync(projectId, decision.Id, ct);
    }

    public async Task DeleteAsync(Guid projectId, Guid decisionId, string userId, CancellationToken ct = default)
    {
        var (decision, access) = await LoadForManagerAsync(projectId, decisionId, ct);
        ProjectDecisionRules.EnsureOpen(access.Status);

        decision.IsDeleted = true;
        decision.UpdatedAt = UtcNow;
        await SaveStateAsync(decision, ct);

        _logger.LogInformation("Decision {DecisionId} of Project {ProjectId} deleted by {UserId}", decisionId, projectId, userId);
    }

    public async Task<ProjectDecisionDto> RestoreAsync(Guid projectId, Guid decisionId, string userId, CancellationToken ct = default)
    {
        var access = await _access.EnsureCanManageAsync(projectId);
        var decision = await _db.ProjectDecisions.IgnoreQueryFilters().WhereWorkspaceVisibleTo(_db)
            .FirstOrDefaultAsync(d => d.Id == decisionId && d.ProjectId == projectId && d.IsDeleted, ct)
            ?? throw NotFound(decisionId);
        ProjectDecisionRules.EnsureOpen(access.Status);

        decision.IsDeleted = false;
        decision.UpdatedAt = UtcNow;
        await SaveStateAsync(decision, ct);

        _logger.LogInformation("Decision {DecisionId} of Project {ProjectId} restored by {UserId}", decisionId, projectId, userId);
        return await LoadDtoAsync(projectId, decision.Id, ct);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>The caller's access to a project they can see; 404 otherwise.</summary>
    private async Task<ProjectAccess> VisibleAsync(Guid projectId) =>
        await _access.GetAsync(projectId) ?? throw new KeyNotFoundException($"Project {projectId} not found.");

    private static KeyNotFoundException NotFound(Guid decisionId) => new($"Decision {decisionId} not found.");

    /// <summary>
    /// A live decision of the project, tracked, for a manager's write: 404 when hidden, 409 when it
    /// is decided or withdrawn (every role — checked before the right, so the answer is the same
    /// for everyone), 403 without the right to manage the project.
    /// </summary>
    private async Task<(ProjectDecision Decision, ProjectAccess Access)> LoadForManagerAsync(
        Guid projectId, Guid decisionId, CancellationToken ct)
    {
        await VisibleAsync(projectId);
        var decision = await _db.ProjectDecisions
            .FirstOrDefaultAsync(d => d.Id == decisionId && d.ProjectId == projectId, ct)
            ?? throw NotFound(decisionId);
        ProjectDecisionRules.EnsurePending(decision.Status);
        var access = await _access.EnsureCanManageAsync(projectId);
        return (decision, access);
    }

    /// <summary>The decision owner must already see the project (Q7); returns the stored user id.</summary>
    private async Task<string> EnsureOwnerAsync(ProjectAccess access, string ownerUserId, CancellationToken ct)
    {
        var candidates = await DecisionPeople.OwnerCandidatesAsync(_db, access.ProjectId, access.WorkspaceId, access.WorkspaceLevel, ct);
        var wanted = ownerUserId.Trim();
        return candidates.Keys.FirstOrDefault(k => string.Equals(k, wanted, StringComparison.OrdinalIgnoreCase))
            ?? throw new ProjectRuleViolationException(access.WorkspaceLevel
                ? ProjectDecisionRules.OwnerMustSeeProject
                : ProjectDecisionRules.OwnerMustBeProjectPerson);
    }

    /// <summary>A live milestone of the same project (through the query filter); 400 otherwise.</summary>
    private async Task EnsureMilestoneAsync(Guid projectId, Guid milestoneId, CancellationToken ct)
    {
        if (!await _db.Milestones.AsNoTracking().AnyAsync(m => m.Id == milestoneId && m.ProjectId == projectId, ct))
            throw new ProjectRuleViolationException(ProjectDecisionRules.MilestoneOfThisProject);
    }

    /// <summary>
    /// Inserts with the next DEC-NNN. Two raises at the same moment can pick the same number; the
    /// unique index refuses the second, which takes the next number and saves once more.
    /// </summary>
    private async Task SaveNewAsync(ProjectDecision decision, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            decision.DecisionCode = await NextCodeAsync(decision.ProjectId, ct);
            _db.ProjectDecisions.Add(decision);
            try
            {
                await _db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException) when (attempt < 3)
            {
                _db.ProjectDecisions.Remove(decision);   // still Added: this detaches it
                var taken = await _db.ProjectDecisions.IgnoreQueryFilters().WhereWorkspaceVisibleTo(_db)
                    .AnyAsync(d => d.ProjectId == decision.ProjectId && d.DecisionCode == decision.DecisionCode, ct);
                if (!taken) throw;
            }
        }
    }

    /// <summary>The next DEC-NNN of the project, counting deleted decisions too (a code is never reused).</summary>
    private async Task<string> NextCodeAsync(Guid projectId, CancellationToken ct)
    {
        var codes = await _db.ProjectDecisions.IgnoreQueryFilters().WhereWorkspaceVisibleTo(_db)
            .Where(d => d.ProjectId == projectId)
            .Select(d => d.DecisionCode)
            .ToListAsync(ct);
        var next = codes
            .Select(c => c.StartsWith(CodePrefix, StringComparison.Ordinal) && int.TryParse(c[CodePrefix.Length..], out var n) ? n : 0)
            .DefaultIfEmpty(0)
            .Max() + 1;
        return $"{CodePrefix}{next:D3}";
    }

    /// <summary>
    /// Saves a change of state. <see cref="ProjectDecision.Status"/> and <see cref="ProjectDecision.IsDeleted"/>
    /// are concurrency tokens: when someone decided, withdrew or deleted the decision since it was
    /// read, nothing is written and the answer is that decision's current state (404 / 409).
    /// </summary>
    private async Task SaveStateAsync(ProjectDecision decision, CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            var current = await _db.ProjectDecisions.AsNoTracking()
                .Where(d => d.Id == decision.Id)
                .Select(d => (ProjectDecisionStatus?)d.Status)
                .FirstOrDefaultAsync(ct);
            if (current is null) throw NotFound(decision.Id);
            if (current != ProjectDecisionStatus.Pending) throw new ProjectDecisionLockedException(current.Value);
            throw new ProjectRuleConflictException(ChangedMeanwhileMessage);
        }
    }

    private static ProjectDecisionStatus? ParseStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return null;
        // Exactly one name (any case): Enum.TryParse would also take numbers and "Pending,Decided".
        var name = Enum.GetNames<ProjectDecisionStatus>()
            .FirstOrDefault(n => string.Equals(n, status.Trim(), StringComparison.OrdinalIgnoreCase));
        return name is not null
            ? Enum.Parse<ProjectDecisionStatus>(name)
            : throw new ArgumentException("Status must be Pending, Decided or Withdrawn.");
    }

    private async Task<ProjectDecisionDto> LoadDtoAsync(Guid projectId, Guid decisionId, CancellationToken ct) =>
        (await ToDtosAsync(_db.ProjectDecisions.Where(d => d.Id == decisionId && d.ProjectId == projectId), ct))
        .FirstOrDefault() ?? throw NotFound(decisionId);

    /// <summary>
    /// The decisions of <paramref name="query"/> as responses: projects and milestones read through
    /// their query filters (a decision of a project the caller cannot see is dropped; a deleted
    /// milestone's code and name are left out), names in one query, flags from the batch rights.
    /// </summary>
    private async Task<List<ProjectDecisionDto>> ToDtosAsync(IQueryable<ProjectDecision> query, CancellationToken ct)
    {
        var rows = await query.AsNoTracking().ToListAsync(ct);
        if (rows.Count == 0) return new List<ProjectDecisionDto>();

        var projectIds = rows.Select(r => r.ProjectId).Distinct().ToList();
        var projects = (await _db.Projects.AsNoTracking()
                .Where(p => projectIds.Contains(p.Id))
                .Select(p => new { p.Id, p.ProjectCode, p.Name, p.WorkspaceId, p.ProjectManagerUserId, p.Status })
                .ToListAsync(ct))
            .ToDictionary(p => p.Id);
        rows = rows.Where(r => projects.ContainsKey(r.ProjectId)).ToList();
        if (rows.Count == 0) return new List<ProjectDecisionDto>();

        var milestoneIds = rows.Where(r => r.MilestoneId != null).Select(r => r.MilestoneId!.Value).Distinct().ToList();
        var milestones = milestoneIds.Count == 0
            ? new Dictionary<Guid, (string Code, string Name)>()
            : (await _db.Milestones.AsNoTracking()
                    .Where(m => milestoneIds.Contains(m.Id))
                    .Select(m => new { m.Id, m.MilestoneCode, m.Name })
                    .ToListAsync(ct))
                .ToDictionary(m => m.Id, m => (m.MilestoneCode, m.Name));

        var names = await NamesAsync(rows.SelectMany(r => new[]
            { r.DecisionOwnerUserId, r.RaisedByUserId, r.DecidedByUserId, r.WithdrawnByUserId }), ct);

        // 2026-12-08: files per decision, one grouped query (only visible decisions are asked for).
        var decisionIds = rows.Select(r => r.Id).ToList();
        var docCounts = await _db.Documents.AsNoTracking()
            .Where(d => d.RelatedEntityType == DocumentEntityTypes.ProjectDecision && decisionIds.Contains(d.RelatedEntityId))
            .GroupBy(d => d.RelatedEntityId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        string NameOf(string? id) => id is not null && names.TryGetValue(id, out var n) ? n : string.Empty;

        var rights = await _access.GetDecisionRightsAsync(rows.Select(r =>
        {
            var p = projects[r.ProjectId];
            return new DecisionFacts(r.Id, new ProjectFacts(p.Id, p.WorkspaceId, p.ProjectManagerUserId, p.Status),
                r.DecisionOwnerUserId, r.Status, r.IsDeleted);
        }).ToList());

        var today = UtcNow.Date;
        return rows.Select(r =>
        {
            var p = projects[r.ProjectId];
            var right = rights[r.Id];
            (string Code, string Name)? milestone = r.MilestoneId is { } mid && milestones.TryGetValue(mid, out var m) ? m : null;
            var pending = r.Status == ProjectDecisionStatus.Pending;
            return new ProjectDecisionDto
            {
                Id                  = r.Id,
                ProjectId           = r.ProjectId,
                ProjectCode         = p.ProjectCode,
                ProjectName         = p.Name,
                DecisionCode        = r.DecisionCode,
                Title               = r.Title,
                Description         = r.Description,
                ImpactIfLate        = r.ImpactIfLate,
                NeededByDate        = r.NeededByDate,
                MilestoneId         = r.MilestoneId,
                MilestoneCode       = milestone?.Code,
                MilestoneName       = milestone?.Name,
                DecisionOwnerUserId = r.DecisionOwnerUserId,
                DecisionOwnerName   = NameOf(r.DecisionOwnerUserId),
                Status              = r.Status,
                RaisedByUserId      = r.RaisedByUserId,
                RaisedByName        = NameOf(r.RaisedByUserId),
                RaisedAt            = r.RaisedAt,
                DecisionText        = r.DecisionText,
                DecidedByUserId     = r.DecidedByUserId,
                DecidedByName       = r.DecidedByUserId is null ? null : NameOf(r.DecidedByUserId),
                DecidedAt           = r.DecidedAt,
                WithdrawnByUserId   = r.WithdrawnByUserId,
                WithdrawnByName     = r.WithdrawnByUserId is null ? null : NameOf(r.WithdrawnByUserId),
                WithdrawnAt         = r.WithdrawnAt,
                CreatedAt           = r.CreatedAt,
                UpdatedAt           = r.UpdatedAt,
                IsDeleted           = r.IsDeleted,
                DaysPending         = pending ? DecisionRules.DaysPending(r.RaisedAt, today) : null,
                IsOld               = DecisionRules.IsOld(r.Status, r.RaisedAt, today, OldAfterDays),
                IsOverdue           = DecisionRules.IsOverdue(r.Status, r.NeededByDate, today),
                CanManage           = right.CanManage,
                CanWithdraw         = right.CanWithdraw,
                CanDecide           = right.CanDecide,
                CanRestore          = right.CanRestore,
                DocumentCount       = docCounts.GetValueOrDefault(r.Id),
            };
        }).ToList();
    }

    /// <summary>Pending first — by needed-by date (none last), then raised —; then decided and withdrawn, newest first.</summary>
    private static List<ProjectDecisionDto> Order(IEnumerable<ProjectDecisionDto> items) => items
        .OrderBy(d => d.Status == ProjectDecisionStatus.Pending ? 0 : 1)
        .ThenBy(d => d.Status == ProjectDecisionStatus.Pending ? d.NeededByDate ?? DateTime.MaxValue : DateTime.MaxValue)
        .ThenBy(d => d.Status == ProjectDecisionStatus.Pending ? d.RaisedAt : DateTime.MaxValue)
        .ThenByDescending(d => d.DecidedAt ?? d.WithdrawnAt ?? d.UpdatedAt ?? d.CreatedAt)
        .ThenBy(d => d.DecisionCode, StringComparer.Ordinal)
        .ToList();

    private async Task<Dictionary<string, string>> NamesAsync(IEnumerable<string?> userIds, CancellationToken ct)
    {
        var ids = userIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var users = await _db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.Email })
            .ToListAsync(ct);
        return users.ToDictionary(u => u.Id, u => PersonName(u.DisplayName, u.FirstName, u.LastName, u.Email),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Display name, else first and last name, else e-mail (as the notification helper names people).</summary>
    public static string PersonName(string? displayName, string? firstName, string? lastName, string? email)
    {
        if (!string.IsNullOrWhiteSpace(displayName)) return displayName.Trim();
        var full = $"{firstName} {lastName}".Trim();
        return full.Length > 0 ? full : email ?? "Unknown";
    }

    /// <summary>Trimmed text; empty becomes null.</summary>
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateTime? DateOnlyUtc(DateTime? value) =>
        value is { } v ? DateTime.SpecifyKind(v.Date, DateTimeKind.Utc) : null;

    // ── Notifications (after the request; never to the person who acted) ────

    /// <summary>
    /// Sends after the response, always in the system context (the F-2 rule): the request's
    /// execution context — and with it the signed-in user — is not flowed, so the query filters
    /// never read a user who is half torn down when the request ends first.
    /// </summary>
    private void QueueNotification(Func<IWorkflowNotificationHelper, Task> send, Guid id)
    {
        using (ExecutionContext.SuppressFlow())
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var helper = scope.ServiceProvider.GetRequiredService<IWorkflowNotificationHelper>();
                    await send(helper);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error sending decision notifications for {Id}", id);
                }
            });
        }
    }
}
