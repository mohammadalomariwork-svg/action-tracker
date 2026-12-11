using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Middleware;

/// <summary>
/// Global exception handler that converts unhandled exceptions to RFC 7807
/// ProblemDetails responses. Stack traces are suppressed in Production.
/// </summary>
public class ExceptionMiddleware : IMiddleware
{
    private readonly ILogger<ExceptionMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public ExceptionMiddleware(ILogger<ExceptionMiddleware> logger, IHostEnvironment env)
    {
        _logger = logger;
        _env    = env;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    /// <summary>
    /// The status and title this middleware answers an exception with. Public so that a route answering
    /// several creates at once (WO-2026-14 MM-3's convert) reports each refusal as the web route would.
    /// </summary>
    public static (int Status, string Title) StatusOf(Exception ex) => ex switch
    {
        // WO-2026-11 P-2: visible project, link does not allow the change (before its base type).
        ActionTracker.Application.Features.ProjectPeople.ProjectAccessDeniedException => (StatusCodes.Status403Forbidden, "Forbidden"),
        // WO-2026-11 P-4: the project's state refuses the write (closed project, milestone
        // still holding items) — before InvalidOperationException's 422.
        ActionTracker.Application.Features.Projects.ProjectRuleConflictException => (StatusCodes.Status409Conflict, "Conflict"),
        UnauthorizedAccessException => (StatusCodes.Status401Unauthorized,          "Unauthorized"),
        ArgumentException           => (StatusCodes.Status400BadRequest,            "Bad Request"),
        KeyNotFoundException        => (StatusCodes.Status404NotFound,              "Not Found"),
        InvalidOperationException   => (StatusCodes.Status422UnprocessableEntity,   "Unprocessable Entity"),
        _                           => (StatusCodes.Status500InternalServerError,   "Internal Server Error"),
    };

    /// <summary>The exception's text is written for users: the answer carries it as <c>message</c> in every environment.</summary>
    public static bool IsUserFacing(Exception ex) =>
        ex is ActionTracker.Application.Features.ProjectPeople.ProjectAccessDeniedException
            or ActionTracker.Application.Features.Projects.IUserFacingException;

    /// <summary>
    /// The text the client shows for this middleware's answer: <c>message</c> when there is one, else
    /// <c>detail</c> (the title in Production).
    /// </summary>
    public static string ClientMessage(Exception ex, bool isProduction) =>
        IsUserFacing(ex) || !isProduction ? ex.Message : StatusOf(ex).Title;

    private async Task HandleExceptionAsync(HttpContext context, Exception ex)
    {
        var (statusCode, title) = StatusOf(ex);

        // Log server errors at Error level, client errors at Warning
        if (statusCode >= 500)
            _logger.LogError(ex, "Unhandled server exception: {Message}", ex.Message);
        else
            _logger.LogWarning(ex, "Handled client exception ({Status}): {Message}", statusCode, ex.Message);

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title  = title,
            // In production only the title is surfaced; detail is available in non-production
            Detail = _env.IsProduction() ? title : ex.Message,
        };

        // WO-2026-11 P-2: the project-access reason is written for users; the client shows `message`.
        // WO-2026-11 P-4: so are the project-rule refusals (409 / 400) — every environment.
        if (IsUserFacing(ex))
            problemDetails.Extensions["message"] = ex.Message;

        // Stack trace only in non-production environments
        if (!_env.IsProduction() && ex.StackTrace is not null)
            problemDetails.Extensions["stackTrace"] = ex.StackTrace;

        context.Response.StatusCode  = statusCode;
        context.Response.ContentType = "application/problem+json";

        await context.Response.WriteAsJsonAsync(problemDetails);
    }
}
