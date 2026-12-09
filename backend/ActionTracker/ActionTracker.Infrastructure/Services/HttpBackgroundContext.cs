using ActionTracker.Application.Common.Interfaces;
using Microsoft.AspNetCore.Http;

namespace ActionTracker.Infrastructure.Services;

/// <summary>
/// <see cref="IBackgroundContext"/> from ASP.NET Core: background = no HTTP request on this execution flow
/// (Hangfire workers, startup, console hosts). Every controller action runs inside one, signed in or not.
/// </summary>
public sealed class HttpBackgroundContext : IBackgroundContext
{
    private readonly IHttpContextAccessor _accessor;

    public HttpBackgroundContext(IHttpContextAccessor accessor) => _accessor = accessor;

    public bool IsBackground => _accessor.HttpContext is null;
}
