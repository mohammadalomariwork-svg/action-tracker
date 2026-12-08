namespace ActionTracker.Application.Features.Dashboards.Widgets;

/// <summary>
/// <c>Portfolio</c> configuration (WO-2026-12). F-2 adds <see cref="StaleAfterDays"/>, F-3
/// <see cref="DecisionOldAfterDays"/>; F-6 adds the
/// portfolio thresholds. Missing values keep the defaults below.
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
}
