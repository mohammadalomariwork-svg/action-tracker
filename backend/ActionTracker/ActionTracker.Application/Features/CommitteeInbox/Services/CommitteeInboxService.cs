using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.CommitteeInbox.DTOs;
using ActionTracker.Application.Features.CommitteeInbox.Interfaces;
using ActionTracker.Application.Features.CreateTargets.DTOs;
using ActionTracker.Application.Features.CreateTargets.Interfaces;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Application.Features.CommitteeInbox.Services;

/// <inheritdoc />
public class CommitteeInboxService : ICommitteeInboxService
{
    private readonly IAppDbContext _db;
    private readonly ICreateTargetsService _targets;
    private readonly IActionItemService _actionItems;
    private readonly IWorkCalendarService _calendars;
    private readonly ICommitteeInboxWriter _writer;
    private readonly ICommitteeInboxSchemaState _schema;
    private readonly ILogger<CommitteeInboxService> _logger;

    public CommitteeInboxService(
        IAppDbContext db,
        ICreateTargetsService targets,
        IActionItemService actionItems,
        IWorkCalendarService calendars,
        ICommitteeInboxWriter writer,
        ICommitteeInboxSchemaState schema,
        ILogger<CommitteeInboxService> logger)
    {
        _db = db;
        _targets = targets;
        _actionItems = actionItems;
        _calendars = calendars;
        _writer = writer;
        _schema = schema;
        _logger = logger;
    }

    private string UserId => _db.CurrentUserId
        ?? throw new UnauthorizedAccessException("The committee inbox needs a signed-in user.");

    // ── Reads ────────────────────────────────────────────────────────────────

