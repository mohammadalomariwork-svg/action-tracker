using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Snapshots;
using ActionTracker.Application.Features.DataSync;
using ActionTracker.Application.Features.DataSync.DTOs;
using ActionTracker.Domain.Constants;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 F-7 — the weekly snapshot's entry point runs without a signed-in user, so no controller may reach it:
/// it is internal to the Application assembly (which grants no other assembly its internals), no controller depends
/// on the job's types, the snapshots have no HTTP route, and the wired job refuses inside a request. "Run now" only
/// enqueues (the test host's scheduler does nothing) and writes no snapshot; the job is seeded disabled.
/// </summary>
public class PortfolioSnapshotEntryPointTests : TagsIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public PortfolioSnapshotEntryPointTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly Assembly ApplicationAssembly = typeof(PortfolioSource).Assembly;
    private static readonly Assembly ApiAssembly = typeof(ActionTracker.API.Controllers.DataSyncController).Assembly;

    [Fact]
    public void The_entry_point_is_internal_and_no_assembly_sees_the_internals()
    {
        var method = typeof(PortfolioSource).GetMethod(
            "ComputeSnapshotFiguresAsync", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        method.Should().NotBeNull();
        method!.IsAssembly.Should().BeTrue("internal — callable from the Application assembly only");
        typeof(IPortfolioSource).GetMethods().Select(m => m.Name).Should().NotContain("ComputeSnapshotFiguresAsync");

        ApplicationAssembly.GetCustomAttributes<InternalsVisibleToAttribute>().Should().BeEmpty();
        ApplicationAssembly.GetType("ActionTracker.Application.Features.Dashboards.Snapshots.PortfolioSnapshotFigures")!
            .IsPublic.Should().BeFalse();
        ApplicationAssembly.GetType("ActionTracker.Application.Features.Dashboards.Snapshots.ProjectSnapshotWriter")!
            .IsPublic.Should().BeFalse();
    }

    [Fact]
    public void No_controller_depends_on_the_job_or_the_snapshots()
    {
        var forbidden = new[]
        {
            typeof(PortfolioSource), typeof(PortfolioSnapshotJobHandler), typeof(IDataSyncJobHandler),
            typeof(IEnumerable<IDataSyncJobHandler>), typeof(IDataSyncJobRunner), typeof(IProjectSnapshotWriteLock),
            typeof(IProjectSnapshotReader), typeof(ProjectSnapshotReader), typeof(IBackgroundContext),
        };
        var controllers = ApiAssembly.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract).ToList();
        controllers.Should().NotBeEmpty();

        foreach (var controller in controllers)
        {
            var dependencies = controller.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
                .Concat(controller.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Select(f => f.FieldType))
                .Concat(controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                    .SelectMany(m => m.GetParameters()).Select(p => p.ParameterType));
            dependencies.Should().NotContain(t => forbidden.Contains(t), controller.Name);
        }
    }

    [Fact]
    public async Task Wired_into_the_API_the_job_refuses_inside_a_request()
    {
        using var scope = Factory.Services.CreateScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var handler = scope.ServiceProvider.GetServices<IDataSyncJobHandler>().OfType<PortfolioSnapshotJobHandler>().Single();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var before = await db.ProjectSnapshots.IgnoreQueryFilters().CountAsync();

        accessor.HttpContext = new DefaultHttpContext();   // a request, signed in or not
        try
        {
            scope.ServiceProvider.GetRequiredService<IBackgroundContext>().IsBackground.Should().BeFalse();
            var act = () => handler.ExecuteAsync(default);
            await act.Should().ThrowAsync<PortfolioSnapshotContextException>();
        }
        finally
        {
            accessor.HttpContext = null;
        }

        (await db.ProjectSnapshots.IgnoreQueryFilters().CountAsync()).Should().Be(before);
    }

    [Fact]
    public async Task The_job_is_seeded_disabled_and_run_now_only_enqueues()
    {
        var admin = await SignInAsync("f7-admin", AppRoles.Admin);

        var list = await SendAsync(HttpMethod.Get, "/api/data-sync/jobs", admin);
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var job = (await ReadAsync<List<DataSyncJobDto>>(list)).Single(j => j.JobKey == "portfolio-snapshot");
        job.IsEnabled.Should().BeFalse();
        job.CronExpression.Should().Be("0 18 * * 5");
        job.TimeZoneId.Should().Be("Arabian Standard Time");
        job.HasHandler.Should().BeTrue();

        int Snapshots()
        {
            using var scope = Factory.Services.CreateScope();
            return scope.ServiceProvider.GetRequiredService<IAppDbContext>().ProjectSnapshots.IgnoreQueryFilters().Count();
        }
        var before = Snapshots();

        var run = await SendAsync(HttpMethod.Post, $"/api/data-sync/jobs/{job.Id}/run", admin);
        run.StatusCode.Should().Be(HttpStatusCode.Accepted);
        Snapshots().Should().Be(before, "a request never computes or writes a snapshot");

        var probe = await SendAsync(HttpMethod.Post, $"/api/data-sync/jobs/{job.Id}/probe", admin);
        probe.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await ReadAsync<DataSyncProbeResultDto>(probe);
        result.HasColumnMapping.Should().BeFalse();
        result.SourceReachable.Should().BeTrue();
        result.TargetReachable.Should().BeTrue();
        result.Note.Should().StartWith("Counts are of the projects you can see.");

        var again = await SendAsync(HttpMethod.Get, $"/api/data-sync/jobs/{job.Id}", admin);
        (await ReadAsync<DataSyncJobDto>(again)).IsEnabled.Should().BeFalse("running it does not enable it");
    }
}
