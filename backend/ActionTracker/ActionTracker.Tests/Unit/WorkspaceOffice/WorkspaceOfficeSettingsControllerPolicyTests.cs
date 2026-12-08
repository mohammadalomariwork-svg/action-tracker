using System.Reflection;
using ActionTracker.API.Controllers;
using ActionTracker.API.Filters;
using ActionTracker.Infrastructure.Authorization;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace ActionTracker.Tests.Unit.WorkspaceOffice;

/// <summary>
/// WO-2026-12 F-6: the office settings of a workspace — reads need Workspaces.View, writes Workspaces.Edit and the
/// settings filter (this workspace's admins or the Admin role); the controller checks the workspace-level rule. The
/// service guards come on top. A new endpoint added without its policy fails here.
/// </summary>
public class WorkspaceOfficeSettingsControllerPolicyTests
{
    private static readonly Dictionary<string, string> Expected = new()
    {
        [nameof(WorkspaceOfficeSettingsController.GetHealthThresholds)] = PermissionPolicies.WorkspacesView,
        [nameof(WorkspaceOfficeSettingsController.SetHealthThresholds)] = PermissionPolicies.WorkspacesEdit,
        [nameof(WorkspaceOfficeSettingsController.GetOfficeStaff)]      = PermissionPolicies.WorkspacesView,
        [nameof(WorkspaceOfficeSettingsController.AddOfficeStaff)]      = PermissionPolicies.WorkspacesEdit,
        [nameof(WorkspaceOfficeSettingsController.RemoveOfficeStaff)]   = PermissionPolicies.WorkspacesEdit,
    };

    [Fact]
    public void Every_action_carries_exactly_its_policy_and_the_writes_the_settings_filter()
    {
        var controller = typeof(WorkspaceOfficeSettingsController);
        var actions = controller
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
            .ToList();

        actions.Select(a => a.Name).Should().BeEquivalentTo(Expected.Keys,
            "a new endpoint must be added to this test together with its policy");
        foreach (var action in actions)
        {
            action.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy)
                .Should().Equal(new[] { Expected[action.Name] }, $"{action.Name} must carry its policy");
            var isWrite = Expected[action.Name] == PermissionPolicies.WorkspacesEdit;
            (action.GetCustomAttribute<WorkspaceSettingsAccessAttribute>() is not null)
                .Should().Be(isWrite, $"{action.Name}: only the writes carry the settings filter");
        }

        controller.GetCustomAttributes<AuthorizeAttribute>().Should().ContainSingle("the controller requires a signed-in caller");
        controller.GetCustomAttribute<WorkspaceLevelAccessAttribute>().Should().NotBeNull("a workspace route reads at workspace level");
        controller.GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty();
        actions.SelectMany(a => a.GetCustomAttributes<AllowAnonymousAttribute>()).Should().BeEmpty();
    }
}
