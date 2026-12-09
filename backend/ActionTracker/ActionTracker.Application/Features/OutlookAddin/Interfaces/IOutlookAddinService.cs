using ActionTracker.Application.Features.CreateTargets.DTOs;
using ActionTracker.Application.Features.OutlookAddin.DTOs;

namespace ActionTracker.Application.Features.OutlookAddin.Interfaces;

/// <summary>
/// WO-2026-13 O-1: the Outlook add-in's own reads — the pane's context and the records already
/// created from an e-mail. The target lists are <c>ICreateTargetsService</c>'s.
/// </summary>
public interface IOutlookAddinService
{
    /// <summary>The signed-in user, the three path flags, the upload rules and the web app's address.</summary>
    Task<OutlookAddinContextDto> GetContextAsync(CreatePermissions permissions, CancellationToken ct);

    /// <summary>
    /// The records created from the e-mail <paramref name="internetMessageId"/> that the caller may
    /// see — each record loaded through its own query filters (deleted, private workspace) and read
    /// only with its read permission; newest link first. 400 for a missing or too long id.
    /// </summary>
    Task<List<EmailLinkRecordDto>> GetLinksAsync(string? internetMessageId, LinkReadPermissions permissions, CancellationToken ct);
}
