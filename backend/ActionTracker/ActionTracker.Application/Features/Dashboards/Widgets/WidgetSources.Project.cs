using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Snapshots;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

// WO-2026-12 W-3 — what the project drill-down widgets read besides the F-6 row set. Portfolio widgets only (like
// PortfolioDataAsync): a provider passes a project of its row set, so every read here is of a project the viewer sees
// in the office's portfolio, and each still goes through the query filters. Each is computed once per request and key,
// so the seven widgets of one project dashboard share one facts query.

public partial interface IWidgetSources
{
    /// <summary>The facts of one project the row set lacks: objective, the caller's flags, the last submitted update and request, milestone phases. Null when the caller cannot see it.</summary>
    Task<ProjectWidgetFacts?> ProjectFactsAsync(Guid projectId, CancellationToken ct);

    /// <summary>The pending decisions of the given projects (query filters: live, the project's visibility), with the caller's right to decide each.</summary>
    Task<List<ProjectDecisionFacts>> PendingDecisionsAsync(IReadOnlyCollection<Guid> projectIds, CancellationToken ct);

    /// <summary>A project's weekly history (F-7) through <see cref="IProjectSnapshotReader"/> over the widget's covered scope; null when hidden.</summary>
    Task<ProjectSnapshotHistoryDto?> ProjectHistoryAsync(Guid projectId, int weeks, CancellationToken ct);

    /// <summary>The project's active risks and issues: the <c>risks.top-open</c> source and order, one project, with kind and mitigation.</summary>
    Task<List<ProjectRiskRow>> ProjectRisksAsync(PortfolioProjectRow project, CancellationToken ct);
}

/// <summary>What the project widgets read about one project besides its row (WO-2026-12 W-3).</summary>
public sealed class ProjectWidgetFacts
{
    public Guid ProjectId { get; init; }
    public DateTime CreatedAt { get; init; }

    /// <summary>The strategic objective, as the project response names it (<c>strategicObjectiveStatement</c>).</summary>
    public Guid? ObjectiveId { get; init; }
    public string? ObjectiveCode { get; init; }
    public string? ObjectiveName { get; init; }

    /// <summary>The caller's flags from <see cref="IProjectAccessService.GetManyAsync"/> — the same values the project response carries.</summary>
    public bool CanRequestStatusUpdate { get; init; }
    public bool CanManageItems { get; init; }

    /// <summary>Milestone id → phase (null = no phase).</summary>
    public IReadOnlyDictionary<Guid, ProjectPhase?> Phases { get; init; } = new Dictionary<Guid, ProjectPhase?>();

    /// <summary>The last submitted status update (drafts are never read: the query asks for Submitted only).</summary>
    public Guid? UpdateId { get; init; }
    public DateTime? ReportDate { get; init; }
    public DateTime? SubmittedAt { get; init; }
    public string? AuthorName { get; init; }
    public string? Done { get; init; }
    public string? Next { get; init; }
    public string? Blockers { get; init; }
    public string? HeadlineIssue { get; init; }
    public string? AskOfSponsor { get; init; }

    public DateTime? LastRequestAt { get; init; }
    public string? LastRequestedByName { get; init; }
}

/// <summary>One pending decision as the project widgets list it (WO-2026-12 W-3).</summary>
public sealed record ProjectDecisionFacts(
    Guid Id, Guid ProjectId, string Code, string Title, string? ImpactIfLate, DateTime? NeededByDate, DateTime RaisedAt,
    ProjectDecisionStatus Status, string OwnerUserId, string OwnerName, bool IsMine, bool CanDecide);

internal sealed partial class WidgetSources
{
    /// <summary>A cached value that may be null (<see cref="Once{T}"/> caches reference types only).</summary>
    private sealed record Maybe<T>(T? Value) where T : class;

    private void EnsurePortfolioWidget(string what)
    {
        if (_portfolio is null)
            throw new InvalidOperationException($"{what} is read only by portfolio widgets (IPortfolioWidgetProvider).");
    }

