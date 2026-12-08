using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Documents;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.ProjectStatusUpdates.DTOs;
using ActionTracker.Application.Features.ProjectStatusUpdates.Interfaces;
using ActionTracker.Application.Features.ProjectStatusUpdates.Validators;
using ActionTracker.Application.Features.Workflow.Interfaces;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ActionTracker.Application.Features.ProjectStatusUpdates.Services;

/// <inheritdoc />
/// <remarks>
/// Visibility comes from the query filters on <see cref="Project"/>,
/// <see cref="ProjectStatusUpdate"/> and <see cref="ProjectStatusUpdateRequest"/>: a deleted or
/// hidden project is not found, and a draft is returned to its author only. Nothing here uses
/// <c>IgnoreQueryFilters()</c>. Rights come from <see cref="IProjectAccessService"/>.
/// </remarks>
public class ProjectStatusUpdateService : IProjectStatusUpdateService
{
    private readonly IAppDbContext _db;
    private readonly IWorkCalendarService _calendars;
    private readonly IStatusUpdateRequestRecorder _recorder;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ProjectStatusUpdateService> _logger;
    private readonly PortfolioOptions _options;
    private readonly TimeProvider _clock;
    private readonly IProjectAccessService _access;

    public ProjectStatusUpdateService(
        IAppDbContext db,
        IWorkCalendarService calendars,
        IStatusUpdateRequestRecorder recorder,
        IServiceScopeFactory scopeFactory,
        ILogger<ProjectStatusUpdateService> logger,
        IOptions<PortfolioOptions> options,
        TimeProvider? clock = null)
    {
        _db           = db;
        _calendars    = calendars;
        _recorder     = recorder;
        _scopeFactory = scopeFactory;
        _logger       = logger;
        _options      = options.Value;
        _clock        = clock ?? TimeProvider.System;
        _access       = new ProjectAccessService(db);
    }

    private DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;

    // ── Read ─────────────────────────────────────────────────────────────────

    public async Task<ProjectStatusUpdateListDto> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        var access = await VisibleAsync(projectId);
        var rows = await _db.ProjectStatusUpdates.AsNoTracking()
            .Where(u => u.ProjectId == projectId)
            .Include(u => u.Author)
            .ToListAsync(ct);

        var me = _db.CurrentUserId;
        var docCounts = await DocumentCountsAsync(rows.Select(u => u.Id).ToList(), ct);
        var items = rows
            .OrderBy(u => u.Status == ProjectStatusUpdateStatus.Draft ? 0 : 1)
            .ThenByDescending(u => u.Status == ProjectStatusUpdateStatus.Draft ? u.UpdatedAt ?? u.CreatedAt : u.SubmittedAt ?? u.CreatedAt)
            .ThenByDescending(u => u.CreatedAt)
            .Select(u => ToDto(u, me, docCounts.GetValueOrDefault(u.Id)))
            .ToList();

