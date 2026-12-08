using System.Net;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 AM-9, separate fix between F-6 step 1 and step 2: a project's risks are soft-deleted and restored with
/// the project (same save, the project's delete stamp — a risk deleted on its own earlier stays deleted), and every
/// risk route answers 404 for a deleted project, a project the caller cannot see, and a risk of another project.
/// P-2 world: private workspace W, project P with risk R, sibling S with risk RS.
/// </summary>
public class ProjectRisksFollowProjectIntegrationTests
    : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public ProjectRisksFollowProjectIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static object RiskPost(Guid projectId) => new
    {
        projectId, title = "New risk", description = "New", category = "General", probabilityScore = 2, impactScore = 3,
    };

    private static readonly object RiskPut = new
    {
        title = "Changed", description = "Changed", category = "General", probabilityScore = 3, impactScore = 3, status = "Open",
    };

    /// <summary>Every route of <c>ProjectRisksController</c>, against project <paramref name="projectId"/> and risk <paramref name="riskId"/>.</summary>
    private static IEnumerable<(string Name, HttpMethod Method, string Url, object? Body)> Routes(Guid projectId, Guid riskId)
    {
        var b = $"/api/projects/{projectId}/risks";
        yield return ("list", HttpMethod.Get, b, null);
        yield return ("stats", HttpMethod.Get, $"{b}/stats", null);
        yield return ("get", HttpMethod.Get, $"{b}/{riskId}", null);
        yield return ("create", HttpMethod.Post, b, RiskPost(projectId));
        yield return ("update", HttpMethod.Put, $"{b}/{riskId}", RiskPut);
        yield return ("delete", HttpMethod.Delete, $"{b}/{riskId}", null);
        yield return ("restore", HttpMethod.Patch, $"{b}/{riskId}/restore", null);
    }

    private async Task<Dictionary<string, HttpStatusCode>> StatusesAsync(Guid projectId, Guid riskId, Session as_)
    {
        var result = new Dictionary<string, HttpStatusCode>();
        foreach (var (name, method, url, body) in Routes(projectId, riskId))
            result[name] = await StatusAsync(method, url, as_, body);
        return result;
    }

    private static Dictionary<string, HttpStatusCode> All(HttpStatusCode status) =>
        Routes(Guid.Empty, Guid.Empty).ToDictionary(r => r.Name, _ => status);

    private async Task<List<ProjectRisk>> RisksAsync(params Guid[] projectIds)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.ProjectRisks.IgnoreQueryFilters().AsNoTracking()
            .Where(r => projectIds.Contains(r.ProjectId)).OrderBy(r => r.Title).ToListAsync();
    }

    private async Task<DateTime?> ProjectStampAsync(Guid projectId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.Projects.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == projectId)).UpdatedAt;
    }

    /// <summary>The world's workspace admin also holds Admin: every permission, and they see W as its admin.</summary>
    private async Task<World> WorldAsync()
    {
        var w = await BuildWorldAsync();
        await AddRoleAsync(w.WsAdmin, AppRoles.Admin);
        return w;
    }

    [Fact]
    public async Task Deleting_a_project_soft_deletes_its_live_risks_in_the_same_save_and_restoring_it_brings_back_only_those()
    {
        var w = await WorldAsync();
        // A second risk of P, deleted on its own before the project: it must stay deleted after the restore.
        var earlier = await SendAsync(HttpMethod.Post, $"/api/projects/{w.ProjectId}/risks", w.WsAdmin, RiskPost(w.ProjectId));
        earlier.StatusCode.Should().Be(HttpStatusCode.Created, await earlier.Content.ReadAsStringAsync());
        var earlierId = (await RisksAsync(w.ProjectId)).Single(r => r.Title == "New risk").Id;
        (await StatusAsync(HttpMethod.Delete, $"/api/projects/{w.ProjectId}/risks/{earlierId}", w.WsAdmin)).Should().Be(HttpStatusCode.NoContent);
        var earlierStamp = (await RisksAsync(w.ProjectId)).Single(r => r.Id == earlierId).UpdatedAt;

        (await StatusAsync(HttpMethod.Delete, $"/api/projects/{w.ProjectId}", w.WsAdmin)).Should().Be(HttpStatusCode.NoContent);

        var deletedAt = await ProjectStampAsync(w.ProjectId);
        var afterDelete = await RisksAsync(w.ProjectId, w.SiblingId);
        afterDelete.Single(r => r.Id == w.RiskId).Should().Match<ProjectRisk>(r => r.IsDeleted && r.UpdatedAt == deletedAt,
            "the live risk goes with its project, stamped by the project's save");
        afterDelete.Single(r => r.Id == earlierId).Should().Match<ProjectRisk>(r => r.IsDeleted && r.UpdatedAt == earlierStamp,
            "a risk deleted earlier keeps its own stamp");
        afterDelete.Single(r => r.Id == w.SiblingRiskId).IsDeleted.Should().BeFalse("another project's risk is untouched");

        (await StatusAsync(HttpMethod.Patch, $"/api/projects/{w.ProjectId}/restore", w.WsAdmin)).Should().Be(HttpStatusCode.NoContent);

        var afterRestore = await RisksAsync(w.ProjectId);
        afterRestore.Single(r => r.Id == w.RiskId).IsDeleted.Should().BeFalse("deleted with the project, restored with it");
        afterRestore.Single(r => r.Id == earlierId).IsDeleted.Should().BeTrue("deleted on its own earlier: stays deleted");
        var list = await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/risks", w.WsAdmin);
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        (await list.Content.ReadAsStringAsync()).Should().Contain(w.RiskId.ToString()).And.NotContain(earlierId.ToString());
    }

    [Fact]
    public async Task Every_risk_route_answers_404_for_a_deleted_project_and_changes_nothing()
    {
        var w = await WorldAsync();
        (await StatusAsync(HttpMethod.Delete, $"/api/projects/{w.ProjectId}", w.WsAdmin)).Should().Be(HttpStatusCode.NoContent);
        var before = await RisksAsync(w.ProjectId);

        (await StatusesAsync(w.ProjectId, w.RiskId, w.WsAdmin)).Should().Equal(All(HttpStatusCode.NotFound));
        (await StatusesAsync(w.ProjectId, w.RiskId, w.Lead)).Should().Equal(All(HttpStatusCode.NotFound));

        (await RisksAsync(w.ProjectId)).Should().BeEquivalentTo(before, "no route wrote to a deleted project's risks");
    }

    [Fact]
    public async Task Every_risk_route_answers_404_for_a_project_the_caller_cannot_see()
    {
        var w = await WorldAsync();
        // An Admin outside the private workspace: every permission, but the project is hidden from them.
        var admin = await SignInAsync($"rf.admin.{Guid.NewGuid():N}"[..20], AppRoles.Admin);
        var before = await RisksAsync(w.ProjectId);

        (await StatusesAsync(w.ProjectId, w.RiskId, admin)).Should().Equal(All(HttpStatusCode.NotFound));

        (await RisksAsync(w.ProjectId)).Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task A_risk_reached_through_another_project_s_route_is_404_and_changes_nothing()
    {
        var w = await WorldAsync();
        var before = await RisksAsync(w.ProjectId, w.SiblingId);

        var statuses = await StatusesAsync(w.SiblingId, w.RiskId, w.WsAdmin);   // R belongs to P, not to S
        statuses.Where(s => s.Key is "get" or "update" or "delete" or "restore")
            .Should().OnlyContain(s => s.Value == HttpStatusCode.NotFound);

        var after = await RisksAsync(w.ProjectId, w.SiblingId);
        after.Single(r => r.Id == w.RiskId).Should().BeEquivalentTo(before.Single(r => r.Id == w.RiskId));
    }

    [Fact]
    public async Task On_a_live_visible_project_the_routes_answer_as_before()
    {
        var w = await WorldAsync();

        var statuses = await StatusesAsync(w.ProjectId, w.RiskId, w.WsAdmin);

        statuses.Should().Equal(new Dictionary<string, HttpStatusCode>
        {
            ["list"] = HttpStatusCode.OK, ["stats"] = HttpStatusCode.OK, ["get"] = HttpStatusCode.OK,
            ["create"] = HttpStatusCode.Created, ["update"] = HttpStatusCode.OK, ["delete"] = HttpStatusCode.NoContent,
            ["restore"] = HttpStatusCode.NoContent,
        });
        (await RisksAsync(w.ProjectId)).Single(r => r.Id == w.RiskId).Should().Match<ProjectRisk>(r => !r.IsDeleted && r.Title == "Changed");
    }
}
