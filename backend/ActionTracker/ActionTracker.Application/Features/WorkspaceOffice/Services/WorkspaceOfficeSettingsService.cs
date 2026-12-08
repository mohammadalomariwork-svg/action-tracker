using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.WorkspaceOffice.DTOs;
using ActionTracker.Application.Features.WorkspaceOffice.Interfaces;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ActionTracker.Application.Features.WorkspaceOffice.Services;

/// <inheritdoc cref="IWorkspaceOfficeSettingsService"/>
public sealed class WorkspaceOfficeSettingsService : IWorkspaceOfficeSettingsService
{
    private readonly IAppDbContext _db;
    private readonly IWorkspaceAccessResolver _resolver;
    private readonly IProjectAccessService _access;
    private readonly PortfolioOptions _options;
    private readonly TimeProvider _clock;

    public WorkspaceOfficeSettingsService(
        IAppDbContext db, IWorkspaceAccessResolver resolver, IProjectAccessService access,
        IOptions<PortfolioOptions> options, TimeProvider? clock = null)
    {
        _db       = db;
        _resolver = resolver;
        _access   = access;
        _options  = options.Value;
        _clock    = clock ?? TimeProvider.System;
    }

    // ── Health thresholds (AM-3) ─────────────────────────────────────────────

    public async Task<WorkspaceHealthThresholdsDto> GetHealthThresholdsAsync(Guid workspaceId, CancellationToken ct = default)
    {
        await EnsureCanReadAsync(workspaceId, ct);
        return await ThresholdsAsync(workspaceId, ct);
    }

    public async Task<WorkspaceHealthThresholdsDto> SetHealthThresholdsAsync(
        Guid workspaceId, SetWorkspaceHealthThresholdsDto dto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        await _access.EnsureCanManageWorkspaceAsync(workspaceId);

        if (PortfolioRules.ThresholdProblem(dto.AmberFromWorkingDays, dto.RedAboveWorkingDays) is { } problem)
            throw new ArgumentException(problem);

        var workspace = await _db.Workspaces.FirstOrDefaultAsync(w => w.Id == workspaceId, ct)
                        ?? throw NotFound(workspaceId);
        if (workspace.HealthAmberFromWorkingDays != dto.AmberFromWorkingDays
            || workspace.HealthRedAboveWorkingDays != dto.RedAboveWorkingDays)
        {
            workspace.HealthAmberFromWorkingDays = dto.AmberFromWorkingDays;
            workspace.HealthRedAboveWorkingDays  = dto.RedAboveWorkingDays;
            workspace.UpdatedAt = _clock.GetUtcNow().UtcDateTime;
            await _db.SaveChangesAsync(ct);
        }
        return await ThresholdsAsync(workspaceId, ct);
    }

    private async Task<WorkspaceHealthThresholdsDto> ThresholdsAsync(Guid workspaceId, CancellationToken ct)
    {
        var own = await _db.Workspaces.AsNoTracking()
            .Where(w => w.Id == workspaceId)
            .Select(w => new { w.HealthAmberFromWorkingDays, w.HealthRedAboveWorkingDays })
            .FirstOrDefaultAsync(ct) ?? throw NotFound(workspaceId);

        var system = _options.EffectiveThresholds;
        var effective = PortfolioRules.ThresholdsFor(own.HealthAmberFromWorkingDays, own.HealthRedAboveWorkingDays, system);
        return new WorkspaceHealthThresholdsDto
        {
            WorkspaceId                   = workspaceId,
            AmberFromWorkingDays          = own.HealthAmberFromWorkingDays,
            RedAboveWorkingDays           = own.HealthRedAboveWorkingDays,
            UsesSystemDefaults            = own.HealthAmberFromWorkingDays is null && own.HealthRedAboveWorkingDays is null,
            SystemAmberFromWorkingDays    = system.AmberFromWorkingDays,
            SystemRedAboveWorkingDays     = system.RedAboveWorkingDays,
            EffectiveAmberFromWorkingDays = effective.AmberFromWorkingDays,
            EffectiveRedAboveWorkingDays  = effective.RedAboveWorkingDays,
            MinWorkingDays                = HealthThresholds.MinWorkingDays,
            MaxWorkingDays                = HealthThresholds.MaxWorkingDays,
        };
    }

    // ── Office staff ─────────────────────────────────────────────────────────

    public async Task<List<WorkspaceOfficeStaffDto>> GetOfficeStaffAsync(Guid workspaceId, CancellationToken ct = default)
    {
        await EnsureCanReadAsync(workspaceId, ct);
        return await StaffAsync(workspaceId, userId: null, ct);
    }

    public async Task<WorkspaceOfficeStaffDto> AddOfficeStaffAsync(
        Guid workspaceId, AddWorkspaceOfficeStaffDto dto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dto);
        await _access.EnsureCanManageWorkspaceAsync(workspaceId);

