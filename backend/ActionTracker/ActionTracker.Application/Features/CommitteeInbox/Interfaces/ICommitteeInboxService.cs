using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.CommitteeInbox.DTOs;
using ActionTracker.Application.Features.CreateTargets.DTOs;

namespace ActionTracker.Application.Features.CommitteeInbox.Interfaces;

/// <summary>
/// WO-2026-15 CM-1 — the committee inbox: the committee actions the committees management system
/// sent to the caller (<c>dbo.CMT_ActionsInbox</c>), turned into action items or set aside.
/// <para>
/// Only the caller's own open rows exist for them (<see cref="CommitteeInboxRules"/>, Q2); any other
/// row id is answered like a made-up one (404). Where the item may go comes from
/// <c>ICreateTargetsService</c> with <see cref="CreateTargetAssignee.Caller"/> — places where the
/// caller may create and be assigned (Q3); the item is created by <c>IActionItemService.CreateAsync</c>,
/// exactly as <c>POST /api/action-items</c> creates it, with source Meeting (Q6).
/// </para>
/// </summary>
public interface ICommitteeInboxService
{
    /// <summary>The caller's open rows, newest first; page size 1–50 (default 20).</summary>
    Task<CommitteeInboxPageDto> GetMineAsync(int page, int pageSize, CancellationToken ct);

    /// <summary>How many open rows the caller has.</summary>
    Task<CommitteeInboxCountDto> CountMineAsync(CancellationToken ct);

    /// <summary>
    /// Checks a Create action request and builds the web route's create DTO from it — nothing is
    /// written. 404: not the caller's row, or the place is not a target where the caller can be
    /// assigned; 409: the row was already converted or dismissed; 400: neither or both places, or an
    /// assignee outside the place's pool; 503: the table cannot be read.
    /// </summary>
    Task<ActionItemCreateDto> PrepareConversionAsync(
        int inboxId, CommitteeInboxConvertDto body, CreatePermissions permissions, CancellationToken ct);

    /// <summary>
    /// In one transaction: claims the row (409 when another request did), creates the item with
    /// <c>IActionItemService.CreateAsync</c> as the caller, appends the converted line. A refusal of the
    /// create rolls the claim back: the row stays unread and unchanged.
    /// </summary>
    Task<CommitteeInboxConvertResultDto> ConvertAsync(int inboxId, ActionItemCreateDto item, CancellationToken ct);

    /// <summary>Marks the caller's open row read with the dismissed line (Q5). 404 / 409 / 400 / 503 as above.</summary>
    Task DismissAsync(int inboxId, string? reason, CancellationToken ct);

    /// <summary>
    /// The committee and meeting an action item came from, for anyone who sees the item. 404 — one
    /// text — when the item is unknown, hidden, not from a meeting, or its row is not found.
    /// </summary>
    Task<CommitteeOriginDto> GetOriginAsync(Guid actionItemId, CancellationToken ct);
}
