using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Dashboards.Services;

/// <inheritdoc />
public sealed class UserGroupService : IUserGroupService
{
    public const int MaxMembersPerRequest = 500;

    private const string NotFound = "Group not found.";

    private readonly IAppDbContext _db;

    public UserGroupService(IAppDbContext db) => _db = db;

    public async Task<List<UserGroupSummaryDto>> GetAllAsync(bool includeDeleted, CancellationToken ct = default)
    {
        var query = includeDeleted ? _db.UserGroups.IgnoreQueryFilters() : _db.UserGroups;   // no other filter on groups
        var groups = await query.AsNoTracking().OrderBy(g => g.NormalizedName).ToListAsync(ct);
        var ids = groups.Select(g => g.Id).ToList();
        var members = await MemberCountsAsync(ids, ct);
        var dashboards = await DashboardCountsAsync(groups.Select(g => g.Id.ToString()).ToList(), ct);

        return groups.Select(g =>
        {
            var dto = new UserGroupSummaryDto();
            Fill(dto, g, members, dashboards);
            return dto;
        }).ToList();
    }

    public Task<UserGroupDetailDto> GetAsync(Guid groupId, CancellationToken ct = default) => DetailAsync(groupId, ct);

    public async Task<UserGroupDetailDto> CreateAsync(CreateUserGroupDto dto, string userId, CancellationToken ct = default)
    {
        var name = DashboardNameRules.CleanNameOrThrow(dto.Name, "group");
        var description = DashboardNameRules.CleanDescriptionOrThrow(dto.Description, DashboardNameRules.MaxGroupDescription, "group");
        await EnsureNameFreeAsync(name, null, ct);

        var group = new UserGroup
        {
            Id = Guid.NewGuid(), Name = name, NormalizedName = DashboardNameRules.Normalize(name),
            Description = description, CreatedAt = DateTime.UtcNow, CreatedByUserId = userId,
        };
        _db.UserGroups.Add(group);
        await SaveAsync(group, ct);
        return await DetailAsync(group.Id, ct);
    }

    public async Task<UserGroupDetailDto> UpdateAsync(Guid groupId, UpdateUserGroupDto dto, string userId, CancellationToken ct = default)
    {
        var group = await LoadAsync(groupId, ct);
        var name = DashboardNameRules.CleanNameOrThrow(dto.Name, "group");
        var description = DashboardNameRules.CleanDescriptionOrThrow(dto.Description, DashboardNameRules.MaxGroupDescription, "group");
        await EnsureNameFreeAsync(name, groupId, ct);

        group.Name = name;
        group.NormalizedName = DashboardNameRules.Normalize(name);
        group.Description = description;
        Touch(group, userId);
        await SaveAsync(group, ct);
        return await DetailAsync(groupId, ct);
    }

    /// <summary>
    /// Soft delete. Its members stay; assignments and widget audiences that name it
    /// stay too and match nobody until the group is restored (decision 4).
    /// </summary>
    public async Task DeleteAsync(Guid groupId, string userId, CancellationToken ct = default)
    {
        var group = await LoadAsync(groupId, ct);
        group.IsDeleted = true;
        Touch(group, userId);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<UserGroupDetailDto> RestoreAsync(Guid groupId, string userId, CancellationToken ct = default)
    {
        var group = await _db.UserGroups.IgnoreQueryFilters().FirstOrDefaultAsync(g => g.Id == groupId && g.IsDeleted, ct)
                    ?? throw new KeyNotFoundException("Deleted group not found.");
        if (await _db.UserGroups.AnyAsync(g => g.NormalizedName == group.NormalizedName && g.Id != groupId, ct))
            throw new DashboardConflictException(
                $"A group named \"{group.Name}\" already exists. Rename that one before restoring this one.");

        group.IsDeleted = false;
        Touch(group, userId);
        await SaveAsync(group, ct);
        return await DetailAsync(groupId, ct);
    }

    /// <summary>Adds active users; people already in the group are skipped. 400 for an unknown or inactive user.</summary>
    public async Task<UserGroupDetailDto> AddMembersAsync(Guid groupId, AddUserGroupMembersDto dto, string userId, CancellationToken ct = default)
    {
        var group = await LoadAsync(groupId, ct);
        var requested = (dto.UserIds ?? new List<string>())
            .Select(id => id?.Trim() ?? string.Empty)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (requested.Count == 0 || requested.Any(string.IsNullOrEmpty))
            throw new ArgumentException("Choose at least one user.");
        if (requested.Count > MaxMembersPerRequest)
            throw new ArgumentException($"At most {MaxMembersPerRequest} users can be added at once.");

        var users = await _db.Users.AsNoTracking().Where(u => requested.Contains(u.Id))
            .Select(u => new { u.Id, u.IsActive, u.FirstName, u.LastName }).ToListAsync(ct);
        foreach (var id in requested)
        {
            var user = users.FirstOrDefault(u => string.Equals(u.Id, id, StringComparison.Ordinal))
                       ?? throw new ArgumentException($"User {id} does not exist.");
            if (!user.IsActive)
                throw new ArgumentException($"{$"{user.FirstName} {user.LastName}".Trim()} is inactive and cannot be added.");
        }

        var existing = (await _db.UserGroupMembers.Where(m => m.UserGroupId == groupId).Select(m => m.UserId).ToListAsync(ct))
            .ToHashSet(StringComparer.Ordinal);
        var now = DateTime.UtcNow;
        foreach (var id in requested.Where(id => !existing.Contains(id)))
            _db.UserGroupMembers.Add(new UserGroupMember { UserGroupId = groupId, UserId = id, AddedAt = now, AddedByUserId = userId });
        Touch(group, userId);
        await _db.SaveChangesAsync(ct);
        return await DetailAsync(groupId, ct);
    }

    /// <summary>Deletes the member row; what the group showed them ends on their next request. 404 when they are not a member.</summary>
    public async Task<UserGroupDetailDto> RemoveMemberAsync(Guid groupId, string memberUserId, string userId, CancellationToken ct = default)
    {
        var group = await LoadAsync(groupId, ct);
        var member = await _db.UserGroupMembers.FirstOrDefaultAsync(m => m.UserGroupId == groupId && m.UserId == memberUserId, ct)
                     ?? throw new KeyNotFoundException("This user is not a member of the group.");
        _db.UserGroupMembers.Remove(member);
        Touch(group, userId);
        await _db.SaveChangesAsync(ct);
        return await DetailAsync(groupId, ct);
    }

    // ─────────────────────────────────────────────────────────────────────────

    private async Task<UserGroupDetailDto> DetailAsync(Guid groupId, CancellationToken ct)
    {
        var group = await _db.UserGroups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId, ct)
                    ?? throw new KeyNotFoundException(NotFound);

        var members = await _db.UserGroupMembers.AsNoTracking()
            .Where(m => m.UserGroupId == groupId)
            .Join(_db.Users, m => m.UserId, u => u.Id, (m, u) => new
            {
                m.UserId, u.FirstName, u.LastName, u.Email, u.IsActive, m.AddedAt,
            })
            .ToListAsync(ct);

        var dto = new UserGroupDetailDto
        {
            Members = members
                .Select(m => new UserGroupMemberDto
                {
                    UserId = m.UserId, FullName = $"{m.FirstName} {m.LastName}".Trim(), Email = m.Email,
                    IsActive = m.IsActive, AddedAt = m.AddedAt,
                })
                .OrderBy(m => m.FullName, StringComparer.OrdinalIgnoreCase)
                .ToList(),
        };
        Fill(dto, group,
            new Dictionary<Guid, (int, int)> { [groupId] = (members.Count, members.Count(m => m.IsActive)) },
            await DashboardCountsAsync(new List<string> { groupId.ToString() }, ct));
        return dto;
    }

