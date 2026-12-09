using System.Diagnostics;
using System.Globalization;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.DataSync;
using ActionTracker.Application.Features.DataSync.DTOs;
using ActionTracker.Application.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Application.Features.Dashboards.Snapshots;

/// <summary>
/// The weekly portfolio snapshot (WO-2026-12 F-7) as a Data Sync job (<c>portfolio-snapshot</c>): Admin Panel →
/// Data Sync gives it its schedule, enable switch, "Run now" and run history. Seeded <b>disabled</b>, Fridays
/// 18:00 Gulf Standard Time (UTC+4, the zone of Asia/Dubai). Hangfire runs it without a signed-in user; the portfolio source's internal entry point
/// refuses anything else. The run record carries no counts and no raw error text — a run covers projects of
/// private workspaces that a reader of the history may not see; the counts and errors go to the server log.
/// </summary>
public sealed class PortfolioSnapshotJobHandler : IDataSyncJobHandler
{
    public const string Key = "portfolio-snapshot";

    /// <summary>The run history's message for any failure (the cause is in the server log).</summary>
    public const string FailedMessage = "The snapshot run failed. The server log has the details.";

    private readonly IAppDbContext _db;
    private readonly PortfolioSource _source;
    private readonly IProjectSnapshotWriteLock _lock;
    private readonly IBackgroundContext _context;
    private readonly IWorkspaceAccessResolver _access;
    private readonly ILogger<PortfolioSnapshotJobHandler> _logger;
    private readonly TimeProvider _clock;

    public PortfolioSnapshotJobHandler(
        IAppDbContext db, PortfolioSource source, IProjectSnapshotWriteLock writeLock, IBackgroundContext context,
        IWorkspaceAccessResolver access, ILogger<PortfolioSnapshotJobHandler> logger, TimeProvider? clock = null)
    {
        _db      = db;
        _source  = source;
        _lock    = writeLock;
        _context = context;
        _access  = access;
        _logger  = logger;
        _clock   = clock ?? TimeProvider.System;
    }

    // ── Metadata ─────────────────────────────────────────────────────────────

    public string JobKey             => Key;
    public string DefaultName        => "Weekly portfolio snapshot";
    public string DefaultDescription =>
        "Records the portfolio figures of every live Active or On Hold project once a week (% complete, planned %, " +
        "RAG, forecast finish, variance, open and overdue actions, high risks, pending decisions, milestones) for " +
        "the dashboards' history and trend. A later run in the same week replaces that week's figures. Runs without " +
        "a signed-in user.";
    public string DefaultCron        => "0 18 * * 5";   // Fridays 18:00
    public string? DefaultTimeZoneId => "Arabian Standard Time";   // the Data Sync page's "Gulf Standard Time (UTC+4)" — Asia/Dubai
    public bool DefaultEnabled       => false;

    public string SourceSummary => "Application database — live Active and On Hold projects (portfolio figures)";
    public string TargetSummary => "Application database — ProjectSnapshots (one row per project and week)";

    // ── Execute ──────────────────────────────────────────────────────────────

    public async Task<DataSyncResult> ExecuteAsync(CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        PortfolioSnapshotFigures figures;
        ProjectSnapshotWriteResult written;
        try
        {
            figures = await _source.ComputeSnapshotFiguresAsync(_context, cancellationToken);
            written = await new ProjectSnapshotWriter(_db, _lock).WriteAsync(figures, cancellationToken);
        }
        catch (Exception ex) when (ex is PortfolioSnapshotContextException or OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Portfolio snapshot: the run failed after {Elapsed}ms.", sw.ElapsedMilliseconds);
            throw new InvalidOperationException(FailedMessage);
        }

        _logger.LogInformation(
            "Portfolio snapshot: week ending {Week:yyyy-MM-dd}, {Projects} projects, {Added} added, {Updated} updated, {Elapsed}ms.",
            written.WeekEnding, figures.Projects.Count, written.Added, written.Updated, sw.ElapsedMilliseconds);
        return new DataSyncResult(null, null, $"Recorded the week ending {Describe(written.WeekEnding)}.");
    }

    // ── Probe ("Test connection", from the Data Sync page) ──────────────────

    /// <summary>
    /// Read-only: whether both tables can be read, and their counts <b>as the caller sees them</b> (the dashboards'
    /// rule) — never a count of projects the caller cannot see. Without a signed-in user nothing is counted.
    /// </summary>
    public async Task<DataSyncProbeResultDto> ProbeAsync(CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var result = new DataSyncProbeResultDto { HasColumnMapping = false };

        IQueryable<Guid>? visible = null;
        var userId = _db.CurrentUserId;
        if (!string.IsNullOrEmpty(userId))
        {
            var workspaces = await _access.GetVisibleWorkspaceIdsAsync(userId);
            var roles      = await _access.GetProjectRoleProjectIdsAsync(userId);
            if (workspaces is not { Count: 0 } || roles.Count > 0)
                visible = _db.Projects.AsNoTracking().InDashboardScope(workspaces, roles).Select(p => p.Id);
        }

        try
        {
            result.SourceRowCount = visible is null ? 0
                : await _db.Projects.AsNoTracking()
                    .Where(SnapshotRules.RecordedPredicate())
                    .Where(p => visible.Contains(p.Id))
                    .CountAsync(cancellationToken);
            result.SourceReachable = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Portfolio snapshot probe: the projects could not be read.");
            result.SourceError = "The projects could not be read.";
        }

        try
        {
            result.TargetRowCount = visible is null ? 0
                : await _db.ProjectSnapshots.AsNoTracking()
                    .Where(s => visible.Contains(s.ProjectId))
                    .CountAsync(cancellationToken);
            result.TargetReachable = true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Portfolio snapshot probe: the snapshot table could not be read.");
            result.TargetError = "The snapshot table could not be read (is the migration Add_ProjectSnapshots applied?).";
        }

        var week = SnapshotRules.WeekEnding(_clock.GetUtcNow().UtcDateTime);
        result.Note =
            $"Counts are of the projects you can see. A run now records the week ending {Describe(week)}; " +
            "the job itself runs without a signed-in user and records every live Active or On Hold project.";
        result.ElapsedMs = sw.ElapsedMilliseconds;
        return result;
    }

    private static string Describe(DateOnly week) => week.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture);
}

/// <summary>
/// The snapshot entry point was called from a request or with a signed-in user (WO-2026-12 F-7): it runs only as
/// a background job. Nothing is read or written.
/// </summary>
public sealed class PortfolioSnapshotContextException : InvalidOperationException
{
    public PortfolioSnapshotContextException(string message) : base(message) { }
}
