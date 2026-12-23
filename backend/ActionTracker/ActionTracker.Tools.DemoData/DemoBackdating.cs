using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.DataSync;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tools.DemoData;

public sealed partial class DemoLoader
{
    /// <summary>
    /// D1–D9 (approved by the owner for the demo database): the dates the API stamps with "now" while loading are
    /// moved back to the days the story says things happened. One transaction, in the demo database only.
    /// </summary>
    public async Task BackdateAsync(DemoSettings settings, DateTime loadStartedUtc)
    {
        _log("Back-dating (D1–D4, D6–D9): creation, submission, review and change dates");
        await using var connection = await DemoDatabase.OpenDemoAsync(settings);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        async Task Run(string sql, params (string Name, object Value)[] parameters)
        {
            await using var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 300 };
            command.Parameters.AddWithValue("@now", DateTime.UtcNow);
            command.Parameters.AddWithValue("@today", _clock.Today.ToDateTime(TimeOnly.MinValue));
            foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
            await command.ExecuteNonQueryAsync();
        }

        // D8 first for projects, so the items can be compared with them.
        await Run(@"
UPDATE p SET CreatedAt = CASE
        WHEN p.Status IN (1, 6) THEN DATEADD(hour, 7, DATEADD(day, -(2 + ABS(CHECKSUM(p.Id)) % 9), @today))
        ELSE DATEADD(hour, 7, DATEADD(day, -25, CAST(CAST(COALESCE(p.ActualStartDate, p.PlannedStartDate) AS date) AS datetime2))) END
FROM Projects p;
UPDATE m SET CreatedAt = DATEADD(hour, 1, p.CreatedAt)
FROM Milestones m JOIN Projects p ON p.Id = m.ProjectId;
UPDATE r SET
    CreatedAt = CASE WHEN r.Status = 0 OR p.ActualStartDate IS NULL
        THEN DATEADD(hour, 8, DATEADD(day, -3, @today))
        ELSE DATEADD(hour, 8 + r.[Level], DATEADD(day, -8, CAST(CAST(p.ActualStartDate AS date) AS datetime2))) END,
    ReviewedAt = CASE WHEN r.ReviewedAt IS NULL OR p.ActualStartDate IS NULL THEN r.ReviewedAt
        ELSE DATEADD(hour, 10 + r.[Level], DATEADD(day, -3, CAST(CAST(p.ActualStartDate AS date) AS datetime2))) END
FROM ProjectApprovalRequests r JOIN Projects p ON p.Id = r.ProjectId;");

        // D8: the recorded schedule changes carry the day each move is dated to.
        foreach (var group in _slips.GroupBy(s => s.Project))
        {
            var moves = group.OrderBy(s => s.Marker).ToList();
            for (var i = 0; i < moves.Count; i++)
            {
                var until = i + 1 < moves.Count ? moves[i + 1].Marker : DateTime.MaxValue;
                await Run(@"
UPDATE ProjectScheduleChanges
SET ChangedAt = DATEADD(second, DATEDIFF(second, @from, ChangedAt) % 600, @when)
WHERE ProjectId = @project AND ChangedAt >= @from AND ChangedAt < @until;",
                    ("@project", group.Key.Id), ("@from", moves[i].Marker), ("@until", until),
                    ("@when", NotLater(moves[i].When.ToDateTime(new TimeOnly(9, 0)))));
            }
        }
        await Run(@"
UPDATE ProjectScheduleChanges SET ChangedAt = DATEADD(hour, 10, DATEADD(day, -8, @today)) WHERE ChangedAt >= @loaded;",
            ("@loaded", loadStartedUtc));

        // D1: an action is created a few days before it starts (a future one: within the last weeks); a project's actions
        // in the days after the project was set up.
        await Run(@"
UPDATE a SET CreatedAt = x.Created
FROM ActionItems a
CROSS APPLY (SELECT CAST(CAST(CASE WHEN a.ActualStartDate IS NOT NULL AND (a.StartDate IS NULL OR a.ActualStartDate < a.StartDate)
                                   THEN a.ActualStartDate ELSE COALESCE(a.StartDate, a.DueDate) END AS date) AS datetime2) AS Base) b
CROSS APPLY (SELECT CASE WHEN DATEADD(day, -3, b.Base) < @today
        THEN DATEADD(hour, 5 + ABS(CHECKSUM(a.Id)) % 8, DATEADD(day, -3 - ABS(CHECKSUM(a.Id)) % 5, b.Base))
        ELSE DATEADD(hour, 6, DATEADD(day, -(1 + ABS(CHECKSUM(a.Id)) % 20), @today)) END AS Created) x
WHERE a.CreatedAt > x.Created
  AND NOT EXISTS (SELECT 1 FROM EmailLinks e WHERE e.EntityType = 'ActionItem' AND e.EntityId = a.Id);
-- A project's actions are planned with it: created in the days after the project was set up.
UPDATE a SET CreatedAt = x.Created
FROM ActionItems a JOIN Projects p ON p.Id = a.ProjectId
CROSS APPLY (SELECT DATEADD(hour, 3 + ABS(CHECKSUM(a.Id)) % 6, DATEADD(day, 2 + ABS(CHECKSUM(a.Id)) % 10, p.CreatedAt)) AS Created) x
WHERE x.Created < a.CreatedAt AND x.Created < @now
  AND NOT EXISTS (SELECT 1 FROM EmailLinks e WHERE e.EntityType = 'ActionItem' AND e.EntityId = a.Id);
UPDATE a SET CreatedAt = DATEADD(hour, 2, e.ReceivedAt)
FROM ActionItems a JOIN EmailLinks e ON e.EntityType = 'ActionItem' AND e.EntityId = a.Id AND e.ReceivedAt IS NOT NULL;
UPDATE e SET CreatedAt = DATEADD(hour, 2, e.ReceivedAt) FROM EmailLinks e WHERE e.ReceivedAt IS NOT NULL;
UPDATE s SET CreatedAt = CASE WHEN DATEADD(day, 1, a.CreatedAt) < @now THEN DATEADD(day, 1, a.CreatedAt) ELSE a.CreatedAt END,
             DoneAt = CASE WHEN s.DoneAt IS NULL THEN NULL
                           WHEN DATEADD(hour, 34, CAST(CAST(s.StartDate AS date) AS datetime2)) < @now
                           THEN DATEADD(hour, 34, CAST(CAST(s.StartDate AS date) AS datetime2)) ELSE s.DoneAt END
FROM ActionItemSubItems s JOIN ActionItems a ON a.Id = s.ActionItemId;");

        // D2: a finished action was last changed when it finished.
        await Run(@"
UPDATE ActionItems SET UpdatedAt = DATEADD(hour, 12, CAST(CAST(ActualEndDate AS date) AS datetime2))
WHERE Status = 4 AND ActualEndDate IS NOT NULL;");

        // D3: a status update is submitted on its report date.
        await Run(@"
UPDATE ProjectStatusUpdates SET
    CreatedAt = DATEADD(hour, 9, CAST(CAST(ReportDate AS date) AS datetime2)),
    SubmittedAt = CASE WHEN SubmittedAt IS NULL THEN NULL ELSE DATEADD(hour, 11, CAST(CAST(ReportDate AS date) AS datetime2)) END,
    UpdatedAt = CASE WHEN SubmittedAt IS NULL THEN UpdatedAt ELSE DATEADD(hour, 11, CAST(CAST(ReportDate AS date) AS datetime2)) END;");

        // D4: decisions raised over the last weeks (some long ago), decided or withdrawn days later.
        await Run(@"
UPDATE d SET RaisedAt = r.Raised, CreatedAt = r.Raised,
    DecidedAt = CASE WHEN d.DecidedAt IS NULL THEN NULL
                     WHEN DATEADD(day, 2 + ABS(CHECKSUM(d.Id)) % 6, r.Raised) < @now THEN DATEADD(day, 2 + ABS(CHECKSUM(d.Id)) % 6, r.Raised)
                     ELSE DATEADD(hour, -20, @now) END,
    WithdrawnAt = CASE WHEN d.WithdrawnAt IS NULL THEN NULL
                       WHEN DATEADD(day, 3, r.Raised) < @now THEN DATEADD(day, 3, r.Raised) ELSE DATEADD(hour, -20, @now) END,
    UpdatedAt = NULL
FROM ProjectDecisions d
CROSS APPLY (SELECT CASE WHEN ABS(CHECKSUM(d.Id)) % 7 < 3
                         THEN DATEADD(hour, 9, DATEADD(day, -(12 + ABS(CHECKSUM(d.Id)) % 20), @today))
                         ELSE DATEADD(hour, 9, DATEADD(day, -(2 + ABS(CHECKSUM(d.Id)) % 8), @today)) END AS Early) e
CROSS APPLY (SELECT CASE WHEN d.NeededByDate IS NOT NULL AND e.Early > DATEADD(day, -7, CAST(CAST(d.NeededByDate AS date) AS datetime2))
                         THEN DATEADD(hour, 9, DATEADD(day, -10, CAST(CAST(d.NeededByDate AS date) AS datetime2))) ELSE e.Early END AS Raised) r;
UPDATE d SET DecidedAt = DATEADD(hour, 2, d.RaisedAt) FROM ProjectDecisions d WHERE d.DecidedAt IS NOT NULL AND d.DecidedAt < d.RaisedAt;");

        // D6: action updates written while the action ran.
        await Run(@"
UPDATE u SET CreatedAt = t.At, SubmittedAt = CASE WHEN u.SubmittedAt IS NULL THEN NULL ELSE t.At END, UpdatedAt = NULL
FROM ActionItemComments u JOIN ActionItems a ON a.Id = u.ActionItemId
CROSS APPLY (SELECT CAST(CAST(COALESCE(a.ActualStartDate, a.StartDate, a.DueDate) AS date) AS datetime2) AS S,
                    CAST(CAST(COALESCE(a.ActualEndDate, DATEADD(day, -1, @today)) AS date) AS datetime2) AS E) w
CROSS APPLY (SELECT DATEADD(hour, 8 + ABS(CHECKSUM(u.Id)) % 8,
                    DATEADD(day, CASE WHEN DATEDIFF(day, w.S, w.E) > 0 THEN ABS(CHECKSUM(u.Id)) % (DATEDIFF(day, w.S, w.E) + 1) ELSE 0 END, w.S)) AS Raw) r
CROSS APPLY (SELECT CASE WHEN r.Raw < @now THEN r.Raw ELSE DATEADD(hour, -3, @now) END AS At) t;");

        // D7: requests raised days ago; a closing request approved on the day the action finished.
        await Run(@"
UPDATE r SET
    CreatedAt = CASE
        WHEN r.ReviewedAt IS NULL THEN DATEADD(hour, -(24 + ABS(CHECKSUM(r.Id)) % 120), @now)
        WHEN a.Status = 4 AND a.ActualEndDate IS NOT NULL THEN DATEADD(hour, 9, CAST(CAST(a.ActualEndDate AS date) AS datetime2))
        ELSE DATEADD(hour, 9, DATEADD(day, -9, @today)) END,
    ReviewedAt = CASE
        WHEN r.ReviewedAt IS NULL THEN NULL
        WHEN a.Status = 4 AND a.ActualEndDate IS NOT NULL THEN DATEADD(hour, 15, CAST(CAST(a.ActualEndDate AS date) AS datetime2))
        ELSE DATEADD(hour, 14, DATEADD(day, -8, @today)) END
FROM ActionItemWorkflowRequests r JOIN ActionItems a ON a.Id = r.ActionItemId;");

        // D8: risks identified after the project started; dependencies added over the last weeks; the plan's history.
        await Run(@"
UPDATE k SET IdentifiedDate = x.At, CreatedAt = x.At, UpdatedAt = x.At
FROM ProjectRisks k JOIN Projects p ON p.Id = k.ProjectId
CROSS APPLY (SELECT DATEADD(day, 5 + ABS(CHECKSUM(k.Id)) % 40, CAST(CAST(COALESCE(p.ActualStartDate, p.PlannedStartDate) AS date) AS datetime2)) AS Raw) r
CROSS APPLY (SELECT CASE WHEN r.Raw < DATEADD(day, -2, @today) THEN DATEADD(hour, 9, r.Raw) ELSE DATEADD(hour, 9, DATEADD(day, -2, @today)) END AS At) x
WHERE k.ClosedDate IS NULL OR x.At <= k.ClosedDate;
UPDATE ProjectDependencies SET CreatedAt = DATEADD(hour, 10, DATEADD(day, -(5 + ABS(CHECKSUM(Id)) % 25), @today));
UPDATE StrategicPlans SET CreatedAt = @planCreated, ApprovedAtUtc = CASE WHEN ApprovedAtUtc IS NULL THEN NULL ELSE @planApproved END;
UPDATE StrategicPlanApprovalRequests SET CreatedAt = @planSubmitted, ReviewedAt = CASE WHEN ReviewedAt IS NULL THEN NULL ELSE @planApproved END;
UPDATE m SET CompletedAt = DATEADD(hour, 30, CAST(m.MeetingDate AS datetime2)) FROM ProjectMeetings m WHERE m.CompletedAt IS NOT NULL;
-- The actions the review created: the day after the meeting, when the review was done (not with the project's plan).
UPDATE i SET CreatedAt = DATEADD(hour, 29, CAST(m.MeetingDate AS datetime2))
FROM ActionItems i JOIN ProjectMeetingActions a ON a.CreatedActionItemId = i.Id JOIN ProjectMeetings m ON m.Id = a.MeetingId;
UPDATE a SET CreatedItemAt = DATEADD(hour, 29, CAST(m.MeetingDate AS datetime2))
FROM ProjectMeetingActions a JOIN ProjectMeetings m ON m.Id = a.MeetingId WHERE a.CreatedItemAt IS NOT NULL;",
            ("@planCreated", new DateTime(PlanStartYear - 1, 11, 16, 8, 0, 0)),
            ("@planSubmitted", new DateTime(PlanStartYear - 1, 12, 9, 10, 0, 0)),
            ("@planApproved", new DateTime(PlanStartYear - 1, 12, 17, 11, 0, 0)));

        // D9: KPI actuals entered, submitted and reviewed in the weeks after their quarter ended.
        await Run(@"
UPDATE k SET
    CreatedAtUtc = DATEADD(hour, 8, DATEADD(day, 5, q.QEnd)),
    ModifiedAtUtc = DATEADD(hour, 8, DATEADD(day, 5, q.QEnd)),
    SubmittedAtUtc = CASE WHEN k.SubmittedAtUtc IS NULL THEN NULL ELSE DATEADD(hour, 10, DATEADD(day, 9, q.QEnd)) END,
    ReviewedAtUtc = CASE WHEN k.ReviewedAtUtc IS NULL THEN NULL ELSE DATEADD(hour, 12, DATEADD(day, 14, q.QEnd)) END
FROM KpiActuals k
CROSS APPLY (SELECT CAST(EOMONTH(DATEFROMPARTS(k.[Year], k.PeriodIndex * 3, 1)) AS datetime2) AS QEnd) q
WHERE DATEADD(day, 14, q.QEnd) < @now;");

        await transaction.CommitAsync();
    }

    /// <summary>
    /// The trend weeks. This week's snapshot comes from the real job (<c>portfolio-snapshot</c>, run here outside
    /// any request, as the scheduler would); the eleven weeks before it (D5) are worked out with the portfolio's own
    /// rules from the story's dated facts: what was done by that Sunday, the end in force, the baseline.
    /// </summary>
    /// <summary>A recorded time never after the load (a move dated today keeps an earlier hour).</summary>
    private static DateTime NotLater(DateTime when) => when < DateTime.UtcNow.AddMinutes(-30) ? when : DateTime.UtcNow.AddMinutes(-30);

    public async Task SnapshotsAsync(int weeks = 11)
    {
        _log("Snapshots: this week by the snapshot job, the eleven weeks before it from the dated history (D5)");
        using (var scope = _factory.Services.CreateScope())
        {
            var handler = scope.ServiceProvider.GetServices<IDataSyncJobHandler>().Single(h => h.JobKey == "portfolio-snapshot");
            await handler.ExecuteAsync(CancellationToken.None);
        }

        using var work = _factory.Services.CreateScope();
        var db = work.ServiceProvider.GetRequiredService<AppDbContext>();
        var calendar = await work.ServiceProvider.GetRequiredService<IWorkCalendarService>().GetDefaultAsync();
        var current = await db.ProjectSnapshots.AsNoTracking().ToListAsync();
        if (current.Count == 0) throw new DemoStepException("The snapshot job recorded no project.");

        foreach (var row in current)
        {
            var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == row.ProjectId);
            var workspace = await db.Workspaces.AsNoTracking().FirstAsync(w => w.Id == project.WorkspaceId);
            var thresholds = new HealthThresholds(
                workspace.HealthAmberFromWorkingDays ?? HealthThresholds.DefaultAmberFromWorkingDays,
                workspace.HealthRedAboveWorkingDays ?? HealthThresholds.DefaultRedAboveWorkingDays);
            var milestones = await db.Milestones.AsNoTracking().Where(m => m.ProjectId == project.Id && !m.IsDeleted).ToListAsync();
            var items = await db.ActionItems.AsNoTracking().Where(a => a.ProjectId == project.Id && !a.IsDeleted).ToListAsync();
            var baselined = milestones.Where(m => m.BaselinePlannedDueDate is not null)
                .Select(m => (m.BaselinePlannedStartDate, m.BaselinePlannedDueDate!.Value)).ToList();
            var moves = _slips.Where(s => s.Project.Id == project.Id).OrderBy(s => s.When).ToList();

            for (var k = 1; k <= weeks; k++)
            {
                var week = row.SnapshotDate.AddDays(-7 * k);
                var asOf = week.ToDateTime(new TimeOnly(18, 0));
                if (project.ActualStartDate is { } started && DateOnly.FromDateTime(started) > week) break;

                var end = project.BaselinePlannedEndDate ?? project.PlannedEndDate;
                foreach (var move in moves.Where(m => m.When <= week)) end = move.NewEnd.ToDateTime(TimeOnly.MinValue);
                var variance = PortfolioRules.VarianceWorkingDays(calendar.IsWorkingDay, project.BaselinePlannedEndDate, end);

                var existing = items.Where(a => a.CreatedAt <= asOf).ToList();
                bool DoneBy(ActionItem a) => a.Status == ActionStatus.Done && a.ActualEndDate is { } e && e <= asOf;
                bool ClosedBy(ActionItem a) => DoneBy(a) || (a.Status is ActionStatus.Cancelled or ActionStatus.Deferred && a.DueDate <= asOf);
                var open = existing.Where(a => !ClosedBy(a)).ToList();
                var overdue = open.Count(a => a.DueDate.Date < week.ToDateTime(TimeOnly.MinValue));
                var done = existing.Count(DoneBy);
                var milestonesDone = milestones.Count(m => m.Status == MilestoneStatus.Completed
                                                           && m.ActualCompletionDate is { } c && c <= asOf);
                var milestonesLate = milestones.Count(m => m.PlannedDueDate.Date < week.ToDateTime(TimeOnly.MinValue)
                    && !(m.Status == MilestoneStatus.Completed && m.ActualCompletionDate is { } c && c <= asOf));

                var health = ProjectRules.Health(ProjectStatus.Active, end, overdue, milestonesLate, week.ToDateTime(TimeOnly.MinValue));
                db.ProjectSnapshots.Add(new ProjectSnapshot
                {
                    Id = Guid.NewGuid(),
                    ProjectId = project.Id,
                    SnapshotDate = week,
                    PercentComplete = ProjectRules.Progress(ProjectStatus.Active, existing.Count, done, Array.Empty<decimal>()),
                    PlannedPercent = PortfolioRules.PlannedPercent(calendar.IsWorkingDay, asOf, baselined,
                        project.BaselinePlannedStartDate, project.BaselinePlannedEndDate),
                    Rag = PortfolioRules.Rag(ProjectStatus.Active, health, variance, thresholds),
                    PlannedEndDate = end,
                    VarianceWorkingDays = variance,
                    OpenActions = open.Count,
                    OverdueActions = overdue,
                    ActiveHighRisks = row.ActiveHighRisks,
                    PendingDecisions = Math.Max(0, row.PendingDecisions - (k > 6 ? 1 : 0)),
                    MilestonesTotal = row.MilestonesTotal,
                    MilestonesDone = milestonesDone,
                    MilestonesLate = milestonesLate,
                    CreatedAt = week.AddDays(-2).ToDateTime(new TimeOnly(14, 0), DateTimeKind.Utc),
                });
            }
        }
        await db.SaveChangesAsync();
    }
}
