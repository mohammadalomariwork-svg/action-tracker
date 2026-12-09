using ActionTracker.Application.Features.Dashboard;

namespace ActionTracker.Application.Features.Dashboards.Portfolio;

/// <summary>The office workspace a request's portfolio widgets work on, or why there is none (R1).</summary>
public sealed record PortfolioOfficeDecision(string State, Guid? WorkspaceId, bool IsPinned);

/// <summary>
/// Which office workspace the portfolio widgets of one request work on (WO-2026-12 F-6, AM-1, R1): the dashboard's
/// pinned <c>OfficeWorkspaceId</c>, else the workspace the viewer chose in the dashboard's selector, else the only
/// workspace the selector offers. Several offered and none chosen: <see cref="PortfolioStates.ChooseWorkspace"/>
/// (the dashboard shows the picker instead of figures); none at all: <see cref="PortfolioStates.NoWorkspace"/>.
/// <para>
/// WO-2026-12 W-1 (DB-1's rule): a chosen workspace must be one the selector offers — one outside the dashboard's links
/// is <see cref="PortfolioStates.WorkspaceUnavailable"/>, exactly like an id that does not exist; the pin is not checked
/// against the offered workspaces (an administrator's setting).
/// </para>
/// <para>
/// Decided once per request and only when a portfolio widget asks — the pin and the offered workspaces are read
/// lazily, so a dashboard without portfolio widgets runs no extra query. Whether the viewer may see the workspace
/// is decided afterwards by <c>IOfficeScopeService</c> (unseen = <see cref="PortfolioStates.WorkspaceUnavailable"/>).
/// Sequential use only (one DbContext).
/// </para>
/// </summary>
public sealed class PortfolioOfficeChoice
{
    private readonly Func<CancellationToken, Task<Guid?>> _pinned;
    private readonly Guid? _chosen;
    private readonly Func<CancellationToken, Task<IReadOnlyList<Guid>>> _offered;
    private PortfolioOfficeDecision? _decision;

    public PortfolioOfficeChoice(
        Func<CancellationToken, Task<Guid?>> pinned, Guid? chosen, Func<CancellationToken, Task<IReadOnlyList<Guid>>> offered)
    {
        _pinned  = pinned;
        _chosen  = chosen;
        _offered = offered;
    }

    /// <summary>A choice with fixed inputs (tests, and callers that have them at hand).</summary>
    public static PortfolioOfficeChoice Fixed(Guid? pinned, Guid? chosen, IReadOnlyList<Guid> offered) =>
        new(_ => Task.FromResult(pinned), chosen, _ => Task.FromResult(offered));

    public async Task<PortfolioOfficeDecision> DecideAsync(CancellationToken ct)
    {
        if (_decision is { } known) return known;
        var pinned = await _pinned(ct);
        _decision = pinned is not null
            ? Decide(pinned, _chosen, Array.Empty<Guid>())
            : Decide(null, _chosen, await _offered(ct));
        return _decision;
    }

    /// <summary>R1 as a pure rule: pinned › chosen (when offered) › the only one offered.</summary>
    public static PortfolioOfficeDecision Decide(Guid? pinned, Guid? chosen, IReadOnlyCollection<Guid> offered)
    {
        if (pinned is { } p) return new(PortfolioStates.Ready, p, IsPinned: true);
        if (chosen is { } c)
            return offered.Contains(c)
                ? new(PortfolioStates.Ready, c, IsPinned: false)
                : new(PortfolioStates.WorkspaceUnavailable, null, IsPinned: false);
        var distinct = offered.Distinct().ToList();
        return distinct.Count switch
        {
            1 => new(PortfolioStates.Ready, distinct[0], IsPinned: false),
            0 => new(PortfolioStates.NoWorkspace, null, IsPinned: false),
            _ => new(PortfolioStates.ChooseWorkspace, null, IsPinned: false),
        };
    }
}

/// <summary>
/// What a portfolio widget's sources need on top of its scope: the scope it covers without the chosen workspace
/// (<c>ShownWidget.Covered</c> — the chosen workspace is the office, whose sub-workspaces the portfolio adds) and the
/// request's office choice. WO-2026-12 F-8: <c>Request</c> is the request's dashboard context and memo (null = none:
/// F-6's computation).
/// </summary>
public sealed record PortfolioInput(DashboardNarrowing? Covered, PortfolioOfficeChoice Office, PortfolioRequest? Request = null);

/// <summary>
/// WO-2026-12 F-8: the dashboard context of one request for its portfolio computations — the filter and the period
/// (null = the source's own default, the current quarter) — and the memo that lets the context (tabs, picker, "Data as
/// of") and every portfolio widget of the same covered scope share one computation. Sequential use only (one DbContext).
/// </summary>
public sealed class PortfolioRequest
{
    private readonly Dictionary<string, Task<PortfolioData>> _memo = new(StringComparer.Ordinal);

    public PortfolioRequest(PortfolioFilter filter, PortfolioPeriod? period)
    {
        Filter = filter;
        Period = period;
    }

    /// <summary>No context: no filter, the default period (what F-6 computed).</summary>
    public static PortfolioRequest None() => new(PortfolioFilter.None, null);

    public PortfolioFilter Filter { get; }

    /// <summary>The period the request names; null = none named (the source's default).</summary>
    public PortfolioPeriod? Period { get; }

    /// <summary>
    /// The row set of (<paramref name="covered"/>, the request's office, <paramref name="period"/> ?? the request's period,
    /// the request's filter), computed once per request. A failure is remembered like a success (the task rethrows).
    /// </summary>
    public Task<PortfolioData> ComputeOnceAsync(
        IPortfolioSource source, DashboardNarrowing? covered, PortfolioOfficeChoice office, PortfolioPeriod? period,
        CancellationToken ct)
    {
        var within = period ?? Period;
        var key = $"{covered?.Key ?? "all"}#{within?.Key ?? "default"}#{Filter.Key}";
        if (!_memo.TryGetValue(key, out var task))
            _memo[key] = task = source.ComputeAsync(covered, office, within, Filter, ct);
        return task;
    }
}
