namespace ActionTracker.Application.Features.Dashboards.Snapshots;

/// <summary>
/// What the portfolio source's snapshot entry point computed (WO-2026-12 F-7): the figures of every live
/// Active or On Hold project on <see cref="AsOf"/>. Internal: it holds private-workspace projects and never
/// leaves the snapshot job.
/// </summary>
internal sealed record PortfolioSnapshotFigures(DateTime AsOf, IReadOnlyList<ProjectSnapshotFigures> Projects);

/// <summary>One project's row of a weekly snapshot, as the portfolio row set showed it that day.</summary>
internal sealed record ProjectSnapshotFigures(
    Guid ProjectId,
    decimal PercentComplete,
    decimal? PlannedPercent,
    string? Rag,
    DateTime PlannedEndDate,
    int? VarianceWorkingDays,
    int OpenActions,
    int OverdueActions,
    int ActiveHighRisks,
    int PendingDecisions,
    int MilestonesTotal,
    int MilestonesDone,
    int MilestonesLate);
