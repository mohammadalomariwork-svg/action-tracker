using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.PlanningPeriods.DTOs;
using ActionTracker.Application.Features.PlanningPeriods.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Application.Features.PlanningPeriods.Services;

/// <inheritdoc />
public class PlanningPeriodService : IPlanningPeriodService
{
    private readonly IAppDbContext _db;
    private readonly IWorkCalendarService _calendars;
    private readonly ILogger<PlanningPeriodService> _logger;
    private readonly IProjectAccessService _access;

    public PlanningPeriodService(IAppDbContext db, IWorkCalendarService calendars, ILogger<PlanningPeriodService> logger)
    {
        _db        = db;
        _calendars = calendars;
        _logger    = logger;
        _access    = new ProjectAccessService(db);
    }

    // ── Admin ────────────────────────────────────────────────────────────────

    public async Task<List<PlanningPeriodDto>> GetAllAsync(DateOnly? from, DateOnly? to, bool includeDeleted, CancellationToken ct = default)
    {
        if (from is { } f && to is { } t && t < f)
            throw new ProjectRuleViolationException(PlanningPeriodRules.WindowEndBeforeStart);

        var query = includeDeleted ? _db.PlanningPeriods.IgnoreQueryFilters() : _db.PlanningPeriods;
        if (from is { } start) query = query.Where(p => p.EndDate >= start);
        if (to is { } end) query = query.Where(p => p.StartDate <= end);
        var rows = await query.AsNoTracking()
            .OrderBy(p => p.StartDate).ThenBy(p => p.EndDate).ThenBy(p => p.Name)
            .ToListAsync(ct);
        return await ToDtosAsync(rows, ct);
    }

