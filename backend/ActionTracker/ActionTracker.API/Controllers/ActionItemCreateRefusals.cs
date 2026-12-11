using ActionTracker.API.Middleware;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.Calendars;
using ActionTracker.Application.Features.ProjectMeetings.DTOs;
using ActionTracker.Application.Features.Tags;

namespace ActionTracker.API.Controllers;

/// <summary>
/// How the web create route (<c>POST /api/action-items</c>) answers a refused create — in one place, so
/// that a route creating several items at once (WO-2026-14 MM-3's convert) reports each refusal with the
/// web route's status and message. The web route answers <see cref="Handled"/> itself and leaves the rest
/// to <see cref="ExceptionMiddleware"/>. A new catch on the web create route goes here.
/// </summary>
public static class ActionItemCreateRefusals
{
    /// <summary>
    /// The refusals the web create route answers itself (<c>ApiResponse.Fail</c> with the message — the
    /// middleware would hide it in Production); null for every other exception.
    /// </summary>
    public static (int Status, string Message)? Handled(Exception ex) => ex switch
    {
        // The user needs to see which date (C-3), which tag (A-5), which source value (F-5).
        NonWorkingDateException or TagRuleException or ActionSourceRuleException => (StatusCodes.Status400BadRequest, ex.Message),
        // The tag tables are missing (migration pending).
        TagsUnavailableException => (StatusCodes.Status503ServiceUnavailable, ex.Message),
        _ => null,
    };

    /// <summary>The web create route's status and the message its answer carries, for any exception of the create.</summary>
    public static MeetingConvertRefusal Of(Exception ex, bool isProduction) =>
        Handled(ex) is { } handled
            ? new MeetingConvertRefusal(handled.Status, handled.Message)
            : new MeetingConvertRefusal(ExceptionMiddleware.StatusOf(ex).Status, ExceptionMiddleware.ClientMessage(ex, isProduction));
}
