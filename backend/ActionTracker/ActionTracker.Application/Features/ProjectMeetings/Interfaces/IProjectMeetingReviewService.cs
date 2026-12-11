using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ProjectMeetings.DTOs;

namespace ActionTracker.Application.Features.ProjectMeetings.Interfaces;

/// <summary>
/// The review of a meeting's proposed actions and the creation of action items from them (WO-2026-14 MM-3).
/// Every route answers 404 for a project the caller cannot see and for a meeting or proposed action that is
/// not one of its live ones; 403 without the right to manage the project; 409 for a closed project
/// (with the project rules' reason) and for a meeting that is not in the state the write needs. The caller
/// is <c>IAppDbContext.CurrentUserId</c>. Logs carry ids, counts and kinds only.
/// </summary>
public interface IProjectMeetingReviewService
{
    /// <summary>
    /// The review: the proposed actions with owner suggestions and flags, the milestones and the assignable
    /// people. Needs the manage right; a meeting not yet read (or whose reading failed) is 409.
    /// </summary>
    Task<MeetingReviewDto> GetReviewAsync(Guid projectId, Guid meetingId, bool holdsActionItemsCreate, CancellationToken ct = default);

    /// <summary>Corrects the meeting's title, number and date (400 for a field, 409 when the review is finished).</summary>
    Task<MeetingReviewDto> UpdateMeetingAsync(
        Guid projectId, Guid meetingId, MeetingReviewMeetingUpdateDto body, bool holdsActionItemsCreate, CancellationToken ct = default);

    /// <summary>Sets the reviewer's fields of one proposed action (409 once its item is created).</summary>
    Task<MeetingReviewDto> UpdateActionAsync(
        Guid projectId, Guid meetingId, Guid actionId, MeetingReviewActionUpdateDto body, bool holdsActionItemsCreate,
        CancellationToken ct = default);

    /// <summary>Skips (<paramref name="skip"/>) or restores one proposed action. The meeting is finished when none is left proposed.</summary>
    Task<MeetingReviewDto> SetSkippedAsync(
        Guid projectId, Guid meetingId, Guid actionId, bool skip, bool holdsActionItemsCreate, CancellationToken ct = default);

    /// <summary>Finishes the review: every proposed action left becomes skipped. Any project status.</summary>
    Task<MeetingReviewDto> CompleteAsync(Guid projectId, Guid meetingId, bool holdsActionItemsCreate, CancellationToken ct = default);

    /// <summary>Re-opens a finished review, while the project accepts items.</summary>
    Task<MeetingReviewDto> ReopenAsync(Guid projectId, Guid meetingId, bool holdsActionItemsCreate, CancellationToken ct = default);

    /// <summary>
    /// Creates an action item from each chosen proposed action, in the meeting's order, each in its own
    /// transaction with its state: <c>IActionItemService.CreateAsync</c> as the caller with the web create
    /// DTO (source Meeting, "MoM …", the meeting's date). A refusal leaves the row proposed with the
    /// reason and does not stop the others; a row already created is answered as created and never created
    /// again. A missing or future meeting date refuses the whole request (400).
    /// </summary>
    Task<MeetingConvertResultDto> ConvertAsync(
        Guid projectId, Guid meetingId, MeetingConvertRequestDto body, MeetingConvertHooks hooks, CancellationToken ct = default);

    /// <summary>
    /// The meeting an action item was created from, while the caller can see the item and that meeting;
    /// otherwise 404 with one text — a hidden item, a removed or hidden meeting, an item made elsewhere and a
    /// made-up id are answered alike.
    /// </summary>
    Task<ActionItemMeetingDto> GetItemMeetingAsync(Guid actionItemId, CancellationToken ct = default);
}

/// <summary>
/// What only the web layer knows, passed in by the convert route: the web create route's model validation
/// (null = valid) and its answer to a create that throws (status and message as the web route answers them).
/// </summary>
public sealed record MeetingConvertHooks(
    Func<ActionItemCreateDto, MeetingConvertRefusal?> Validate,
    Func<Exception, MeetingConvertRefusal> RefusalOf,
    bool HoldsActionItemsCreate);
