using System.Reflection;
using ActionTracker.API.Controllers;
using ActionTracker.Infrastructure.Authorization;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectDecisions;

/// <summary>
/// WO-2026-12 F-3: reads need Projects.View, writes Projects.Edit — except deciding, which the owner, a
/// sponsor or an Admin does with Projects.View (Team Members hold no Projects.Edit in production). The
/// service guards come on top. A new endpoint added without its policy fails here.
/// </summary>
public class ProjectDecisionsControllerPolicyTests
{
    private static readonly Dictionary<string, string> ProjectRoutes = new()
    {
        [nameof(ProjectDecisionsController.GetAll)]             = PermissionPolicies.ProjectsView,
        [nameof(ProjectDecisionsController.GetStats)]           = PermissionPolicies.ProjectsView,
        [nameof(ProjectDecisionsController.Get)]                = PermissionPolicies.ProjectsView,
        [nameof(ProjectDecisionsController.GetOwnerCandidates)] = PermissionPolicies.ProjectsEdit,
        [nameof(ProjectDecisionsController.Create)]             = PermissionPolicies.ProjectsEdit,
        [nameof(ProjectDecisionsController.Update)]             = PermissionPolicies.ProjectsEdit,
        [nameof(ProjectDecisionsController.Withdraw)]           = PermissionPolicies.ProjectsEdit,
        [nameof(ProjectDecisionsController.Decide)]             = PermissionPolicies.ProjectsView,
        [nameof(ProjectDecisionsController.Delete)]             = PermissionPolicies.ProjectsEdit,
        [nameof(ProjectDecisionsController.Restore)]            = PermissionPolicies.ProjectsEdit,
    };

    private static readonly Dictionary<string, string> MineRoutes = new()
    {
        [nameof(DecisionsController.GetMine)] = PermissionPolicies.ProjectsView,
    };

    [Theory]
    [InlineData(typeof(ProjectDecisionsController))]
    [InlineData(typeof(DecisionsController))]
    public void Every_action_carries_exactly_its_policy_and_nothing_is_anonymous(Type controller)
    {
        var expected = controller == typeof(DecisionsController) ? MineRoutes : ProjectRoutes;
        var actions = controller
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
            .ToList();

        actions.Select(a => a.Name).Should().BeEquivalentTo(expected.Keys,
            "a new endpoint must be added to this test together with its policy");
        foreach (var action in actions)
        {
            action.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy)
                .Should().Equal(new[] { expected[action.Name] }, $"{controller.Name}.{action.Name} must carry its policy");
        }

        controller.GetCustomAttributes<AuthorizeAttribute>().Should().ContainSingle("the controller requires a signed-in caller");
        controller.GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty();
        actions.SelectMany(a => a.GetCustomAttributes<AllowAnonymousAttribute>()).Should().BeEmpty();
    }
}
