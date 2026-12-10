using ActionTracker.Application.Features.Calendars.DTOs;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

// WO-2026-12 W-7 — roadmap scenario mode (POST /api/dashboards/{id}/widgets/{widgetId}/scenario). The request holds the moves;
// the answer holds every roadmap widget shown on the dashboard, computed on a copy of the viewer's roadmap rows with the moves
// applied. Nothing is saved, cached or recorded.

/// <summary>The body of a scenario request: up to 200 moves (none = the roadmap as it is, with the calendars).</summary>
public sealed class RoadmapScenarioRequestDto
{
    public List<RoadmapScenarioMoveDto>? Moves { get; set; }
}

/// <summary>One move: a project's new planned end (<see cref="ProjectId"/>) or a gate's or key milestone's new planned due day.</summary>
public sealed class RoadmapScenarioMoveDto
{
    public Guid? ProjectId { get; set; }
    public Guid? MilestoneId { get; set; }
    public DateOnly? NewDate { get; set; }
}

/// <summary>A scenario answer.</summary>
public sealed class RoadmapScenarioDto
{
    public Guid DashboardId { get; set; }

    /// <summary>The <c>roadmap.gantt</c> widget the scenario runs on.</summary>
    public Guid WidgetId { get; set; }

    /// <summary>When the scenario was computed (the banner's date and time on paper).</summary>
    public DateTime ComputedAt { get; set; }

    /// <summary>Every roadmap widget shown on the dashboard (<c>roadmap.*</c>), in the dashboard's order, on the scenario.</summary>
    public List<WidgetDataDto> Widgets { get; set; } = new();
}

/// <summary>On <c>roadmap.gantt</c>'s data in a scenario answer: the moves taken and the calendars a move snaps to.</summary>
public sealed class RoadmapScenarioBlock
{
    /// <summary>The moves the scenario took (one naming a record not on this roadmap is left out), with the day each landed on.</summary>
    public List<RoadmapScenarioAppliedDto> Applied { get; init; } = new();

    /// <summary>The working calendar of each roadmap row's workspace over the roadmap's months, with the rows on it.</summary>
    public List<RoadmapScenarioCalendarDto> Calendars { get; init; } = new();
}

public sealed class RoadmapScenarioAppliedDto
{
    public Guid? ProjectId { get; init; }
    public Guid? MilestoneId { get; init; }

    /// <summary>The project's planned end, or the milestone's planned due day.</summary>
    public DateOnly NewDate { get; init; }

    /// <summary>A milestone's planned start, moved with its due day by the same number of working days.</summary>
    public DateOnly? NewStartDate { get; init; }
}

public sealed class RoadmapScenarioCalendarDto
{
    /// <summary>The roadmap rows (projects) counted on this calendar.</summary>
    public List<Guid> ProjectIds { get; init; } = new();

    public WorkspaceCalendarDto Calendar { get; init; } = new();
}
