using System.Text.Json;
using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Extensions;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.CreateTargets.DTOs;
using ActionTracker.Application.Features.CreateTargets.Interfaces;
using ActionTracker.Application.Features.Documents;
using ActionTracker.Application.Features.Documents.Services;
using ActionTracker.Application.Features.OutlookAddin.DTOs;
using ActionTracker.Application.Features.OutlookAddin.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ActionTracker.Application.Features.OutlookAddin.Services;

/// <inheritdoc />
public class OutlookAddinService : IOutlookAddinService
{
    public const string MessageIdRequired = "The e-mail's internet message id is required.";
    public static string MessageIdTooLong =>
        $"The e-mail's internet message id is at most {EmailLinkEntityTypes.InternetMessageIdMaxLength} characters.";

    private readonly IAppDbContext _db;
    private readonly ICreateTargetsService _targets;
    private readonly AppSettings _settings;

    public OutlookAddinService(IAppDbContext db, ICreateTargetsService targets, IOptions<AppSettings> settings)
    {
        _db = db;
        _targets = targets;
        _settings = settings.Value;
    }

    /// <inheritdoc />
    public async Task<OutlookAddinContextDto> GetContextAsync(CreatePermissions permissions, CancellationToken ct)
    {
        var userId = _db.CurrentUserId ?? string.Empty;
        var user = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.FirstName, u.LastName, u.Email })
            .FirstOrDefaultAsync(ct);

        // Each flag: the permission and at least one target (the target lists are empty without it).
        var itemWorkspaces    = await _targets.GetWorkspaceTargetsAsync(CreateTargetKind.ActionItem, permissions, ct);
        var projectWorkspaces = await _targets.GetWorkspaceTargetsAsync(CreateTargetKind.Project, permissions, ct);
        var projects          = await _targets.GetProjectTargetsAsync(null, 1, 1, permissions, ct);

        return new OutlookAddinContextDto
        {
            User = new OutlookAddinUserDto
            {
                UserId = userId,
                Name = user is null ? string.Empty : $"{user.FirstName} {user.LastName}".Trim(),
                Email = user?.Email ?? string.Empty,
            },
            CanCreateActionItem = itemWorkspaces.Count > 0,
            CanCreateProject    = projectWorkspaces.Count > 0,
            CanAddToProject     = projects.TotalCount > 0,
            Documents = new OutlookAddinDocumentLimitsDto
            {
                MaxFileSizeBytes    = DocumentService.MaxFileSizeBytes,
                AllowedExtensions   = DocumentService.AllowedFileExtensions.ToList(),
                AllowedContentTypes = DocumentService.AllowedFileContentTypes.ToList(),
                ActionItem = FileRules(DocumentEntityTypes.ActionItem),
                Project    = FileRules(DocumentEntityTypes.Project),
            },
            WebAppBaseUrl = BaseUrl,
        };
    }

    /// <inheritdoc />
    public async Task<List<EmailLinkRecordDto>> GetLinksAsync(
        string? internetMessageId, LinkReadPermissions permissions, CancellationToken ct)
    {
        var messageId = internetMessageId?.Trim();
        if (string.IsNullOrEmpty(messageId))
            throw new ArgumentException(MessageIdRequired);
        if (messageId.Length > EmailLinkEntityTypes.InternetMessageIdMaxLength)
            throw new ArgumentException(MessageIdTooLong);

        // The link rows have no query filter: only their record ids are read here, and a row is
        // answered only when its record loads through the record's own filters for the caller.
        var links = await _db.EmailLinks.AsNoTracking()
            .Where(l => l.InternetMessageId == messageId)
            .Select(l => new { l.EntityType, l.EntityId, l.CreatedAt })
            .ToListAsync(ct);

        var itemIds = permissions.ActionItemsView
            ? links.Where(l => l.EntityType == EmailLinkEntityTypes.ActionItem).Select(l => l.EntityId).Distinct().ToList()
            : new List<Guid>();
        var projectIds = permissions.ProjectsView
            ? links.Where(l => l.EntityType == EmailLinkEntityTypes.Project).Select(l => l.EntityId).Distinct().ToList()
            : new List<Guid>();

        var items = itemIds.Count == 0
            ? new Dictionary<Guid, (string Code, string Title, string Status, string Label)>()
            : (await _db.ActionItems.AsNoTracking()
                .Where(a => itemIds.Contains(a.Id))
                .Select(a => new { a.Id, a.ActionId, a.Title, a.Status })
                .ToListAsync(ct))
                .ToDictionary(a => a.Id, a => (a.ActionId, a.Title, WireName(a.Status), a.Status.GetDescription()));
        var projects = projectIds.Count == 0
            ? new Dictionary<Guid, (string Code, string Title, string Status, string Label)>()
            : (await _db.Projects.AsNoTracking()
                .Where(p => projectIds.Contains(p.Id))
                .Select(p => new { p.Id, p.ProjectCode, p.Name, p.Status })
                .ToListAsync(ct))
                .ToDictionary(p => p.Id, p => (p.ProjectCode, p.Name, WireName(p.Status), p.Status.GetDescription()));

        var result = new List<EmailLinkRecordDto>();
        var seen = new HashSet<(string, Guid)>();
        foreach (var link in links.OrderByDescending(l => l.CreatedAt))
        {
            if (!seen.Add((link.EntityType, link.EntityId))) continue;
            (string Code, string Title, string Status, string Label) record;
            string url;
            if (link.EntityType == EmailLinkEntityTypes.ActionItem && items.TryGetValue(link.EntityId, out var item))
                (record, url) = (item, $"{BaseUrl}/actions/{link.EntityId}/view");
            else if (link.EntityType == EmailLinkEntityTypes.Project && projects.TryGetValue(link.EntityId, out var project))
                (record, url) = (project, $"{BaseUrl}/projects/{link.EntityId}");
            else
                continue;
            result.Add(new EmailLinkRecordDto
            {
                EntityType = link.EntityType,
                EntityId = link.EntityId,
                Code = record.Code,
                Title = record.Title,
                Status = record.Status,
                StatusLabel = record.Label,
                Url = url,
                LinkedAt = link.CreatedAt,
            });
        }
        return result;
    }

    public const string EntityTypeMustBeKnown = "'entityType' must be ActionItem or Project.";
    public const string RecordNotFound = "The record was not found.";
    public const string ActionItemsViewNeeded = "You need the ActionItems.View permission to read an action item's e-mail.";
    public const string ProjectsViewNeeded = "You need the Projects.View permission to read a project's e-mail.";

    /// <inheritdoc />
    public async Task<List<EmailLinkDetailDto>> GetRecordLinksAsync(
        string? entityType, Guid entityId, LinkReadPermissions permissions, CancellationToken ct)
    {
        var type = entityType?.Trim() switch
        {
            { } t when t.Equals(EmailLinkEntityTypes.ActionItem, StringComparison.OrdinalIgnoreCase) => EmailLinkEntityTypes.ActionItem,
            { } t when t.Equals(EmailLinkEntityTypes.Project, StringComparison.OrdinalIgnoreCase) => EmailLinkEntityTypes.Project,
            _ => throw new ArgumentException(EntityTypeMustBeKnown),
        };

        // The record's own read permission and query filters decide (deleted, private workspace,
        // project roles); a record the caller cannot see is answered like one that does not exist.
        bool visible;
        if (type == EmailLinkEntityTypes.ActionItem)
        {
            if (!permissions.ActionItemsView) throw new UnauthorizedAccessException(ActionItemsViewNeeded);
            visible = await _db.ActionItems.AsNoTracking().AnyAsync(a => a.Id == entityId, ct);
        }
        else
        {
            if (!permissions.ProjectsView) throw new UnauthorizedAccessException(ProjectsViewNeeded);
            visible = await _db.Projects.AsNoTracking().AnyAsync(p => p.Id == entityId, ct);
        }
        if (!visible) throw new KeyNotFoundException(RecordNotFound);

        var links = await _db.EmailLinks.AsNoTracking()
            .Where(l => l.EntityType == type && l.EntityId == entityId)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(ct);
        var creatorIds = links.Select(l => l.CreatedByUserId).Distinct().ToList();
        var creators = await _db.Users.AsNoTracking()
            .Where(u => creatorIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FirstName, u.LastName })
            .ToDictionaryAsync(u => u.Id, u => $"{u.FirstName} {u.LastName}".Trim(), ct);

        return links.Select(l => new EmailLinkDetailDto
        {
            Id = l.Id,
            EntityType = l.EntityType,
            EntityId = l.EntityId,
            Subject = l.Subject,
            SenderName = l.SenderName,
            SenderEmail = l.SenderEmail,
            ReceivedAt = l.ReceivedAt,
            BodyText = l.BodyText,
            CreatedByUserId = l.CreatedByUserId,
            CreatedByName = creators.TryGetValue(l.CreatedByUserId, out var name) ? name : string.Empty,
            CreatedAt = l.CreatedAt,
        }).ToList();
    }

    private string BaseUrl => (_settings.FrontendBaseUrl ?? string.Empty).TrimEnd('/');

    private static RecordFileRulesDto FileRules(string entityType) => new()
    {
        AcceptsFiles = DocumentService.AcceptsNewFiles(entityType),
        MaxFiles = DocumentService.MaxFilesPerRecord(entityType),
    };

    /// <summary>An enum value as the API writes it (<c>JsonStringEnumConverter</c>, camelCase).</summary>
    private static string WireName<T>(T value) where T : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
