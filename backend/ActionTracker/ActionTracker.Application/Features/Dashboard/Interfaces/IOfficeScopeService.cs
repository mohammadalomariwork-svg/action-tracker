namespace ActionTracker.Application.Features.Dashboard.Interfaces;

/// <summary>
/// Resolves the office scope of an office workspace (WO-2026-12 F-5, AM-1 / AM-2) for the
/// <c>createdByOfficeOf</c> list filter — and, from F-6, the portfolio scope.
/// </summary>
public interface IOfficeScopeService
{
    /// <summary>
    /// The scope of <paramref name="officeWorkspaceId"/>, or null when the caller does not see that
    /// workspace as a workspace (the dashboard workspace selector's rule) or it does not exist —
    /// the two are answered alike. In system context (no caller) every workspace counts.
    /// </summary>
    Task<OfficeScope?> ResolveAsync(Guid officeWorkspaceId, CancellationToken ct = default);
}