    public async Task<PlanningPeriodDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var row = await _db.PlanningPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw NotFound(id);
        return (await ToDtosAsync(new List<PlanningPeriod> { row }, ct)).Single();
    }

    public async Task<PlanningPeriodDto> CreateAsync(PlanningPeriodInputDto dto, string userId, CancellationToken ct = default)
    {
        await EnsureValidAsync(dto, currentCalendarId: null, ct);
        var period = new PlanningPeriod
        {
            Id             = Guid.NewGuid(),
            Name           = dto.Name.Trim(),
            StartDate      = dto.StartDate!.Value,
            EndDate        = dto.EndDate!.Value,
            Kind           = dto.Kind,
            WorkCalendarId = dto.WorkCalendarId,
            IsActive       = dto.IsActive,
            CreatedAt      = DateTime.UtcNow,
            CreatedBy      = userId,
        };
        _db.PlanningPeriods.Add(period);
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Planning period {PeriodId} ({Kind}) created by {UserId}", period.Id, period.Kind, userId);
        return await GetAsync(period.Id, ct);
    }

    public async Task<PlanningPeriodDto> UpdateAsync(Guid id, PlanningPeriodInputDto dto, string userId, CancellationToken ct = default)
    {
        var period = await _db.PlanningPeriods.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw NotFound(id);
        await EnsureValidAsync(dto, period.WorkCalendarId, ct);

        period.Name           = dto.Name.Trim();
        period.StartDate      = dto.StartDate!.Value;
        period.EndDate        = dto.EndDate!.Value;
        period.Kind           = dto.Kind;
        period.WorkCalendarId = dto.WorkCalendarId;
        period.IsActive       = dto.IsActive;
        period.UpdatedAt      = DateTime.UtcNow;
        period.UpdatedBy      = userId;
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Planning period {PeriodId} updated by {UserId}", id, userId);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, string userId, CancellationToken ct = default)
    {
        var period = await _db.PlanningPeriods.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw NotFound(id);
        period.IsDeleted = true;
        period.UpdatedAt = DateTime.UtcNow;
        period.UpdatedBy = userId;
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Planning period {PeriodId} deleted by {UserId}", id, userId);
    }

    public async Task<PlanningPeriodDto> RestoreAsync(Guid id, string userId, CancellationToken ct = default)
    {
        var period = await _db.PlanningPeriods.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == id && p.IsDeleted, ct) ?? throw NotFound(id);
        period.IsDeleted = false;
        period.UpdatedAt = DateTime.UtcNow;
        period.UpdatedBy = userId;
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Planning period {PeriodId} restored by {UserId}", id, userId);
        return await GetAsync(id, ct);
    }

    // ── One project ──────────────────────────────────────────────────────────

    public async Task<List<ProjectPlanningPeriodDto>> GetForProjectAsync(
        Guid projectId, DateOnly? from, DateOnly? to, CancellationToken ct = default)
    {
        var access = await _access.GetAsync(projectId) ?? throw new KeyNotFoundException($"Project {projectId} not found.");

        // The window of the project's calendar route (GET /api/projects/{id}/calendar).
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var span  = WorkCalendarService.DefaultWindowDaysBack + WorkCalendarService.DefaultWindowDaysAhead;
        var start = from ?? (to?.AddDays(-span) ?? today.AddDays(-WorkCalendarService.DefaultWindowDaysBack));
        var end   = to ?? start.AddDays(span);
        if (end < start) throw new ProjectRuleViolationException(PlanningPeriodRules.WindowEndBeforeStart);
        if (end.DayNumber - start.DayNumber + 1 > WorkCalendarService.MaxWindowDays)
            throw new ProjectRuleViolationException($"The window may cover at most {WorkCalendarService.MaxWindowDays} days.");

        var calendar = await _calendars.GetForWorkspaceAsync(access.WorkspaceId, ct);
        return await _db.PlanningPeriods.AsNoTracking()
            .Where(PlanningPeriodRules.AppliesToPredicate(calendar.Id))
            .Where(PlanningPeriodRules.OverlapsPredicate(start, end))
            .OrderBy(p => p.StartDate).ThenBy(p => p.EndDate).ThenBy(p => p.Name)
            .Select(p => new ProjectPlanningPeriodDto
            {
                Id        = p.Id,
                Name      = p.Name,
                StartDate = p.StartDate,
                EndDate   = p.EndDate,
                Kind      = p.Kind,
            })
            .ToListAsync(ct);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static KeyNotFoundException NotFound(Guid id) => new($"Planning period {id} not found.");

    /// <summary>The field rules, and a live calendar when one is named (the one it already has is kept even if deleted since).</summary>
    private async Task EnsureValidAsync(PlanningPeriodInputDto dto, Guid? currentCalendarId, CancellationToken ct)
    {
        PlanningPeriodRules.EnsureValid(dto.Name, dto.StartDate, dto.EndDate, dto.Kind);
        if (dto.WorkCalendarId is { } calendarId && calendarId != currentCalendarId
            && !await _db.WorkCalendars.AsNoTracking().AnyAsync(c => c.Id == calendarId, ct))   // query filter: not deleted
            throw new ProjectRuleViolationException(PlanningPeriodRules.CalendarNotFound);
    }

    private async Task<List<PlanningPeriodDto>> ToDtosAsync(List<PlanningPeriod> rows, CancellationToken ct)
    {
        var calendarIds = rows.Where(r => r.WorkCalendarId != null).Select(r => r.WorkCalendarId!.Value).Distinct().ToList();
        var calendars = calendarIds.Count == 0
            ? new Dictionary<Guid, (string Name, bool IsDeleted)>()
            : (await _db.WorkCalendars.IgnoreQueryFilters().AsNoTracking()   // a deleted calendar is still named
                    .Where(c => calendarIds.Contains(c.Id))
                    .Select(c => new { c.Id, c.Name, c.IsDeleted })
                    .ToListAsync(ct))
                .ToDictionary(c => c.Id, c => (c.Name, c.IsDeleted));

        return rows.Select(p =>
        {
            (string Name, bool IsDeleted)? calendar = p.WorkCalendarId is { } cid && calendars.TryGetValue(cid, out var c) ? c : null;
            return new PlanningPeriodDto
            {
                Id                  = p.Id,
                Name                = p.Name,
                StartDate           = p.StartDate,
                EndDate             = p.EndDate,
                Kind                = p.Kind,
                WorkCalendarId      = p.WorkCalendarId,
                WorkCalendarName    = calendar?.Name,
                WorkCalendarDeleted = calendar?.IsDeleted ?? false,
                IsActive            = p.IsActive,
                IsDeleted           = p.IsDeleted,
                CreatedAt           = p.CreatedAt,
                CreatedBy           = p.CreatedBy,
                UpdatedAt           = p.UpdatedAt,
                UpdatedBy           = p.UpdatedBy,
            };
        }).ToList();
    }
}
