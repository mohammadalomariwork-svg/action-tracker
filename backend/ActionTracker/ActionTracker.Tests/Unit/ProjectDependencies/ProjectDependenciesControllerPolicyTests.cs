using System.Reflection;
using ActionTracker.API.Controllers;
using ActionTracker.Infrastructure.Authorization;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectDependencies;

/// <summary>
/// WO-2026-12 F-4: dependency reads need Projects.View, the candidates and every write Projects.Edit
/// (the service's manage guard comes on top); planning periods are managed under Calendars.* (restore
/// with Calendars.Edit) and read through a project with Projects.View. A new endpoint added without
/// its policy fails here.
/// </summary>
public class ProjectDependenciesControllerPolicyTests
{
    private static readonly Dictionary<Type, Dictionary<string, string>> Expected = new()
    {
        [typeof(ProjectDependenciesController)] = new()
        {
            [nameof(ProjectDependenciesController.GetAll)]        = PermissionPolicies.ProjectsView,
            [nameof(ProjectDependenciesController.GetCandidates)] = PermissionPolicies.ProjectsEdit,
            [nameof(ProjectDependenciesController.Create)]        = PermissionPolicies.ProjectsEdit,
            [nameof(ProjectDependenciesController.Delete)]        = PermissionPolicies.ProjectsEdit,
        },
        [typeof(PlanningPeriodsController)] = new()
        {
            [nameof(PlanningPeriodsController.GetAll)]  = PermissionPolicies.CalendarsView,
            [nameof(PlanningPeriodsController.Get)]     = PermissionPolicies.CalendarsView,
            [nameof(PlanningPeriodsController.Create)]  = PermissionPolicies.CalendarsCreate,
            [nameof(PlanningPeriodsController.Update)]  = PermissionPolicies.CalendarsEdit,
            [nameof(PlanningPeriodsController.Delete)]  = PermissionPolicies.CalendarsDelete,
            [nameof(PlanningPeriodsController.Restore)] = PermissionPolicies.CalendarsEdit,
        },
        [typeof(ProjectPlanningPeriodsController)] = new()
        {
            [nameof(ProjectPlanningPeriodsController.GetAll)] = PermissionPolicies.ProjectsView,
        },
    };

    [Theory]
    [InlineData(typeof(ProjectDependenciesController))]
    [InlineData(typeof(PlanningPeriodsController))]
    [InlineData(typeof(ProjectPlanningPeriodsController))]
    public void Every_action_carries_exactly_its_policy_and_nothing_is_anonymous(Type controller)
    {
        var expected = Expected[controller];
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