    private static string NameOf(string? first, string? last, string? display) =>
        string.IsNullOrWhiteSpace(display) ? $"{first} {last}".Trim() : display!;

    public async Task<ProjectWidgetFacts?> ProjectFactsAsync(Guid projectId, CancellationToken ct)
    {
        EnsurePortfolioWidget("A project's facts");
        return (await Once($"project-facts:{projectId}", async () => new Maybe<ProjectWidgetFacts>(await FactsAsync(projectId, ct)))).Value;
    }

    private async Task<ProjectWidgetFacts?> FactsAsync(Guid projectId, CancellationToken ct)
    {
        var p = await _db.Projects.AsNoTracking()   // query filters: live, private workspaces, project roles
            .Where(x => x.Id == projectId)
            .Select(x => new
            {
                x.Id, x.WorkspaceId, x.ProjectManagerUserId, x.Status, x.CreatedAt, x.StrategicObjectiveId,
                ObjectiveCode = x.StrategicObjective != null ? x.StrategicObjective.ObjectiveCode : null,
                ObjectiveName = x.StrategicObjective != null ? x.StrategicObjective.Statement : null,
            })
            .FirstOrDefaultAsync(ct);
        if (p is null) return null;

        var access = (await new ProjectAccessService(_db)
                .GetManyAsync([new ProjectFacts(p.Id, p.WorkspaceId, p.ProjectManagerUserId, p.Status)]))
            .GetValueOrDefault(p.Id);

        var phases = await _db.Milestones.AsNoTracking()   // query filter: live, the project's visibility
            .Where(m => m.ProjectId == projectId)
            .Select(m => new { m.Id, m.Phase })
            .ToDictionaryAsync(m => m.Id, m => m.Phase, ct);

        var update = await _db.ProjectStatusUpdates.AsNoTracking()   // query filter: drafts are the author's; Submitted only here
            .Where(u => u.ProjectId == projectId && u.Status == ProjectStatusUpdateStatus.Submitted && u.SubmittedAt != null)
            .OrderByDescending(u => u.SubmittedAt).ThenByDescending(u => u.Id)
            .Select(u => new
            {
                u.Id, u.ReportDate, u.SubmittedAt, u.Done, u.Next, u.Blockers, u.HeadlineIssue, u.AskOfSponsor,
                u.Author.FirstName, u.Author.LastName, u.Author.DisplayName,
            })
            .FirstOrDefaultAsync(ct);

        var request = await _db.ProjectStatusUpdateRequests.AsNoTracking()   // query filter: follows the project
            .Where(r => r.ProjectId == projectId)
            .OrderByDescending(r => r.RequestedAt).ThenByDescending(r => r.Id)
            .Select(r => new { r.RequestedAt, r.RequestedBy.FirstName, r.RequestedBy.LastName, r.RequestedBy.DisplayName })
            .FirstOrDefaultAsync(ct);

        return new ProjectWidgetFacts
        {
            ProjectId = p.Id, CreatedAt = p.CreatedAt,
            ObjectiveId = p.ObjectiveName is null ? null : p.StrategicObjectiveId,
            ObjectiveCode = p.ObjectiveCode, ObjectiveName = p.ObjectiveName,
            CanRequestStatusUpdate = access?.CanRequestStatusUpdate == true,
            CanManageItems = access?.CanManageItems == true,
            Phases = phases,
            UpdateId = update?.Id, ReportDate = update?.ReportDate, SubmittedAt = update?.SubmittedAt,
            AuthorName = update is null ? null : NameOf(update.FirstName, update.LastName, update.DisplayName),
            Done = update?.Done, Next = update?.Next, Blockers = update?.Blockers,
            HeadlineIssue = update?.HeadlineIssue, AskOfSponsor = update?.AskOfSponsor,
            LastRequestAt = request?.RequestedAt,
            LastRequestedByName = request is null ? null : NameOf(request.FirstName, request.LastName, request.DisplayName),
        };
    }