        var userId = dto.UserId?.Trim();
        if (string.IsNullOrEmpty(userId)) throw new ArgumentException("Choose a person.");

        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.IsActive })
            .FirstOrDefaultAsync(ct) ?? throw new KeyNotFoundException($"User {userId} not found.");
        if (!user.IsActive)
            throw new ArgumentException("This person's account is not active, so they cannot be office staff.");
        if (!await IsAdminOrMemberAsync(workspaceId, user.Id, ct))
            throw new ArgumentException(
                "Office staff must be an admin or member of this workspace. Add them as a member first.");
        if (await _db.WorkspaceOfficeStaff.AnyAsync(s => s.WorkspaceId == workspaceId && s.UserId == user.Id, ct))
            throw new WorkspaceOfficeStaffConflictException("This person is already on the office staff list.");

        _db.WorkspaceOfficeStaff.Add(new WorkspaceOfficeStaff
        {
            WorkspaceId   = workspaceId,
            UserId        = user.Id,
            AddedAt       = _clock.GetUtcNow().UtcDateTime,
            AddedByUserId = string.IsNullOrEmpty(_db.CurrentUserId) ? null : _db.CurrentUserId,
        });
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Two adds of the same person at once: the unique index keeps one.
            if (!await _db.WorkspaceOfficeStaff.AsNoTracking()
                    .AnyAsync(s => s.WorkspaceId == workspaceId && s.UserId == user.Id, ct))
                throw;
            throw new WorkspaceOfficeStaffConflictException("This person is already on the office staff list.");
        }

        return (await StaffAsync(workspaceId, user.Id, ct)).Single();
    }

    public async Task RemoveOfficeStaffAsync(Guid workspaceId, string userId, CancellationToken ct = default)
    {
        await _access.EnsureCanManageWorkspaceAsync(workspaceId);
        var row = await _db.WorkspaceOfficeStaff.FirstOrDefaultAsync(s => s.WorkspaceId == workspaceId && s.UserId == userId, ct)
                  ?? throw new KeyNotFoundException("This person is not on the office staff list.");
        _db.WorkspaceOfficeStaff.Remove(row);
        await _db.SaveChangesAsync(ct);
    }

    private async Task<List<WorkspaceOfficeStaffDto>> StaffAsync(Guid workspaceId, string? userId, CancellationToken ct)
    {
        var rows = await _db.WorkspaceOfficeStaff.AsNoTracking()
            .Where(s => s.WorkspaceId == workspaceId && (userId == null || s.UserId == userId))
            .Select(s => new { s.UserId, s.AddedAt, s.AddedByUserId })
            .ToListAsync(ct);
        if (rows.Count == 0) return new List<WorkspaceOfficeStaffDto>();

        var ids = rows.Select(r => r.UserId).Concat(rows.Where(r => r.AddedByUserId != null).Select(r => r.AddedByUserId!))
            .Distinct().ToList();
        var users = await _db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.FirstName, u.LastName, u.DisplayName, u.Email, u.IsActive })
            .ToDictionaryAsync(u => u.Id, ct);
        var people = (await _db.WorkspaceAdmins.AsNoTracking().Where(a => a.WorkspaceId == workspaceId)
                .Select(a => a.AdminUserId).ToListAsync(ct))
            .Concat(await _db.WorkspaceMembers.AsNoTracking().Where(m => m.WorkspaceId == workspaceId)
                .Select(m => m.UserId).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        string NameOf(string id) => users.TryGetValue(id, out var u)
            ? (string.IsNullOrWhiteSpace(u.DisplayName) ? $"{u.FirstName} {u.LastName}".Trim() : u.DisplayName!)
            : id;

        return rows
            .Select(r =>
            {
                var active = users.TryGetValue(r.UserId, out var u) && u.IsActive;
                var inWorkspace = people.Contains(r.UserId);
                return new WorkspaceOfficeStaffDto
                {
                    UserId          = r.UserId,
                    FullName        = NameOf(r.UserId),
                    Email           = u?.Email,
                    IsActive        = active,
                    IsAdminOrMember = inWorkspace,
                    Counts          = inWorkspace,   // the office scope's rule (OfficeScopeService)
                    AddedAt         = r.AddedAt,
                    AddedByName     = r.AddedByUserId is { } by ? NameOf(by) : null,
                };
            })
            .OrderBy(s => s.FullName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.UserId, StringComparer.Ordinal)
            .ToList();
    }

    // ── Access ───────────────────────────────────────────────────────────────

    /// <summary>Read access: the workspace seen at workspace level, then the resolver (the calendar setting's rule).</summary>
    private async Task EnsureCanReadAsync(Guid workspaceId, CancellationToken ct)
    {
        var userId = _db.CurrentUserId;
        if (!await _db.Workspaces.WhereWorkspaceLevelVisibleTo(userId).AnyAsync(w => w.Id == workspaceId, ct))
            throw NotFound(workspaceId);
        if (string.IsNullOrEmpty(userId)) return;
        var visible = await _resolver.GetVisibleWorkspaceIdsAsync(userId);
        if (visible != null && !visible.Contains(workspaceId))
            throw NotFound(workspaceId);
    }

    private async Task<bool> IsAdminOrMemberAsync(Guid workspaceId, string userId, CancellationToken ct) =>
        await _db.WorkspaceAdmins.AnyAsync(a => a.WorkspaceId == workspaceId && a.AdminUserId == userId, ct)
        || await _db.WorkspaceMembers.AnyAsync(m => m.WorkspaceId == workspaceId && m.UserId == userId, ct);

    private static KeyNotFoundException NotFound(Guid workspaceId) => new($"Workspace {workspaceId} not found.");
}
