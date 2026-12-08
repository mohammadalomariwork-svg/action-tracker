using ActionTracker.Application.Features.Dashboard;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

/// <summary>
/// <c>Portfolio</c> configuration (WO-2026-12). F-2 adds <see cref="StaleAfterDays"/>, F-3
/// <see cref="DecisionOldAfterDays"/>; F-6 adds the system RAG thresholds (AM-3: a workspace may
/// set its own — <c>Workspace.HealthAmberFromWorkingDays</c> / <c>HealthRedAboveWorkingDays</c>) and
/// <see cref="MilestoneLoadThreshold"/>. Missing values keep the defaults below.
/// </summary>
public sealed class PortfolioOptions
{
    public const string Section = "Portfolio";

    public const int DefaultStaleAfterDays = 14;

    /// <summary>
    /// A watched project (Active, On Hold) is stale when its last submitted status update — with none
    /// yet, its actual start, else its creation — lies more than this many days back (Q6).
    /// Values below 1 fall back to the default.
    /// </summary>
    public int StaleAfterDays { get; set; } = DefaultStaleAfterDays;

    /// <summary><see cref="StaleAfterDays"/>, or the default for a value below 1.</summary>
    public int EffectiveStaleAfterDays => StaleAfterDays >= 1 ? StaleAfterDays : DefaultStaleAfterDays;

    public const int DefaultDecisionOldAfterDays = 10;

    /// <summary>
    /// WO-2026-12 F-3 (Q6): a pending decision is old when it was raised more than this many
    /// whole days ago. Values below 1 fall back to the default.
    /// </summary>
    public int DecisionOldAfterDays { get; set; } = DefaultDecisionOldAfterDays;

    /// <summary><see cref="DecisionOldAfterDays"/>, or the default for a value below 1.</summary>
    public int EffectiveDecisionOldAfterDays => DecisionOldAfterDays >= 1 ? DecisionOldAfterDays : DefaultDecisionOldAfterDays;

    /// <summary>
    /// WO-2026-12 F-6 (Q4, AM-3): the system's amber threshold — a project or milestone 1 working day
    /// or more behind its baseline is amber. A workspace without its own thresholds uses this pair.
    /// </summary>
    public int AmberFromWorkingDays { get; set; } = HealthThresholds.DefaultAmberFromWorkingDays;

    /// <summary>F-6 (Q4, AM-3): the system's red threshold — more than 10 working days behind is red.</summary>
    public int RedAboveWorkingDays { get; set; } = HealthThresholds.DefaultRedAboveWorkingDays;

    /// <summary>
    /// The system thresholds as configured when the pair is valid (<see cref="PortfolioRules.ThresholdProblem"/>:
    /// each 0–365, amber below red), else the defaults 1 / 10 — a bad configuration never stops a dashboard.
    /// </summary>
    public HealthThresholds EffectiveThresholds =>
        PortfolioRules.ThresholdProblem(AmberFromWorkingDays, RedAboveWorkingDays) is null
            ? new HealthThresholds(AmberFromWorkingDays, RedAboveWorkingDays)
            : HealthThresholds.Default;

    public const int DefaultMilestoneLoadThreshold = 8;

    /// <summary>
    /// F-6: more than this many milestones due in one department in one month is a load peak (the
    /// roadmap widgets, W-5). Values below 1 fall back to the default.
    /// </summary>
    public int MilestoneLoadThreshold { get; set; } = DefaultMilestoneLoadThreshold;

    /// <summary><see cref="MilestoneLoadThreshold"/>, or the default for a value below 1.</summary>
    public int EffectiveMilestoneLoadThreshold =>
        MilestoneLoadThreshold >= 1 ? MilestoneLoadThreshold : DefaultMilestoneLoadThreshold;
}
