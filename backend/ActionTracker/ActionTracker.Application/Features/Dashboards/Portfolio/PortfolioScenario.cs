using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboards.Portfolio;

/// <summary>
/// WO-2026-12 W-7: one scenario of the roadmap — its moves (<see cref="RoadmapScenarioRules.Validate"/>) and the months the
/// roadmap shows, which every move lands inside (<c>roadmap.gantt</c>'s <c>monthsBack</c> / <c>monthsAhead</c>).
/// </summary>
public sealed record RoadmapScenario(IReadOnlyList<RoadmapScenarioRules.Move> Moves, int MonthsBack, int MonthsAhead);

/// <summary>
/// WO-2026-12 W-7: a roadmap scenario applied to the row set. <see cref="Apply"/> never changes <paramref name="live"/> or any
/// of its rows — it returns a copy in which the moved projects and milestones, and the projects they belong to, are recomputed
/// by the rules the portfolio source computes them with (<see cref="PortfolioRules"/>, <see cref="ProjectRules"/>, the
/// project's own workspace calendar, the day the figures describe). The copy lives only for the request that asked: it is
/// never kept, cached, recorded in a snapshot or written to any table.
/// <para>
/// Only what the moves change is recomputed: a project's planned end → variance, health, RAG and Completion; a milestone's planned
/// dates → its variance and forecast, and its project's milestone counts, next milestone, health and RAG. The department
/// roll-up and the project picker keep the live figures — no roadmap widget reads them.
/// </para>
/// </summary>
public static class PortfolioScenario
{
    /// <summary>A move the scenario took, with the day it landed on (and a milestone's new planned start).</summary>
    public sealed record AppliedMove(Guid? ProjectId, Guid? MilestoneId, DateOnly NewDate, DateOnly? NewStartDate);

    /// <summary>The scenario's copy of the row set and the moves it took (in the request's order).</summary>
    public sealed record Outcome(PortfolioData Data, IReadOnlyList<AppliedMove> Applied);

    /// <param name="live">The row set as the portfolio source computed it for the request.</param>
    /// <param name="moves">The scenario's moves; one naming a record that is not on this roadmap is ignored.</param>
    /// <param name="calendars">The resolved calendar of each roadmap row's workspace.</param>
    /// <param name="range">The roadmap's months: every move lands inside them.</param>
    public static Outcome Apply(
        PortfolioData live, IReadOnlyList<RoadmapScenarioRules.Move> moves,
        IReadOnlyDictionary<Guid, ResolvedWorkCalendar> calendars, PortfolioPeriod range)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(moves);
        ArgumentNullException.ThrowIfNull(calendars);
        ArgumentNullException.ThrowIfNull(range);

        var today = live.AsOf;
        var projects = live.Projects
            .Where(p => RoadmapScenarioRules.CanMoveProject((ProjectStatus)p.Status))
            .ToDictionary(p => p.Id);
        var movable = live.Milestones
            .Where(m => projects.ContainsKey(m.ProjectId)
                        && RoadmapScenarioRules.CanMoveMilestone((MilestoneStatus)m.Status, m.IsGate, m.IsKeyMilestone, m.IsGeneral))
            .ToDictionary(m => m.Id);

        var ends = new Dictionary<Guid, DateTime>();
        var movedMilestones = new Dictionary<Guid, PortfolioMilestoneRow>();
        var applied = new List<AppliedMove>();
        foreach (var move in moves)
        {
            if (move.ProjectId is { } projectId && projects.TryGetValue(projectId, out var project))
            {
                var calendar = calendars[project.WorkspaceId];
                var start = DateOnly.FromDateTime(project.PlannedStartDate);
                var lowest = start > range.From ? start : range.From;
                if (RoadmapScenarioRules.Place(move.NewDate, lowest, range.To, calendar.IsWorkingDay) is not { } day
                    || day == DateOnly.FromDateTime(project.PlannedEndDate)) continue;
                ends[projectId] = WithDay(project.PlannedEndDate, day);
                applied.Add(new AppliedMove(projectId, null, day, null));
            }
            else if (move.MilestoneId is { } milestoneId && movable.TryGetValue(milestoneId, out var milestone))
            {
                var owner = projects[milestone.ProjectId];
                var calendar = calendars[owner.WorkspaceId];
                var due = DateOnly.FromDateTime(milestone.PlannedDueDate);
                if (RoadmapScenarioRules.Place(move.NewDate, range.From, range.To, calendar.IsWorkingDay) is not { } day
                    || day == due) continue;
                var shift = RoadmapScenarioRules.SignedWorkingDays(calendar.IsWorkingDay, due, day);
                var start = calendar.AddWorkingDays(DateOnly.FromDateTime(milestone.PlannedStartDate), shift);
                movedMilestones[milestoneId] = Milestone(milestone, owner, calendar, WithDay(milestone.PlannedStartDate, start),
                    WithDay(milestone.PlannedDueDate, day), today);
                applied.Add(new AppliedMove(null, milestoneId, day, start));
            }
        }
        if (applied.Count == 0) return new Outcome(live, applied);

