using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Documents;
using ActionTracker.Application.Features.OutlookAddin.DTOs;
using ActionTracker.Application.Features.Projects.DTOs;
using Microsoft.AspNetCore.Http;
using static ActionTracker.Application.Features.OutlookAddin.EmailConversionRules;

namespace ActionTracker.Application.Features.OutlookAddin.Interfaces;

/// <summary>
/// WO-2026-13 O-2: an e-mail converted into an action item or a project. The add-in is another door
/// to the same rooms: the record is created by <c>IActionItemService</c> / <c>IProjectService</c>
/// from their own create DTO (every permission, guard, rule and notification of the web route), its
/// <c>EmailLink</c> is saved in the same transaction, and the files then go one by one through
/// <c>IDocumentService</c> under its limits — each attached or skipped with the reason; a refused
/// file never cancels the record (Q9).
/// </summary>
public interface IEmailConversionService
{
    /// <summary>
    /// The description as the record keeps it (cleaned, cut at the record's description column with the
    /// marker) — applied before the create DTO is validated. <paramref name="entityType"/> is an
    /// <see cref="EmailLinkEntityTypes"/> value.
    /// </summary>
    (string? Text, bool Cut) PrepareDescription(string? description, string entityType);

    /// <summary>
    /// Creates the action item (source Email, the reference and the received day set here) and its
    /// link, then the files. Exceptions are the web route's.
    /// </summary>
    Task<EmailActionItemResultDto> CreateActionItemAsync(
        ActionItemCreateDto item, EmailOrigin email, bool descriptionCut,
        IReadOnlyList<IFormFile> files, DocumentCaller caller, CancellationToken ct);

    /// <summary>
    /// Creates the project (Draft) and its link, sends the web route's creation notifications after the
    /// commit, then reports every file skipped (a project takes no files — DocumentService's answer).
    /// </summary>
    Task<EmailProjectResultDto> CreateProjectAsync(
        ProjectCreateDto project, EmailOrigin email, bool descriptionCut,
        IReadOnlyList<IFormFile> files, DocumentCaller caller, CancellationToken ct);
}
