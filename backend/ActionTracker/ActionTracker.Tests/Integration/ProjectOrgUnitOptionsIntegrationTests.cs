using System.Net;
using ActionTracker.Application.Features.Workspaces.DTOs;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 F-6: <c>GET /api/projects/org-unit-options</c> — the project forms' "Owning org unit" list. Needs
/// <c>Projects.View</c> (seeded grants: Team Member has it, Viewer has not); every live org unit in tree order
/// (a child right after its parent), never a deleted one.
/// </summary>
public class ProjectOrgUnitOptionsIntegrationTests
    : TagsIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    private const string Url = "/api/projects/org-unit-options";

    public ProjectOrgUnitOptionsIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Projects_View_lists_the_live_org_units_in_tree_order()
    {
        var n = Guid.NewGuid().ToString("N")[..6];
        var team   = await SignInAsync($"f6.orgunits.team.{n}", AppRoles.TeamMember);
        var viewer = await SignInAsync($"f6.orgunits.viewer.{n}", AppRoles.Viewer);

        var parent  = new OrgUnit { Id = Guid.NewGuid(), Name = $"F-6 parent {n}", Level = 1, CreatedAt = DateTime.UtcNow };
        var child   = new OrgUnit { Id = Guid.NewGuid(), Name = $"F-6 child {n}", Level = 2, ParentId = parent.Id, CreatedAt = DateTime.UtcNow };
        var deleted = new OrgUnit { Id = Guid.NewGuid(), Name = $"F-6 deleted {n}", Level = 2, ParentId = parent.Id, IsDeleted = true, CreatedAt = DateTime.UtcNow };
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.OrgUnits.AddRange(parent, child, deleted);
            await db.SaveChangesAsync();
        }

        (await SendAsync(HttpMethod.Get, Url, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await SendAsync(HttpMethod.Get, Url, viewer)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var response = await SendAsync(HttpMethod.Get, Url, team);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var options = await ReadAsync<List<OrgUnitDropdownItemDto>>(response);

        var ids = options.Select(o => o.Id).ToList();
        ids.Should().Contain(parent.Id.ToString()).And.Contain(child.Id.ToString());
        ids.Should().NotContain(deleted.Id.ToString(), "a deleted org unit cannot own a project");
        ids.IndexOf(child.Id.ToString()).Should().Be(ids.IndexOf(parent.Id.ToString()) + 1, "a child follows its parent");
        options.Single(o => o.Id == child.Id.ToString()).Level.Should().Be(2);
    }
}