        var milestones = live.Milestones.Select(m => movedMilestones.GetValueOrDefault(m.Id) ?? m).ToList();
        var touched = ends.Keys.Concat(movedMilestones.Values.Select(m => m.ProjectId)).ToHashSet();
        var within = new PortfolioPeriod(live.PeriodFrom, live.PeriodTo);
        var byProject = milestones.Where(m => touched.Contains(m.ProjectId)).ToLookup(m => m.ProjectId);
        var recomputed = touched.ToDictionary(id => id, id =>
        {
            var p = projects[id];
            return Project(p, byProject[id].ToList(), ends.TryGetValue(id, out var end) ? end : p.PlannedEndDate,
                calendars[p.WorkspaceId], today, within);
        });

        return new Outcome(live with
        {
            Projects = live.Projects.Select(p => recomputed.GetValueOrDefault(p.Id) ?? p).ToList(),
            Milestones = milestones,
        }, applied);
    }

    /// <summary>A milestone at its scenario dates: its variance and forecast as the portfolio source works them out.</summary>
    private static PortfolioMilestoneRow Milestone(
        PortfolioMilestoneRow m, PortfolioProjectRow project, ResolvedWorkCalendar calendar, DateTime start, DateTime due, DateTime today)
    {
        var thresholds = new HealthThresholds(project.AmberFromWorkingDays, project.RedAboveWorkingDays);
        var variance = PortfolioRules.VarianceWorkingDays(calendar.IsWorkingDay, m.BaselineDueDate, due);
        var forecast = PortfolioRules.MilestoneForecastStatus((MilestoneStatus)m.Status, due, m.BaselineDueDate,
            m.ActualCompletionDate, project.HasBaseline, variance, thresholds, today);
        return m with
        {
            PlannedStartDate = start,
            PlannedDueDate = due,
            VarianceWorkingDays = variance,
            Forecast = forecast,
            ForecastLabel = forecast is null ? null : PortfolioRules.ForecastLabel(forecast, variance),
        };
    }

    /// <summary>A project at its scenario end and with its milestones' scenario dates, as the portfolio source works it out.</summary>
    private static PortfolioProjectRow Project(
        PortfolioProjectRow p, IReadOnlyCollection<PortfolioMilestoneRow> milestones, DateTime plannedEnd,
        ResolvedWorkCalendar calendar, DateTime today, PortfolioPeriod within)
    {
        var status = (ProjectStatus)p.Status;
        var thresholds = new HealthThresholds(p.AmberFromWorkingDays, p.RedAboveWorkingDays);
        var live = milestones.Where(m => (MilestoneStatus)m.Status != MilestoneStatus.Cancelled).ToList();
        var late = live.Count(m => ProjectRules.IsMilestoneLate((MilestoneStatus)m.Status, m.PlannedDueDate, today));
        var health = ProjectRules.Health(status, plannedEnd, p.ActionsOverdue, late, today);
        var ragHealth = PortfolioRules.RagHealth(status, plannedEnd, p.ActionsOverdue, late, today);
        var variance = PortfolioRules.VarianceWorkingDays(calendar.IsWorkingDay, p.BaselineEndDate, plannedEnd);
        var next = live
            .Where(m => BaselineRules.IsOpenMilestone((MilestoneStatus)m.Status) && !m.IsGeneral)
            .OrderBy(m => m.PlannedDueDate).ThenBy(m => m.Code, StringComparer.Ordinal).ThenBy(m => m.Id)
            .FirstOrDefault();

        return p with
        {
            PlannedEndDate = plannedEnd,
            Health = health,
            HealthLabel = ProjectRules.HealthLabel(health),
            RagHealth = ragHealth,
            Rag = PortfolioRules.Rag(status, ragHealth, variance, thresholds),
            VarianceWorkingDays = variance,
            TimeCompletion = ProjectRules.TimeCompletion(status, calendar.IsWorkingDay, today, p.PlannedStartDate, plannedEnd),
            NextMilestone = next is null ? null : new PortfolioNextMilestone
            {
                Id = next.Id, Code = next.Code, Name = next.Name, PlannedDueDate = next.PlannedDueDate,
                Forecast = next.Forecast!, ForecastLabel = next.ForecastLabel!, VarianceWorkingDays = next.VarianceWorkingDays,
                IsGate = next.IsGate, IsKeyMilestone = next.IsKeyMilestone,
            },
            MilestonesLate = live.Count(m => PortfolioRules.IsLateForecast(m.Forecast)),
            MilestonesAtRisk = live.Count(m => m.Forecast == PortfolioRules.ForecastAtRisk),
            MilestonesDueSoon = live.Count(m => PortfolioRules.IsDueSoon((MilestoneStatus)m.Status, m.PlannedDueDate, today)),
            MilestonesDueInPeriod = live.Count(m => PortfolioRules.IsDueIn((MilestoneStatus)m.Status, m.PlannedDueDate, within)),
            MilestonesOnTimeInPeriod = live.Count(m => PortfolioRules.IsOnTimeIn((MilestoneStatus)m.Status, m.PlannedDueDate,
                m.BaselineDueDate, m.ActualCompletionDate, within)),
        };
    }

    /// <summary>The day with the time of day and kind of the value it replaces (as the project Gantt moves dates).</summary>
    private static DateTime WithDay(DateTime original, DateOnly day) =>
        day.ToDateTime(TimeOnly.FromTimeSpan(original.TimeOfDay), original.Kind);
}
