using ActionTracker.API.Controllers;
using ActionTracker.API.Middleware;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.Calendars;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Tags;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.ProjectMeetings;

/// <summary>
/// WO-2026-14 MM-3 — a refused create, as the web create route answers it: its own four catches, then the
/// exception middleware's mapping (with <c>message</c> for a reason written for users, else <c>detail</c> —
/// the title in Production). One list, used by the web route and the meeting convert.
/// </summary>
public class ActionItemCreateRefusalsTests
{
    private static readonly NonWorkingDateException NonWorking = new("KU Standard",
        new[] { new NonWorkingDate("Planned end", new DateOnly(2030, 6, 8), new DateOnly(2030, 6, 10)) });

    public static TheoryData<Exception, int, string, string> Cases() => new()
    {
        // The web route's own answers (ApiResponse with the message, every environment).
        { NonWorking, 400, NonWorking.Message, NonWorking.Message },
        { new TagRuleException("Tag too long."), 400, "Tag too long.", "Tag too long." },
        { new ActionSourceRuleException("Source date after today."), 400, "Source date after today.", "Source date after today." },
        { new TagsUnavailableException(), 503, new TagsUnavailableException().Message, new TagsUnavailableException().Message },
        // The middleware's, written for users.
        { new ProjectAccessDeniedException("You cannot add items here."), 403, "You cannot add items here.", "You cannot add items here." },
        { new ProjectClosedForChangesException("The project is completed."), 409, "The project is completed.", "The project is completed." },
        { new PlannedDatesOutsideException("Outside M2."), 400, "Outside M2.", "Outside M2." },
        // The middleware's, not written for users: detail, the title in Production.
        { new ArgumentException("raw"), 400, "raw", "Bad Request" },
        { new KeyNotFoundException("Project x not found."), 404, "Project x not found.", "Not Found" },
        { new InvalidOperationException("raw"), 422, "raw", "Unprocessable Entity" },
        { new UnauthorizedAccessException("raw"), 401, "raw", "Unauthorized" },
        { new Exception("boom"), 500, "boom", "Internal Server Error" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Each_refusal_has_the_web_route_s_status_and_message(Exception ex, int status, string message, string productionMessage)
    {
        ActionItemCreateRefusals.Of(ex, isProduction: false).Should().Be(new Application.Features.ProjectMeetings.DTOs.MeetingConvertRefusal(status, message));
        ActionItemCreateRefusals.Of(ex, isProduction: true).Should().Be(new Application.Features.ProjectMeetings.DTOs.MeetingConvertRefusal(status, productionMessage));
    }

    [Fact]
    public void The_middleware_s_own_mapping_is_unchanged_by_the_extraction()
    {
        ExceptionMiddleware.StatusOf(new ProjectAccessDeniedException("x")).Should().Be((403, "Forbidden"));
        ExceptionMiddleware.StatusOf(new ProjectClosedForChangesException("x")).Should().Be((409, "Conflict"));
        ExceptionMiddleware.StatusOf(new ArgumentNullException("x")).Should().Be((400, "Bad Request"));
        ExceptionMiddleware.IsUserFacing(new PlannedDatesOutsideException("x")).Should().BeTrue();
        ExceptionMiddleware.IsUserFacing(new ArgumentException("x")).Should().BeFalse();
        ActionItemCreateRefusals.Handled(new ArgumentException("x")).Should().BeNull("left to the middleware");
    }
}