    public Task<List<ProjectDecisionFacts>> PendingDecisionsAsync(IReadOnlyCollection<Guid> projectIds, CancellationToken ct)
    {
        EnsurePortfolioWidget("Pending decisions");
        var ids = projectIds.Distinct().OrderBy(id => id).ToList();
        return Once($"project-decisions:{string.Join(",", ids)}", async () =>
        {
            if (ids.Count == 0) return new List<ProjectDecisionFacts>();
            var rows = await _db.ProjectDecisions.AsNoTracking()   // query filter: live, the project's visibility
                .Where(d => d.Status == ProjectDecisionStatus.Pending && ids.Contains(d.ProjectId))
                .Select(d => new
                {
                    d.Id, d.ProjectId, d.DecisionCode, d.Title, d.ImpactIfLate, d.NeededByDate, d.RaisedAt, d.Status, d.IsDeleted,
                    d.DecisionOwnerUserId, d.DecisionOwner.FirstName, d.DecisionOwner.LastName, d.DecisionOwner.DisplayName,
                    d.Project.WorkspaceId, d.Project.ProjectManagerUserId, ProjectStatus = d.Project.Status,
                })
                .ToListAsync(ct);
            var rights = await new ProjectAccessService(_db).GetDecisionRightsAsync(rows
                .Select(d => new DecisionFacts(d.Id, new ProjectFacts(d.ProjectId, d.WorkspaceId, d.ProjectManagerUserId, d.ProjectStatus),
                    d.DecisionOwnerUserId, d.Status, d.IsDeleted))
                .ToList());
            return rows
                .Select(d => new ProjectDecisionFacts(d.Id, d.ProjectId, d.DecisionCode, d.Title, d.ImpactIfLate, d.NeededByDate,
                    d.RaisedAt, d.Status, d.DecisionOwnerUserId, NameOf(d.FirstName, d.LastName, d.DisplayName),
                    ProjectWidgetRules.IsMine(d.DecisionOwnerUserId, _db.CurrentUserId),
                    rights.GetValueOrDefault(d.Id)?.CanDecide == true))
                .ToList();
        });
    }

    public async Task<ProjectSnapshotHistoryDto?> ProjectHistoryAsync(Guid projectId, int weeks, CancellationToken ct)
    {
        EnsurePortfolioWidget("A project's history");
        if (_snapshots is null)
            throw new InvalidOperationException("A project's history needs the snapshot reader.");
        return (await Once($"project-history:{projectId}:{weeks}",
            async () => new Maybe<ProjectSnapshotHistoryDto>(await _snapshots.GetHistoryAsync(projectId, weeks, _portfolio!.Covered, ct)))).Value;
    }

    public Task<List<ProjectRiskRow>> ProjectRisksAsync(PortfolioProjectRow project, CancellationToken ct)
    {
        EnsurePortfolioWidget("A project's risks");
        return Once($"project-risks:{project.Id}", async () =>
        {
            var only = new Dictionary<Guid, RiskProject> { [project.Id] = new(project.Code, project.Name, project.WorkspaceTitle) };
            return (await RankedActiveRisksAsync(only, project.Id, ct))
                .Select(r => new ProjectRiskRow
                {
                    Id = r.Row.Id, Code = r.Row.Code, Title = r.Row.Title, ProjectId = r.Row.ProjectId,
                    ProjectCode = r.Row.ProjectCode, ProjectName = r.Row.ProjectName, WorkspaceTitle = r.Row.WorkspaceTitle,
                    Rating = r.Row.Rating, RatingLabel = r.Row.RatingLabel, Score = r.Row.Score, Status = r.Row.Status,
                    StatusLabel = r.Row.StatusLabel, DueDate = r.Row.DueDate, IsOverdue = r.Row.IsOverdue, OwnerName = r.Row.OwnerName,
                    Kind = r.Kind.ToString(), Mitigation = string.IsNullOrWhiteSpace(r.Mitigation) ? null : r.Mitigation,
                })
                .ToList();
        });
    }
}
