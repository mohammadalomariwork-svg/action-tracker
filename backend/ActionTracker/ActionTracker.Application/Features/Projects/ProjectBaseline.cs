using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Projects;

/// <summary>
/// WO-2026-11 P-4b (AM-6, rule 1): the baseline — the planned dates of the project, its
/// milestones and its action items at the moment the project is approved (final level)
/// or, for an operational project, submitted. Taken once: a project that already has a
/// baseline keeps it, and no edit path writes one. A milestone or item added afterwards
/// has none and is shown as "added after approval".
/// </summary>
public static class ProjectBaseline
{
    /// <summary>Whether the project has a baseline (its baseline end is set).</summary>
    public static bool Has(Project project) => project.BaselinePlannedEndDate != null;

    /// <summary>
    /// Writes the baseline (tracked changes only — the caller saves, with the approval).
    /// Returns false when the project already has one (nothing changes). Milestones and
    /// items are read without query filters on purpose: an approver who cannot see a
    /// private workspace's rows must still baseline all of them; nothing read here leaves
    /// the method. Soft-deleted rows get none.
    /// </summary>
    public static async Task<bool> CaptureAsync(IAppDbContext db, Project project, CancellationToken ct = default)
    {
        if (Has(project)) return false;

        project.BaselinePlannedStartDate = project.PlannedStartDate;
        project.BaselinePlannedEndDate   = project.PlannedEndDate;
        project.IsBaselined              = true;

        var milestones = await db.Milestones.IgnoreQueryFilters()
            .Where(m => m.ProjectId == project.Id && !m.IsDeleted)
            .ToListAsync(ct);
        foreach (var m in milestones)
        {
            // Overwrites values the removed POST /baseline endpoint may have written in Draft:
            // the baseline is what was approved.
            m.BaselinePlannedStartDate = m.PlannedStartDate;
            m.BaselinePlannedDueDate   = m.PlannedDueDate;
        }

        var items = await db.ActionItems.IgnoreQueryFilters()
            .Where(a => a.ProjectId == project.Id && !a.IsDeleted)
            .ToListAsync(ct);
        foreach (var a in items)
        {
            a.BaselineStartDate = a.StartDate;
            a.BaselineDueDate   = a.DueDate;
        }
        return true;
    }

    /// <summary>Calendar days from <paramref name="baseline"/> to <paramref name="value"/> (positive = later); null when either is missing.</summary>
    public static int? VarianceDays(DateTime? value, DateTime? baseline) =>
        value is { } v && baseline is { } b
            ? DateOnly.FromDateTime(v).DayNumber - DateOnly.FromDateTime(b).DayNumber
            : null;
}
