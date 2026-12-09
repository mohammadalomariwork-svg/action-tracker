namespace ActionTracker.Domain.Entities;

/// <summary>
/// One week of one project's portfolio figures (WO-2026-12 F-7), written by the weekly snapshot job
/// (Data Sync job <c>portfolio-snapshot</c>) for every live Active or On Hold project. The figures are
/// the portfolio source's (F-6) as computed on the day of the run; the latest run of a week replaces
/// that week's row (one row per project and week — unique on <see cref="ProjectId"/> +
/// <see cref="SnapshotDate"/>). Serves history and trend only; the dashboards' live figures never read it.
/// <para>
/// Read only through the project (query filter: hidden with a deleted project and for anyone who
/// cannot see it). Derived data: no soft delete; the job never removes a row.
/// </para>
/// </summary>
public class ProjectSnapshot
{
    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    /// <summary>The last day (Sunday) of the Monday-based week the figures describe.</summary>
    public DateOnly SnapshotDate { get; set; }

    /// <summary>% complete (<c>ProjectRules.Progress</c>), one decimal.</summary>
    public decimal PercentComplete { get; set; }

    /// <summary>Planned % (Q5), one decimal; null without a baseline.</summary>
    public decimal? PlannedPercent { get; set; }

    /// <summary>"Red", "Amber" or "Green" (<c>PortfolioRules.Rag</c>); null when the project had none.</summary>
    public string? Rag { get; set; }

    /// <summary>The forecast finish (the planned end) on the day of the run.</summary>
    public DateTime PlannedEndDate { get; set; }

    /// <summary>Working days the planned end lay after the baseline end; null without a baseline.</summary>
    public int? VarianceWorkingDays { get; set; }

    public int OpenActions { get; set; }
    public int OverdueActions { get; set; }

    /// <summary>Active risks and issues rated High or Critical.</summary>
    public int ActiveHighRisks { get; set; }

    public int PendingDecisions { get; set; }

    public int MilestonesTotal { get; set; }
    public int MilestonesDone { get; set; }
    public int MilestonesLate { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Set when a later run of the same week replaced the figures.</summary>
    public DateTime? UpdatedAt { get; set; }

    public Project Project { get; set; } = null!;
}
