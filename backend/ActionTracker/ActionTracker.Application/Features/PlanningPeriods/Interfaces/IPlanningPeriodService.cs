using ActionTracker.Application.Features.PlanningPeriods.DTOs;

namespace ActionTracker.Application.Features.PlanningPeriods.Interfaces;

/// <summary>
/// Planning periods (WO-2026-12 F-4): change freezes and periods for information. They do not change
/// working-day maths. Managed with the <c>Calendars</c> permissions (checked by the controller); read
/// for one project by whoever sees the project.
/// <para>404: the period, or the project, cannot be found. 400: the field rules, an unknown calendar,
/// a window whose end is before its start or longer than the calendar window.</para>
/// </summary>
public interface IPlanningPeriodService
{
    /// <summary>Periods overlapping <paramref name="from"/>..<paramref name="to"/> (either may be open), by start date.</summary>
    Task<List<PlanningPeriodDto>> GetAllAsync(DateOnly? from, DateOnly? to, bool includeDeleted, CancellationToken ct = default);

    Task<PlanningPeriodDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<PlanningPeriodDto> CreateAsync(PlanningPeriodInputDto dto, string userId, CancellationToken ct = default);
    Task<PlanningPeriodDto> UpdateAsync(Guid id, PlanningPeriodInputDto dto, string userId, CancellationToken ct = default);
    Task DeleteAsync(Guid id, string userId, CancellationToken ct = default);
    Task<PlanningPeriodDto> RestoreAsync(Guid id, string userId, CancellationToken ct = default);

    /// <summary>
    /// The active periods that apply to the project's calendar (its workspace's own, else the default) or
    /// to every calendar, overlapping the window — the default window and its limit are those of the
    /// project's calendar route. 404 when the project cannot be seen.
    /// </summary>
    Task<List<ProjectPlanningPeriodDto>> GetForProjectAsync(Guid projectId, DateOnly? from, DateOnly? to, CancellationToken ct = default);
}