    /// <inheritdoc />
    public async Task<CommitteeInboxPageDto> GetMineAsync(int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        pageSize = pageSize < 1 ? CommitteeInboxRules.DefaultPageSize : Math.Min(pageSize, CommitteeInboxRules.MaxPageSize);
        var result = new CommitteeInboxPageDto { Page = page, PageSize = pageSize };
        if (!await _schema.IsAvailableAsync(ct))
        {
            result.Available = false;
            return result;
        }

        var mine = await MineAsync(ct);
        if (mine is null) return result;

        var open = mine.Where(CommitteeInboxRules.Open);
        result.TotalCount = await open.CountAsync(ct);
        var rows = await open
            .OrderByDescending(r => r.SentDate).ThenByDescending(r => r.InboxId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(ct);
        result.Items = rows.Select(ToItem).ToList();
        return result;
    }

    /// <inheritdoc />
    public async Task<CommitteeInboxCountDto> CountMineAsync(CancellationToken ct)
    {
        if (!await _schema.IsAvailableAsync(ct))
            return new CommitteeInboxCountDto { Count = 0, Available = false };
        var mine = await MineAsync(ct);
        return new CommitteeInboxCountDto
        {
            Count = mine is null ? 0 : await mine.Where(CommitteeInboxRules.Open).CountAsync(ct),
        };
    }

    /// <inheritdoc />
    public async Task<CommitteeOriginDto> GetOriginAsync(Guid actionItemId, CancellationToken ct)
    {
        // The item through its own query filters: an unknown or hidden item is answered like one
        // that did not come from a meeting.
        var item = await _db.ActionItems.AsNoTracking()
            .Where(a => a.Id == actionItemId)
            .Select(a => new { a.Id, a.Source })
            .FirstOrDefaultAsync(ct);
        if (item is null || item.Source != ActionSource.Meeting || !await _schema.IsAvailableAsync(ct))
            throw new KeyNotFoundException(CommitteeInboxRules.NoOrigin);

        // Found again by the converted line in the notes (a scan of their table — housekeeping list:
        // a link table if the inbox grows).
        var marker = CommitteeInboxRules.OriginMarker(item.Id);
        var row = await _db.CommitteeInbox
            .Where(r => r.Notes != null && r.Notes.Contains(marker))
            .OrderBy(r => r.InboxId)
            .FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException(CommitteeInboxRules.NoOrigin);

        return new CommitteeOriginDto
        {
            ActionItemId = item.Id,
            CommitteeActionId = row.ActionId,
            CommitteeCode = row.CommitteeCode,
            CommitteeName = row.CommitteeName,
            MeetingNumber = row.MeetingNumber,
            MeetingDate = row.MeetingDate.Date,
            ActionNumber = row.ActionNumber,
        };
    }

    // ── Convert ──────────────────────────────────────────────────────────────

    /// <inheritdoc />
    public async Task<ActionItemCreateDto> PrepareConversionAsync(
        int inboxId, CommitteeInboxConvertDto body, CreatePermissions permissions, CancellationToken ct)
    {
        var row = await RequireMyOpenRowAsync(inboxId, ct);
        var userId = UserId;

        // Where (Q3): a place where the caller may create and is in the assignee pool — the shared
        // targets service decides (404 with its own text otherwise; 400 for neither / both).
        var pool = (await _targets.GetAssigneesAsync(
                body.WorkspaceId, body.ProjectId, Array.Empty<string>(), permissions, ct, CreateTargetAssignee.Caller))
            .Pool.Select(u => u.UserId).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var others = body.AssigneeIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).ToList();
        if (others.Any(id => !pool.Contains(id)))
            throw new ArgumentException(CommitteeInboxRules.AssigneeNotInPool);
        var assignees = new List<string> { userId };
        assignees.AddRange(others.Where(id => !string.Equals(id, userId, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase));

        var projectId = body.ProjectId is { } p && p != Guid.Empty ? p : (Guid?)null;
        var workspaceId = projectId is { } pid
            ? await _db.Projects.AsNoTracking().Where(x => x.Id == pid).Select(x => x.WorkspaceId).FirstAsync(ct)
            : body.WorkspaceId!.Value;

        var today = await ActionItemActualDates.TodayForWorkspaceAsync(_calendars, workspaceId, ct);
        return new ActionItemCreateDto
        {
            Title = body.Title,
            Description = body.Description ?? string.Empty,
            WorkspaceId = workspaceId,
            ProjectId = projectId,
            MilestoneId = body.MilestoneId,
            AssigneeIds = assignees,
            Priority = body.Priority!.Value,
            StartDate = body.StartDate,
            DueDate = body.DueDate!.Value,
            Tags = body.Tags,
            // Q6: no new source value — a meeting, with the committee and meeting as the reference.
            Source = ActionSource.Meeting,
            SourceReference = CommitteeInboxRules.SourceReference(row),
            SourceDate = CommitteeInboxRules.SourceDate(row.MeetingDate, today),
        };
    }

    /// <inheritdoc />
    public async Task<CommitteeInboxConvertResultDto> ConvertAsync(int inboxId, ActionItemCreateDto item, CancellationToken ct)
    {
        var userId = UserId;
        ActionItemResponseDto created;
        await using (var transaction = await BeginTransactionAsync(ct))
        {
            // Of two requests on the same row exactly one gets past this; the other waits for the
            // first to finish and then finds the row read.
            if (!await _writer.TryClaimAsync(inboxId, ct))
                throw new CommitteeInboxHandledException(CommitteeInboxRules.AlreadyHandled);

            // The web route's create, as the caller; a refusal leaves the transaction uncommitted.
            created = await _actionItems.CreateAsync(item, userId, ct);

            await _writer.CompleteConversionAsync(
                inboxId, CommitteeInboxRules.ConvertedLine(created.Id, created.ActionId, userId, DateTime.UtcNow), ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }

        _logger.LogInformation(
            "Committee inbox row {InboxId} converted to action item {ActionItemId} by user {UserId}",
            inboxId, created.Id, userId);
        return new CommitteeInboxConvertResultDto { InboxId = inboxId, ActionItem = created };
    }

    // ── Dismiss ──────────────────────────────────────────────────────────────

    /// <inheritdoc />
    public async Task DismissAsync(int inboxId, string? reason, CancellationToken ct)
    {
        await RequireMyOpenRowAsync(inboxId, ct);
        var userId = UserId;
        var line = CommitteeInboxRules.DismissedLine(userId, DateTime.UtcNow, reason);   // 400 for a long reason
        if (!await _writer.TryDismissAsync(inboxId, line, ct))
            throw new CommitteeInboxHandledException(CommitteeInboxRules.AlreadyHandled);

        _logger.LogInformation("Committee inbox row {InboxId} dismissed by user {UserId}", inboxId, userId);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>
    /// The rows addressed to the caller (Q2), or null when the caller has no e-mail to match.
    /// The employee-number fallback reads <c>ku_employee_info</c> by the caller's e-mail.
    /// </summary>
    private async Task<IQueryable<CommitteeInboxRow>?> MineAsync(CancellationToken ct)
    {
        var userId = UserId;
        var email = CommitteeInboxRules.NormalizeEmail(await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => u.Email)
            .FirstOrDefaultAsync(ct));
        if (email is null) return null;

        var empNos = await _db.KuEmployeeInfo.AsNoTracking()
            .Where(e => e.EmailAddress != null && e.EmailAddress.Trim().ToLower() == email && e.EmpNo != null)
            .Select(e => e.EmpNo!.Trim())
            .Distinct()
            .ToListAsync(ct);

        return _db.CommitteeInbox.Where(CommitteeInboxRules.AddressedTo(email, empNos, _db.Users));
    }

    /// <summary>The caller's row, still open: 503 / 404 (not theirs, or unknown — one text) / 409.</summary>
    private async Task<CommitteeInboxRow> RequireMyOpenRowAsync(int inboxId, CancellationToken ct)
    {
        if (!await _schema.IsAvailableAsync(ct))
            throw new CommitteeInboxUnavailableException();
        var mine = await MineAsync(ct);
        var row = mine is null ? null : await mine.FirstOrDefaultAsync(r => r.InboxId == inboxId, ct);
        if (row is null)
            throw new KeyNotFoundException(CommitteeInboxRules.RowNotFound);
        if (!CommitteeInboxRules.IsOpen(row))
            throw new CommitteeInboxHandledException(CommitteeInboxRules.HandledReason(row));
        return row;
    }

    private static CommitteeInboxItemDto ToItem(CommitteeInboxRow r)
    {
        var (description, cut) = CommitteeInboxRules.SuggestedDescription(r.ActionDescription);
        return new CommitteeInboxItemDto
        {
            InboxId = r.InboxId,
            CommitteeActionId = r.ActionId,
            CommitteeCode = r.CommitteeCode,
            CommitteeName = r.CommitteeName,
            MeetingNumber = r.MeetingNumber,
            MeetingDate = r.MeetingDate.Date,
            ActionNumber = r.ActionNumber,
            ActionOwner = r.ActionOwner,
            StatusName = r.StatusName,
            Priority = r.Priority,
            DueDate = r.DueDate?.Date,
            ReceivedDate = r.SentDate.Date,
            Text = CommitteeInboxRules.CleanText(r.ActionDescription),
            SuggestedTitle = CommitteeInboxRules.SuggestedTitle(r.ActionDescription, r.ActionNumber),
            SuggestedDescription = description,
            DescriptionCut = cut,
            SuggestedPriority = CommitteeInboxRules.SuggestedPriority(r.Priority),
            SourceReference = CommitteeInboxRules.SourceReference(r),
        };
    }

    /// <summary>
    /// A database transaction on a real database (as <c>EmailConversionService</c> opens one); none on
    /// the tests' InMemory provider, where the writer only checks at the claim and writes at the end.
    /// </summary>
    private async Task<IDbContextTransaction?> BeginTransactionAsync(CancellationToken ct) =>
        _db is DbContext context
        && context.Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory"
        && context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync(ct)
            : null;
}