    private static void Fill(UserGroupSummaryDto dto, UserGroup g,
        IReadOnlyDictionary<Guid, (int All, int Active)> members, IReadOnlyDictionary<string, int> dashboards)
    {
        dto.Id = g.Id;
        dto.Name = g.Name;
        dto.Description = g.Description;
        dto.IsDeleted = g.IsDeleted;
        dto.CreatedAt = g.CreatedAt;
        dto.UpdatedAt = g.UpdatedAt;
        var (all, active) = members.GetValueOrDefault(g.Id);
        dto.MemberCount = all;
        dto.ActiveMemberCount = active;
        dto.DashboardCount = dashboards.GetValueOrDefault(g.Id.ToString());
    }

    private async Task<Dictionary<Guid, (int All, int Active)>> MemberCountsAsync(List<Guid> groupIds, CancellationToken ct) =>
        (await _db.UserGroupMembers.AsNoTracking()
                .Where(m => groupIds.Contains(m.UserGroupId))
                .Join(_db.Users, m => m.UserId, u => u.Id, (m, u) => new { m.UserGroupId, u.IsActive })
                .ToListAsync(ct))
            .GroupBy(m => m.UserGroupId)
            .ToDictionary(g => g.Key, g => (g.Count(), g.Count(m => m.IsActive)));

    /// <summary>Per group id: live dashboards whose assignments or widget audiences name it.</summary>
    private async Task<Dictionary<string, int>> DashboardCountsAsync(List<string> groupIds, CancellationToken ct)
    {
        var assigned = await _db.DashboardAssignments.AsNoTracking()
            .Where(a => a.TargetType == DashboardTargetType.Group && groupIds.Contains(a.TargetId))
            .Join(_db.Dashboards, a => a.DashboardId, d => d.Id, (a, d) => new { a.TargetId, DashboardId = d.Id })
            .ToListAsync(ct);
        var audiences = await _db.DashboardWidgetAudiences.AsNoTracking()
            .Where(a => a.TargetType == DashboardTargetType.Group && groupIds.Contains(a.TargetId))
            .Join(_db.DashboardWidgets, a => a.DashboardWidgetId, w => w.Id, (a, w) => new { a.TargetId, w.DashboardId })
            .Join(_db.Dashboards, x => x.DashboardId, d => d.Id, (x, d) => new { x.TargetId, DashboardId = d.Id })
            .ToListAsync(ct);
        return assigned.Concat(audiences)
            .GroupBy(x => x.TargetId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(x => x.DashboardId).Distinct().Count(), StringComparer.Ordinal);
    }

    private async Task<UserGroup> LoadAsync(Guid groupId, CancellationToken ct) =>
        await _db.UserGroups.FirstOrDefaultAsync(g => g.Id == groupId, ct)   // query filter: not deleted
        ?? throw new KeyNotFoundException(NotFound);

    private static void Touch(UserGroup group, string userId)
    {
        group.UpdatedAt = DateTime.UtcNow;
        group.UpdatedByUserId = userId;
    }

    private async Task EnsureNameFreeAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        var normalized = DashboardNameRules.Normalize(name);
        if (await _db.UserGroups.AnyAsync(g => g.NormalizedName == normalized && (exceptId == null || g.Id != exceptId), ct))
            throw new DashboardConflictException(DashboardNameRules.DuplicateGroupName(name));
    }

    private async Task SaveAsync(UserGroup group, CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            var taken = await _db.UserGroups.AsNoTracking()
                .AnyAsync(g => g.NormalizedName == group.NormalizedName && g.Id != group.Id, ct);
            if (!taken) throw;
            throw new DashboardConflictException(DashboardNameRules.DuplicateGroupName(group.Name));
        }
    }
}
