using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.ProjectClassifications;

/// <summary>
/// WO-2026-12 F-6 (owner decision 1) — a project's owning org unit, which decides its department (AM-1): set on create,
/// kept by a PUT that leaves it out, removed by <c>clearOwnerOrgUnit</c>, never both at once; a new value must be a live
/// org unit. A stored unit deleted later stays until someone changes it.
/// </summary>
public class ProjectOwnerOrgUnitTests : ClassificationTestBase
{
    private static readonly DateTime Start = new(2030, 1, 7, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End   = new(2030, 6, 28, 0, 0, 0, DateTimeKind.Utc);
    private const string Missing = "The owning org unit does not exist or has been deleted.";

    private readonly Guid _unit = Guid.NewGuid(), _other = Guid.NewGuid(), _deleted = Guid.NewGuid();

    public ProjectOwnerOrgUnitTests()
    {
        Db.OrgUnits.AddRange(
            new OrgUnit { Id = _unit, Name = "Academic Affairs", Level = 3 },
            new OrgUnit { Id = _other, Name = "Business Services", Level = 3 },
            new OrgUnit { Id = _deleted, Name = "Closed unit", Level = 3, IsDeleted = true });
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    private Task<ProjectResponseDto> CreateAsync(Guid? owner) =>
        As(Admin, () => Projects().CreateAsync(new ProjectCreateDto
        {
            Name = "Owned project " + Guid.NewGuid().ToString("N")[..6], WorkspaceId = Alpha,
            ProjectType = ProjectType.Operational, Priority = ActionPriority.Medium,
            ProjectManagerUserId = Admin, SponsorUserIds = [Admin],
            PlannedStartDate = Start, PlannedEndDate = End, OwnerOrgUnitId = owner,
        }, Admin, default));

    /// <summary>An update that repeats the stored project (without the owner field), changed by <paramref name="change"/>.</summary>
    private async Task<ProjectResponseDto> UpdateAsync(Guid projectId, Action<ProjectUpdateDto> change)
    {
        var p = await RawProjectAsync(projectId);
        var dto = new ProjectUpdateDto
        {
            Name = p.Name, Description = p.Description, ProjectType = p.ProjectType, Status = p.Status,
            Priority = p.Priority, ProjectManagerUserId = p.ProjectManagerUserId, SponsorUserIds = [Admin],
            PlannedStartDate = p.PlannedStartDate, PlannedEndDate = p.PlannedEndDate, ActualStartDate = p.ActualStartDate,
        };
        change(dto);
        return await As(Admin, () => Projects().UpdateAsync(projectId, dto, default));
    }

    private async Task<Guid> OwnedProjectAsync(Guid? owner)
    {
        var project = await AddProjectAsync(Alpha);
        var row = Db.Projects.Single(p => p.Id == project.Id);
        row.OwnerOrgUnitId = owner;
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
        return project.Id;
    }

    [Fact]
    public async Task Create_stores_a_live_owner_and_an_empty_id_means_none()
    {
        var owned = await CreateAsync(_unit);
        var none  = await CreateAsync(Guid.Empty);

        (owned.OwnerOrgUnitId, owned.OwnerOrgUnitName).Should().Be((_unit, "Academic Affairs"));
        (await RawProjectAsync(owned.Id)).OwnerOrgUnitId.Should().Be(_unit);
        (await RawProjectAsync(none.Id)).OwnerOrgUnitId.Should().BeNull();
    }

    [Fact]
    public async Task Create_refuses_a_deleted_or_unknown_org_unit()
    {
        var deleted = () => CreateAsync(_deleted);
        var unknown = () => CreateAsync(Guid.NewGuid());

        (await deleted.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().Be(Missing);
        (await unknown.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().Be(Missing);
        Db.Projects.Should().BeEmpty();
    }

    [Fact]
    public async Task An_update_without_the_field_keeps_the_owner()
    {
        var id = await OwnedProjectAsync(_unit);

        var updated = await UpdateAsync(id, d => d.Description = "Edited");

        updated.OwnerOrgUnitId.Should().Be(_unit);
        (await RawProjectAsync(id)).OwnerOrgUnitId.Should().Be(_unit);
    }

    [Fact]
    public async Task An_update_changes_the_owner_to_another_live_unit_and_clears_it_on_request()
    {
        var id = await OwnedProjectAsync(_unit);

        var moved = await UpdateAsync(id, d => d.OwnerOrgUnitId = _other);
        var cleared = await UpdateAsync(id, d => d.ClearOwnerOrgUnit = true);

        moved.OwnerOrgUnitId.Should().Be(_other);
        cleared.OwnerOrgUnitId.Should().BeNull();
        (await RawProjectAsync(id)).OwnerOrgUnitId.Should().BeNull();
    }

    [Fact]
    public async Task An_update_refuses_a_deleted_unit_and_both_fields_at_once_and_changes_nothing()
    {
        var id = await OwnedProjectAsync(_unit);

        var deleted = () => UpdateAsync(id, d => d.OwnerOrgUnitId = _deleted);
        var both = () => UpdateAsync(id, d => { d.OwnerOrgUnitId = _other; d.ClearOwnerOrgUnit = true; });

        (await deleted.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().Be(Missing);
        (await both.Should().ThrowAsync<ArgumentException>()).Which.Message
            .Should().Be("Send either an owning org unit or clearOwnerOrgUnit, not both.");
        (await RawProjectAsync(id)).OwnerOrgUnitId.Should().Be(_unit);
    }

    [Fact]
    public async Task A_stored_owner_deleted_later_is_kept_when_sent_back_unchanged()
    {
        var id = await OwnedProjectAsync(_deleted);

        var resent = await UpdateAsync(id, d => d.OwnerOrgUnitId = _deleted);
        var left = await UpdateAsync(id, d => d.Description = "Edited");

        resent.OwnerOrgUnitId.Should().Be(_deleted);
        left.OwnerOrgUnitId.Should().Be(_deleted);
        (await RawProjectAsync(id)).OwnerOrgUnitId.Should().Be(_deleted);
    }
}
