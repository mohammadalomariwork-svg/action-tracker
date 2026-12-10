using System.Reflection;
using System.Security.Claims;
using System.Text.RegularExpressions;
using ActionTracker.API.Controllers;
using ActionTracker.API.Extensions;
using ActionTracker.Application.Features.OutlookAddin;
using ActionTracker.Application.Features.OutlookAddin.DTOs;
using ActionTracker.Infrastructure.Authorization;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.RateLimiting;

namespace ActionTracker.Tests.Unit.OutlookAddin;

/// <summary>
/// WO-2026-13 O-6 — the security review's checks on the code itself: <c>OutlookAddin.Use</c> on every
/// route of the add-in's controller and nothing anonymous (a reflection test over the controller); the
/// convert routes carry their create policy and the rate limit; <c>links</c> reads the message id from
/// the body only, and since O-6-02 <c>targets/assignees</c> the e-mail's addresses too — no route reads
/// anything of the e-mail from an address; the limiter's settings (30 per user per 10 minutes); the log
/// line's values.
/// </summary>
public class OutlookAddinHardeningTests
{
    private static readonly Type Controller = typeof(OutlookAddinController);

    private static IEnumerable<MethodInfo> Actions() =>
        Controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any());

    [Fact]
    public void Every_route_of_the_add_in_needs_OutlookAddin_Use_and_none_is_anonymous()
    {
        Controller.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy)
            .Should().ContainSingle().Which.Should().Be(PermissionPolicies.OutlookAddinUse);
        Controller.GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty();

        // Every public method is a route, each with exactly one HTTP method, none anonymous.
        var publicMethods = Controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
        Actions().Should().HaveCount(publicMethods.Length).And.HaveCount(8);
        foreach (var action in Actions())
        {
            action.GetCustomAttributes<HttpMethodAttribute>().Should().ContainSingle(action.Name);
            action.GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty(action.Name);
        }
    }

    [Theory]
    [InlineData(nameof(OutlookAddinController.ConvertToActionItem), "action-items", PermissionPolicies.ActionItemsCreate)]
    [InlineData(nameof(OutlookAddinController.ConvertToProject), "projects", PermissionPolicies.ProjectsCreate)]
    public void The_convert_routes_carry_the_web_create_policy_and_the_rate_limit(string name, string template, string policy)
    {
        var action = Controller.GetMethod(name)!;
        action.GetCustomAttribute<HttpPostAttribute>()!.Template.Should().Be(template);
        action.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy).Should().Equal(policy);
        action.GetCustomAttribute<EnableRateLimitingAttribute>()!.PolicyName.Should().Be(OutlookAddinRateLimiting.ConvertPolicy);
    }

    [Fact]
    public void Only_the_convert_routes_are_rate_limited()
    {
        Actions().Where(a => a.GetCustomAttribute<EnableRateLimitingAttribute>() is not null).Select(a => a.Name)
            .Should().BeEquivalentTo(nameof(OutlookAddinController.ConvertToActionItem), nameof(OutlookAddinController.ConvertToProject));
        Controller.GetCustomAttribute<EnableRateLimitingAttribute>().Should().BeNull();
    }

    [Fact]
    public void Links_is_a_POST_that_reads_the_message_id_from_the_body_only()
    {
        var links = Controller.GetMethod(nameof(OutlookAddinController.Links))!;
        links.GetCustomAttributes<HttpMethodAttribute>().Should().ContainSingle()
            .Which.Should().BeOfType<HttpPostAttribute>().Which.Template.Should().Be("links");
        var parameters = links.GetParameters().Where(p => p.ParameterType != typeof(CancellationToken)).ToList();
        parameters.Should().ContainSingle();
        parameters[0].ParameterType.Should().Be(typeof(EmailLinksQueryDto));
        parameters[0].GetCustomAttribute<FromBodyAttribute>().Should().NotBeNull();
        links.GetParameters().Should().NotContain(p => p.GetCustomAttribute<FromQueryAttribute>() != null);
    }

    [Fact]
    public void Assignees_is_a_POST_that_reads_the_place_and_the_addresses_from_the_body_only()
    {
        var assignees = Controller.GetMethod(nameof(OutlookAddinController.Assignees))!;
        assignees.GetCustomAttributes<HttpMethodAttribute>().Should().ContainSingle()
            .Which.Should().BeOfType<HttpPostAttribute>().Which.Template.Should().Be("targets/assignees");
        var parameters = assignees.GetParameters().Where(p => p.ParameterType != typeof(CancellationToken)).ToList();
        parameters.Should().ContainSingle();
        parameters[0].ParameterType.Should().Be(typeof(AssigneeTargetsQueryDto));
        parameters[0].GetCustomAttribute<FromBodyAttribute>().Should().NotBeNull();
    }

    [Fact]
    public void No_route_reads_anything_of_the_e_mail_from_the_address()
    {
        // What a route reads from its address (query and route values): none of it may be a value of the
        // e-mail — the message id, an address, the subject, the sender. Bodies and forms are not addresses.
        var fromAddress = Actions().SelectMany(a => a.GetParameters()
                .Where(p => p.ParameterType != typeof(CancellationToken)
                    && p.GetCustomAttribute<FromBodyAttribute>() is null
                    && p.GetCustomAttribute<FromFormAttribute>() is null)
                .Select(p => $"{a.Name}.{p.Name}"))
            .ToList();
        fromAddress.Should().BeEquivalentTo(
            $"{nameof(OutlookAddinController.WorkspaceTargets)}.kind",
            $"{nameof(OutlookAddinController.ProjectTargets)}.search",
            $"{nameof(OutlookAddinController.ProjectTargets)}.page",
            $"{nameof(OutlookAddinController.ProjectTargets)}.pageSize",
            $"{nameof(OutlookAddinController.Milestones)}.projectId");
    }

    [Fact]
    public void The_record_pages_e_mail_route_needs_a_signed_in_user()
    {
        typeof(EmailLinksController).GetCustomAttributes<AuthorizeAttribute>().Should().NotBeEmpty();
        typeof(EmailLinksController).GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty();
        typeof(EmailLinksController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Should().NotContain(m => m.GetCustomAttributes<AllowAnonymousAttribute>().Any());
    }

    // ── The limiter (owner decision 2) ───────────────────────────────────────

    [Fact]
    public void Each_user_may_send_30_requests_in_a_sliding_10_minute_window_with_no_queue()
    {
        var options = OutlookAddinRateLimiting.LimiterOptions();
        options.PermitLimit.Should().Be(30);
        options.Window.Should().Be(TimeSpan.FromMinutes(10));
        options.SegmentsPerWindow.Should().Be(10);
        options.QueueLimit.Should().Be(0);
        options.AutoReplenishment.Should().BeTrue();
    }

    private static HttpContext As(string? userId)
    {
        var context = new DefaultHttpContext();
        if (userId is not null)
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test"));
        return context;
    }

    [Fact]
    public void Each_user_has_a_bucket_of_their_own()
    {
        OutlookAddinRateLimiting.PartitionKey(As("u-1")).Should().Be("user:u-1");
        OutlookAddinRateLimiting.PartitionKey(As("u-2")).Should().NotBe(OutlookAddinRateLimiting.PartitionKey(As("u-1")));
        OutlookAddinRateLimiting.PartitionKey(As(null)).Should().Be("anonymous");
    }

    // ── The log line ─────────────────────────────────────────────────────────

    [Fact]
    public void The_log_line_carries_exactly_six_values_and_none_of_the_e_mail()
    {
        Regex.Matches(ConversionLogRules.Template, @"\{(\w+)\}").Select(m => m.Groups[1].Value)
            .Should().Equal("UserId", "EntityType", "EntityId", "FilesAttached", "FilesSkipped", "Client");
    }

    [Theory]
    [InlineData("PC", "PC")]
    [InlineData("officeonline", "OfficeOnline")]
    [InlineData(" Mac ", "Mac")]
    [InlineData("IOS", "iOS")]
    [InlineData(null, ConversionLogRules.UnknownClient)]
    [InlineData("", ConversionLogRules.UnknownClient)]
    [InlineData("Outlook", ConversionLogRules.UnknownClient)]
    [InlineData("PC\nforged line", ConversionLogRules.UnknownClient)]
    public void The_client_is_one_of_the_Office_platforms_or_unknown(string? sent, string logged) =>
        ConversionLogRules.Client(sent).Should().Be(logged);

    [Fact]
    public void Files_are_counted_as_attached_and_skipped()
    {
        ConversionLogRules.Files([
            new ConvertedFileDto { Status = ConvertedFileStatus.Attached },
            new ConvertedFileDto { Status = ConvertedFileStatus.Skipped },
            new ConvertedFileDto { Status = ConvertedFileStatus.Attached },
        ]).Should().Be((2, 1));
        ConversionLogRules.Files([]).Should().Be((0, 0));
    }
}