        var list = new ProjectStatusUpdateListDto
        {
            SubmittedCount = items.Count(i => i.Status == ProjectStatusUpdateStatus.Submitted),
            DraftCount     = items.Count(i => i.Status == ProjectStatusUpdateStatus.Draft),
            Items          = items,
        };
        await FillStateAsync(list, access, ct);
        return list;
    }

    public async Task<ProjectStatusUpdateLatestDto> GetLatestAsync(Guid projectId, CancellationToken ct = default)
    {
        var access = await VisibleAsync(projectId);
        var latest = await _db.ProjectStatusUpdates.AsNoTracking()
            .Where(u => u.ProjectId == projectId && u.Status == ProjectStatusUpdateStatus.Submitted)
            .OrderByDescending(u => u.SubmittedAt).ThenByDescending(u => u.CreatedAt)
            .Include(u => u.Author)
            .FirstOrDefaultAsync(ct);

        var dto = new ProjectStatusUpdateLatestDto
        {
            Latest = latest is null ? null
                : ToDto(latest, _db.CurrentUserId, (await DocumentCountsAsync(new[] { latest.Id }, ct)).GetValueOrDefault(latest.Id)),
        };
        await FillStateAsync(dto, access, ct);
        return dto;
    }

    // ── Write ────────────────────────────────────────────────────────────────

    public async Task<ProjectStatusUpdateDto> CreateAsync(
        Guid projectId, CreateProjectStatusUpdateDto dto, string userId, CancellationToken ct = default)
    {
        var access = await _access.EnsureCanManageAsync(projectId);
        ProjectStatusUpdateFieldRules.EnsureValid(dto.Done, dto.Next, dto.Blockers, dto.HeadlineIssue, dto.AskOfSponsor);
        await EnsureReportDateAsync(access.WorkspaceId, dto.ReportDate, ct);

        if (!dto.Submit && await HasOwnDraftAsync(projectId, userId, ct))
            throw new ProjectStatusUpdateConflictException(ProjectStatusUpdateConflictException.OneDraft);

        var now = UtcNow;
        var update = new ProjectStatusUpdate
        {
            Id            = Guid.NewGuid(),
            ProjectId     = projectId,
            ReportDate    = DateOnlyUtc(dto.ReportDate),
            Done          = Clean(dto.Done),
            Next          = Clean(dto.Next),
            Blockers      = Clean(dto.Blockers),
            HeadlineIssue = Clean(dto.HeadlineIssue),
            AskOfSponsor  = Clean(dto.AskOfSponsor),
            AuthorUserId  = userId,
            Status        = dto.Submit ? ProjectStatusUpdateStatus.Submitted : ProjectStatusUpdateStatus.Draft,
            SubmittedAt   = dto.Submit ? now : null,
            CreatedAt     = now,
        };

        _db.ProjectStatusUpdates.Add(update);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (!dto.Submit)
        {
            // Two drafts created at the same moment: the filtered unique index lets one in.
            if (!await HasOwnDraftAsync(projectId, userId, ct, exceptId: update.Id)) throw;
            throw new ProjectStatusUpdateConflictException(ProjectStatusUpdateConflictException.OneDraft);
        }

        _logger.LogInformation("Project status update {UpdateId} ({Status}) added to Project {ProjectId} by {UserId}",
            update.Id, update.Status, projectId, userId);

        if (update.Status == ProjectStatusUpdateStatus.Submitted)
            QueueNotification(h => h.NotifyStatusUpdateSubmittedAsync(update.Id), update.Id);

        return await LoadDtoAsync(update.Id, userId, ct);
    }

    public async Task<ProjectStatusUpdateDto> EditAsync(
        Guid projectId, Guid updateId, EditProjectStatusUpdateDto dto, string userId, CancellationToken ct = default)
    {
        var (update, access) = await LoadOwnDraftAsync(projectId, updateId, userId, ct);
        ProjectStatusUpdateFieldRules.EnsureValid(dto.Done, dto.Next, dto.Blockers, dto.HeadlineIssue, dto.AskOfSponsor);
        await EnsureReportDateAsync(access.WorkspaceId, dto.ReportDate, ct);

        update.ReportDate    = DateOnlyUtc(dto.ReportDate);
        update.Done          = Clean(dto.Done);
        update.Next          = Clean(dto.Next);
        update.Blockers      = Clean(dto.Blockers);
        update.HeadlineIssue = Clean(dto.HeadlineIssue);
        update.AskOfSponsor  = Clean(dto.AskOfSponsor);
        update.UpdatedAt     = UtcNow;
        await _db.SaveChangesAsync(ct);

        return await LoadDtoAsync(update.Id, userId, ct);
    }

    public async Task<ProjectStatusUpdateDto> SubmitAsync(Guid projectId, Guid updateId, string userId, CancellationToken ct = default)
    {
        var (update, _) = await LoadOwnDraftAsync(projectId, updateId, userId, ct);

        var now = UtcNow;
        update.Status      = ProjectStatusUpdateStatus.Submitted;
        update.SubmittedAt = now;
        update.UpdatedAt   = now;
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Project status update {UpdateId} of Project {ProjectId} submitted by {UserId}",
            updateId, projectId, userId);

        QueueNotification(h => h.NotifyStatusUpdateSubmittedAsync(update.Id), update.Id);
        return await LoadDtoAsync(update.Id, userId, ct);
    }

    public async Task DeleteAsync(Guid projectId, Guid updateId, string userId, CancellationToken ct = default)
    {
        var (update, _) = await LoadOwnDraftAsync(projectId, updateId, userId, ct);

        update.IsDeleted = true;
        update.UpdatedAt = UtcNow;
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Draft project status update {UpdateId} of Project {ProjectId} deleted by {UserId}",
            updateId, projectId, userId);
    }

    // ── Request ──────────────────────────────────────────────────────────────

    public async Task<ProjectStatusUpdateStateDto> RequestAsync(Guid projectId, string userId, CancellationToken ct = default)
    {
        var access = await _access.EnsureCanRequestStatusUpdateAsync(projectId);

        var recipients = await StatusUpdateRecipients.ForRequestAsync(_db, projectId, userId, ct);
        if (recipients.Count == 0)
            throw new ProjectStatusUpdateConflictException(ProjectStatusUpdateConflictException.NobodyToAsk);

        var now = UtcNow;
        var requestId = Guid.NewGuid();
        var recorded = await _recorder.TryRecordAsync(
            requestId, projectId, userId, now, StatusUpdateRules.BlockingRequestsAfter(now), ct);
        if (!recorded)
        {
            var blockingAfter = StatusUpdateRules.BlockingRequestsAfter(now);
            var first = await _db.ProjectStatusUpdateRequests.AsNoTracking()
                .Where(r => r.ProjectId == projectId && r.RequestedAt > blockingAfter)
                .OrderBy(r => r.RequestedAt)
                .Select(r => (DateTime?)r.RequestedAt)
                .FirstOrDefaultAsync(ct) ?? now;
            throw new ProjectStatusUpdateConflictException(await AlreadyRequestedMessageAsync(access.WorkspaceId, first, ct));
        }

        _logger.LogInformation("Status update requested for Project {ProjectId} by {UserId} ({Recipients} recipients)",
            projectId, userId, recipients.Count);
        QueueNotification(h => h.NotifyStatusUpdateRequestedAsync(requestId), requestId);

        var state = new ProjectStatusUpdateStateDto();
        await FillStateAsync(state, access, ct);
        return state;
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>The caller's access to a project they can see; 404 otherwise.</summary>
    private async Task<ProjectAccess> VisibleAsync(Guid projectId) =>
        await _access.GetAsync(projectId) ?? throw new KeyNotFoundException($"Project {projectId} not found.");

    /// <summary>
    /// The caller's own draft, tracked. A submitted update is 409 for everyone (checked first, so
    /// the answer is the same for every role); an update the caller cannot see — someone else's
    /// draft — is 404; an author who no longer manages the project is 403.
    /// </summary>
    private async Task<(ProjectStatusUpdate Update, ProjectAccess Access)> LoadOwnDraftAsync(
        Guid projectId, Guid updateId, string userId, CancellationToken ct)
    {
        await VisibleAsync(projectId);

        var update = await _db.ProjectStatusUpdates
            .FirstOrDefaultAsync(u => u.Id == updateId && u.ProjectId == projectId, ct)
            ?? throw new KeyNotFoundException($"Status update {updateId} not found.");

        if (update.Status == ProjectStatusUpdateStatus.Submitted)
            throw new ProjectStatusUpdateLockedException();

        // The query filter already hides other users' drafts in a request; this also
        // covers a caller without a user context.
        if (!string.Equals(update.AuthorUserId, userId, StringComparison.Ordinal))
            throw new KeyNotFoundException($"Status update {updateId} not found.");

        var access = await _access.EnsureCanManageAsync(projectId);
        return (update, access);
    }

    private Task<bool> HasOwnDraftAsync(Guid projectId, string userId, CancellationToken ct, Guid? exceptId = null) =>
        _db.ProjectStatusUpdates.AsNoTracking().AnyAsync(u => u.ProjectId == projectId
            && u.AuthorUserId == userId && u.Status == ProjectStatusUpdateStatus.Draft
            && (exceptId == null || u.Id != exceptId), ct);

    /// <summary>The report date may not be after today in the workspace calendar's time zone (as actual dates, A-1).</summary>
    private async Task EnsureReportDateAsync(Guid workspaceId, DateTime reportDate, CancellationToken ct)
    {
        var today = await ActionItemActualDates.TodayForWorkspaceAsync(_calendars, workspaceId, ct);
        if (reportDate.Date > today.Date)
            throw new ProjectRuleViolationException(
                $"The report date cannot be after today ({today:yyyy-MM-dd}).");
    }

    private async Task<string> AlreadyRequestedMessageAsync(Guid workspaceId, DateTime firstUtc, CancellationToken ct)
    {
        string? zoneId = null;
        try { zoneId = (await _calendars.GetForWorkspaceAsync(workspaceId, ct))?.TimeZoneId; }
        catch (InvalidOperationException) { /* no calendar configured: UTC */ }

        var zone = !string.IsNullOrWhiteSpace(zoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(zoneId.Trim(), out var z) ? z : null;
        string Show(DateTime utc) => zone is null
            ? $"{utc:yyyy-MM-dd HH:mm} UTC"
            : $"{TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone):yyyy-MM-dd HH:mm} ({zoneId!.Trim()})";

        return $"A status update was already requested for this project at {Show(firstUtc)}. " +
               $"A new request can be made after {Show(firstUtc + StatusUpdateRules.RequestWindow)}.";
    }

    /// <summary>The stale figures (the rule of the project responses), the last request and the caller's rights.</summary>
    private async Task FillStateAsync(ProjectStatusUpdateStateDto dto, ProjectAccess access, CancellationToken ct)
    {
        var project = await _db.Projects.AsNoTracking()
            .Where(p => p.Id == access.ProjectId)
            .Select(p => new { p.Status, p.ActualStartDate, p.CreatedAt })
            .FirstAsync(ct);
        var lastSubmittedAt = await _db.ProjectStatusUpdates.AsNoTracking()
            .Where(u => u.ProjectId == access.ProjectId && u.Status == ProjectStatusUpdateStatus.Submitted)
            .MaxAsync(u => u.SubmittedAt, ct);
        var lastRequest = await _db.ProjectStatusUpdateRequests.AsNoTracking()
            .Where(r => r.ProjectId == access.ProjectId)
            .OrderByDescending(r => r.RequestedAt)
            .Select(r => new ProjectStatusUpdateRequestInfoDto
            {
                RequestedAt       = r.RequestedAt,
                RequestedByUserId = r.RequestedByUserId,
                RequestedByName   = (r.RequestedBy.FirstName + " " + r.RequestedBy.LastName).Trim(),
            })
            .FirstOrDefaultAsync(ct);

        var now = UtcNow;
        var staleAfter = _options.EffectiveStaleAfterDays;
        dto.ProjectId              = access.ProjectId;
        dto.LastStatusUpdateAt     = lastSubmittedAt;
        dto.DaysSinceStatusUpdate  = lastSubmittedAt is { } last ? StatusUpdateRules.DaysSince(last, now) : null;
        dto.IsStale                = StatusUpdateRules.IsStale(project.Status, lastSubmittedAt, project.ActualStartDate, project.CreatedAt, now, staleAfter);
        dto.StaleAfterDays         = staleAfter;
        dto.LastRequest            = lastRequest;
        dto.NextRequestAllowedAt   = lastRequest is not null && StatusUpdateRules.BlocksNewRequest(lastRequest.RequestedAt, now)
            ? lastRequest.RequestedAt + StatusUpdateRules.RequestWindow
            : null;
        dto.CanWrite               = access.CanManage;
        dto.CanRequestStatusUpdate = access.CanRequestStatusUpdate;
    }

    private async Task<ProjectStatusUpdateDto> LoadDtoAsync(Guid updateId, string userId, CancellationToken ct)
    {
        var update = await _db.ProjectStatusUpdates.AsNoTracking()
            .Include(u => u.Author)
            .FirstAsync(u => u.Id == updateId, ct);
        return ToDto(update, userId, (await DocumentCountsAsync(new[] { updateId }, ct)).GetValueOrDefault(updateId));
    }

    /// <summary>Files per update (2026-12-08), one grouped query. Only visible updates are asked for.</summary>
    private async Task<Dictionary<Guid, int>> DocumentCountsAsync(IReadOnlyCollection<Guid> updateIds, CancellationToken ct)
    {
        if (updateIds.Count == 0) return new Dictionary<Guid, int>();
        return await _db.Documents
            .Where(d => d.RelatedEntityType == DocumentEntityTypes.ProjectStatusUpdate && updateIds.Contains(d.RelatedEntityId))
            .GroupBy(d => d.RelatedEntityId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
    }

    private static ProjectStatusUpdateDto ToDto(ProjectStatusUpdate u, string? currentUserId, int documentCount) => new()
    {
        DocumentCount = documentCount,
        Id            = u.Id,
        ProjectId     = u.ProjectId,
        ReportDate    = u.ReportDate,
        Done          = u.Done,
        Next          = u.Next,
        Blockers      = u.Blockers,
        HeadlineIssue = u.HeadlineIssue,
        AskOfSponsor  = u.AskOfSponsor,
        Status        = u.Status,
        SubmittedAt   = u.SubmittedAt,
        AuthorUserId  = u.AuthorUserId,
        AuthorName    = u.Author is null ? string.Empty : (u.Author.FirstName + " " + u.Author.LastName).Trim(),
        CreatedAt     = u.CreatedAt,
        UpdatedAt     = u.UpdatedAt,
        CanEdit       = u.Status == ProjectStatusUpdateStatus.Draft
                        && currentUserId is not null
                        && string.Equals(u.AuthorUserId, currentUserId, StringComparison.Ordinal),
    };

    /// <summary>Trimmed text; empty becomes null.</summary>
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateTime DateOnlyUtc(DateTime value) => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);

    // ── Notifications (after the request; never to the person who acted) ────

    /// <summary>
    /// Sends after the response, always in the system context: the request's execution context
    /// (and with it the signed-in user of <c>IHttpContextAccessor</c>) is not flowed, so the query
    /// filters never read a user who is half torn down when the request ends first — which made
    /// a private-workspace project look hidden and the notification silently go nowhere.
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
                    _logger.LogError(ex, "Error sending status-update notifications for {Id}", id);
                }
            });
        }
    }
}
