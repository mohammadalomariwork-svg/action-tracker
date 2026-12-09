namespace ActionTracker.Application.Features.Dashboards.Snapshots;

/// <summary>One recorded week of a project (WO-2026-12 F-7), as the snapshot job wrote it.</summary>
public sealed class ProjectSnapshotDto
{
    public Guid ProjectId { get; init; }

    /// <summary>The Sunday ending the week.</summary>
    public DateOnly SnapshotDate { get; init; }
    public decimal PercentComplete { get; init; }
    public decimal? PlannedPercent { get; init; }
    public string? Rag { get; init; }
    public DateTime PlannedEndDate { get; init; }
    public int? VarianceWorkingDays { get; init; }
    public int OpenActions { get; init; }
    public int OverdueActions { get; init; }
    public int ActiveHighRisks { get; init; }
    public int PendingDecisions { get; init; }
    public int MilestonesTotal { get; init; }
    public int MilestonesDone { get; init; }
    public int MilestonesLate { get; init; }

    /// <summary>When the figures were taken (the latest run of the week).</summary>
    public DateTime RecordedAt { get; init; }
}

/// <summary>A project's weekly history (WO-2026-12 F-7): the recorded weeks of the window, oldest first.</summary>
public sealed class ProjectSnapshotHistoryDto
{
    public Guid ProjectId { get; init; }

    /// <summary>The project's first recorded week ("History starts …"); null before the job has recorded it.</summary>
    public DateOnly? HistoryStartsOn { get; init; }

    /// <summary>The window, both week endings inclusive; it ends with the current week.</summary>
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }

    /// <summary>The recorded weeks inside the window; a week the job did not record is missing.</summary>
    public List<ProjectSnapshotDto> Weeks { get; init; } = new();
}
