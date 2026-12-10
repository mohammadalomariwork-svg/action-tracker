using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.Documents.DTOs;
using ActionTracker.Application.Features.Documents.Interfaces;
using ActionTracker.Application.Features.ProjectDecisions;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Application.Features.Documents.Services;

/// <summary>
/// Polymorphic documents (<c>/api/documents</c>, and the KPI-actual evidence
/// routes). Since WO-2026-11 A-4 every list, upload, download and delete first
/// resolves the owning record and checks that the caller can see it — a hidden
/// or unknown parent is 404, also for a download by document id. Checks run in
/// this order: unsupported type (400) → parent hidden (404) → permission (403)
/// → locked (409) → file rules and caps (400).
/// <list type="bullet">
/// <item><b>ActionItem / ActionItemSubItem / ActionItemUpdate</b> — visibility through the
/// query filters (deleted, private workspace; someone else's draft update);
/// <c>ActionItems.View</c> to read, <c>ActionItems.Edit</c> to write (from <see cref="DocumentCaller"/>);
/// locked (409) while the action item is Done / Cancelled (item and sub-item files)
/// and once an update is submitted; a draft update's files only by its author;
/// a file on an item / sub-item can be deleted by its uploader, the item's creator
/// or assignees, the sub-item's assignees, or an Admin; at most 10 files per record.</item>
/// <item><b>Project / Milestone / ProjectRisk</b> — visibility through the query filters,
/// as <c>/api/comments</c>; no permission policy (unchanged). Since 2026-12-08 files on the
/// project itself are read-only: listed and downloaded as before, upload and delete refused
/// (400, <see cref="DocumentEntityTypes.ProjectFilesClosedMessage"/>).</item>
/// <item><b>ProjectStatusUpdate / ProjectDecision</b> (2026-12-08) — visibility through their query
/// filters (deleted, the project's; someone else's draft update is not found, Admin included);
/// <c>Projects.View</c> to read, <c>Projects.Edit</c> plus the right to manage the project to write.
/// A status update's files: added and removed by its author while it is a draft, locked (409) once
/// submitted. A decision's files: added and removed by whoever manages the project while the
/// decision is pending and the project open — the decision's own <c>canManage</c> —, locked (409)
/// once decided or withdrawn and while the project is closed. At most 10 files per record.</item>
/// <item><b>ProjectMeeting</b> (WO-2026-14 MM-2) — the minutes file of a meeting, through the
/// meeting's query filter (removed, the project's); <c>Projects.View</c> to read. It is stored only by
/// the meeting upload: upload and delete here are refused (400,
/// <see cref="DocumentEntityTypes.MeetingFileClosedMessage"/>), nobody may delete it, one per meeting.</item>
/// <item><b>KpiTarget / KpiActual</b> — the record must exist (draft targets included) and be in
/// the caller's strategic read scope (only a Strategy Editor is limited to an
/// org-unit subtree), else 404 on read; writes keep the org-unit check (403).
/// Limits and file types unchanged.</item>
/// </list>
/// </summary>
public class DocumentService : IDocumentService
{
    private readonly IAppDbContext _dbContext;
    private readonly ILogger<DocumentService> _logger;
    private readonly IStrategicScopeService _scopeService;
    private readonly IUserRoleService _roles;
    private readonly IProjectAccessService _access;   // WO-2026-11 P-2

    private const long MaxFileSize = 10 * 1024 * 1024; // 10 MB

    /// <summary>
    /// Per-entity-type upload caps. When an entity type appears here, no more
    /// than the listed number of documents may be attached to a single owning
    /// record. Entity types not listed have no cap.
    /// </summary>
    private static readonly Dictionary<string, int> MaxDocumentsPerEntity =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["KpiTarget"] = 10,
            ["KpiActual"] = 10,
            // WO-2026-11 A-4 (Q13)
            [DocumentEntityTypes.ActionItem]        = 10,
            [DocumentEntityTypes.ActionItemSubItem] = 10,
            [DocumentEntityTypes.ActionItemUpdate]  = 10,
            // 2026-12-08
            [DocumentEntityTypes.ProjectStatusUpdate] = 10,
            [DocumentEntityTypes.ProjectDecision]     = 10,
            // WO-2026-14 MM-2: the one minutes file, stored by the meeting upload only.
            [DocumentEntityTypes.ProjectMeeting]      = 1,
        };

    /// <summary>How the cap message names the new types (the KPI messages keep the type name, as before).</summary>
    private static readonly Dictionary<string, string> CapLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        [DocumentEntityTypes.ActionItem]        = "action item",
        [DocumentEntityTypes.ActionItemSubItem] = "sub-item",
        [DocumentEntityTypes.ActionItemUpdate]  = "action update",
        [DocumentEntityTypes.ProjectStatusUpdate] = "status update",
        [DocumentEntityTypes.ProjectDecision]     = "decision",
    };

    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf",
        "application/msword",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.ms-excel",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "application/vnd.ms-powerpoint",
        "application/vnd.openxmlformats-officedocument.presentationml.presentation",
    };

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
    };

    // ── The upload rules, read by others (WO-2026-13 O-1: the Outlook add-in's context) ──
    // Read-only views of the fields above — never a second copy of them.

    /// <summary>The largest file an upload accepts, in bytes.</summary>
    public static long MaxFileSizeBytes => MaxFileSize;

    /// <summary>The file extensions an upload accepts (with the dot, lower case).</summary>
    public static IReadOnlyList<string> AllowedFileExtensions => AllowedExtensions.ToList();

    /// <summary>The content types an upload accepts.</summary>
    public static IReadOnlyList<string> AllowedFileContentTypes => AllowedContentTypes.ToList();

    /// <summary>How many files one record of <paramref name="entityType"/> may hold; null = no cap.</summary>
    public static int? MaxFilesPerRecord(string entityType) =>
        MaxDocumentsPerEntity.TryGetValue(entityType, out var max) ? max : null;

    /// <summary>
    /// Whether new files can be added to a record of <paramref name="entityType"/> at all — false for
    /// the project itself since 2026-12-08 (<see cref="DocumentEntityTypes.ProjectFilesClosedMessage"/>).
    /// </summary>
    public static bool AcceptsNewFiles(string entityType) =>
        DocumentEntityTypes.Normalize(entityType) is { } type
        && type != DocumentEntityTypes.Project
        && type != DocumentEntityTypes.ProjectMeeting;   // WO-2026-14 MM-2: written by the meeting upload only

    public DocumentService(
        IAppDbContext            dbContext,
        ILogger<DocumentService> logger,
        IStrategicScopeService   scopeService,
        IUserRoleService         roles)
    {
        _dbContext    = dbContext;
        _logger       = logger;
        _scopeService = scopeService;
        _roles        = roles;
        _access       = new ProjectAccessService(dbContext);
    }

    // ── Public API ───────────────────────────────────────────────────────────

    public async Task<List<DocumentResponseDto>> GetByEntityAsync(
        string entityType, Guid entityId, DocumentCaller caller, CancellationToken ct)
    {
        var parent = await ResolveVisibleParentAsync(RequireType(entityType), entityId, caller, ct);
        EnsureCanRead(parent, caller);

        var docs = await _dbContext.Documents
            .Where(d => d.RelatedEntityType == parent.Type && d.RelatedEntityId == entityId)
            .Include(d => d.UploadedBy)
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync(ct);

        var isAdmin = await IsAdminIfNeededAsync(parent, caller, ct);
        return docs.Select(d => ToDto(d, CanDelete(parent, d, caller, isAdmin))).ToList();
    }

    public async Task<DocumentResponseDto> UploadAsync(
        string entityType, Guid entityId, string name,
        IFormFile file, DocumentCaller caller, CancellationToken ct)
    {
        var parent = await ResolveVisibleParentAsync(RequireType(entityType), entityId, caller, ct);
        RefuseProjectFileWrite(parent);                  // 2026-12-08
        EnsureCanWrite(parent, caller);
        await EnsureProjectRoleWriteAsync(parent, ct);   // WO-2026-11 P-2
        EnsureNotLocked(parent);
        await EnsureKpiScopedWriteAsync(parent, caller.UserId, ct);

        if (file.Length == 0)
            throw new ArgumentException("File is empty.");

        if (file.Length > MaxFileSize)
            throw new ArgumentException("File size exceeds the 10 MB limit.");

        var ext = Path.GetExtension(file.FileName);
        if (!AllowedExtensions.Contains(ext))
            throw new ArgumentException($"File type '{ext}' is not allowed. Allowed: PDF, DOC, DOCX, XLS, XLSX, PPT, PPTX.");

        if (!AllowedContentTypes.Contains(file.ContentType))
            throw new ArgumentException($"Content type '{file.ContentType}' is not allowed.");

        if (MaxDocumentsPerEntity.TryGetValue(parent.Type, out var maxCount))
        {
            var existingCount = await _dbContext.Documents
                .CountAsync(d => d.RelatedEntityType == parent.Type && d.RelatedEntityId == entityId, ct);
            if (existingCount >= maxCount)
                throw new ArgumentException(
                    $"Maximum of {maxCount} files per {(CapLabels.TryGetValue(parent.Type, out var label) ? label : parent.Type)} reached. " +
                    "Delete an existing file before uploading another.");
        }

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);

        var doc = new Document
        {
            Id                = Guid.NewGuid(),
            Name              = name.Trim(),
            FileName          = file.FileName,
            ContentType       = file.ContentType,
            FileSize          = file.Length,
            Content           = ms.ToArray(),
            RelatedEntityType = parent.Type,
            RelatedEntityId   = entityId,
            UploadedByUserId  = caller.UserId,
            CreatedAt         = DateTime.UtcNow,
        };

        _dbContext.Documents.Add(doc);
        await _dbContext.SaveChangesAsync(ct);

        // Fetch with uploader name
        var saved = await _dbContext.Documents
            .Include(d => d.UploadedBy)
            .FirstAsync(d => d.Id == doc.Id, ct);

        _logger.LogInformation(
            "Document {DocId} uploaded for {EntityType} {EntityId}",
            doc.Id, parent.Type, entityId);

        var isAdmin = await IsAdminIfNeededAsync(parent, caller, ct);
        return ToDto(saved, CanDelete(parent, saved, caller, isAdmin));
    }

    public async Task<DocumentDownloadDto> DownloadAsync(Guid documentId, DocumentCaller caller, CancellationToken ct)
    {
        var doc = await _dbContext.Documents
            .FirstOrDefaultAsync(d => d.Id == documentId, ct)
            ?? throw new KeyNotFoundException($"Document {documentId} not found.");

        var parent = await ResolveVisibleParentOfDocumentAsync(doc, caller, ct);
        EnsureCanRead(parent, caller);

        return new DocumentDownloadDto
        {
            FileName    = doc.FileName,
            ContentType = doc.ContentType,
            Content     = doc.Content,
        };
    }

    public async Task DeleteAsync(Guid documentId, DocumentCaller caller, CancellationToken ct)
    {
        var doc = await _dbContext.Documents
            .FirstOrDefaultAsync(d => d.Id == documentId, ct)
            ?? throw new KeyNotFoundException($"Document {documentId} not found.");

        var parent = await ResolveVisibleParentOfDocumentAsync(doc, caller, ct);
        RefuseProjectFileWrite(parent);                  // 2026-12-08
        EnsureCanWrite(parent, caller);
        // WO-2026-11 P-2; milestone and risk files: the delete rule below (P-2b, fix 3).
        // Status update and decision files (2026-12-08): the manage right first, as their uploads.
        if (parent.ProjectAccess is null || DocumentEntityTypes.IsProjectRecordType(parent.Type))
            await EnsureProjectRoleWriteAsync(parent, ct);
        EnsureNotLocked(parent);
        await EnsureKpiScopedWriteAsync(parent, caller.UserId, ct);

        if (!CanDelete(parent, doc, caller, await IsAdminIfNeededAsync(parent, caller, ct)))
            throw parent.Type switch
            {
                DocumentEntityTypes.ProjectStatusUpdate =>
                    new UnauthorizedAccessException("Only the author of a draft status update can remove its files."),
                _ when parent.ProjectAccess is not null =>
                    new ProjectAccessDeniedException(ProjectAccessDeniedException.FileDeleteOnly),
                DocumentEntityTypes.ActionItemUpdate =>
                    new UnauthorizedAccessException("Only the author of a draft action update can remove its files."),
                _ => new UnauthorizedAccessException(
                    "Only the person who uploaded this file, the action item's creator or assignees"
                    + (parent.Type == DocumentEntityTypes.ActionItemSubItem ? ", the sub-item's assignees" : string.Empty)
                    + " or an Admin can delete it."),
            };

        _dbContext.Documents.Remove(doc);
        await _dbContext.SaveChangesAsync(ct);

        _logger.LogInformation("Document {DocId} deleted by user {UserId}", documentId, caller.UserId);
    }

    // ── Parent resolution ────────────────────────────────────────────────────

    /// <summary>What the rules need to know about a visible owning record.</summary>
    private sealed record Parent(string Type, Guid Id)
    {
        /// <summary>The action item's status (action-item types).</summary>
        public ActionStatus? ItemStatus { get; init; }

        /// <summary>Item creator, item assignees and (sub-item) sub-item assignees — may delete any file.</summary>
        public IReadOnlyCollection<string> DeleteRightsUserIds { get; init; } = Array.Empty<string>();

        public ActionItemUpdateStatus? UpdateStatus { get; init; }
        public string? UpdateAuthorId { get; init; }

        /// <summary>The org unit of a KPI record (scope check on write).</summary>
        public Guid? KpiOrgUnitId { get; init; }

        /// <summary>
        /// Project, milestone and risk files (WO-2026-11 P-2b): the caller's access to the
        /// owning project, for the delete rule (uploader or manager). Since 2026-12-08 also
        /// status update and decision files (manage right, decision rights, the open-project
        /// rule). Null for other types.
        /// </summary>
        public ProjectAccess? ProjectAccess { get; init; }

        /// <summary>A status update's state and author (2026-12-08).</summary>
        public ProjectStatusUpdateStatus? StatusUpdateStatus { get; init; }
        public string? StatusUpdateAuthorId { get; init; }

        /// <summary>A decision's state (2026-12-08).</summary>
        public ProjectDecisionStatus? DecisionStatus { get; init; }
    }

    private static string RequireType(string? entityType) =>
        DocumentEntityTypes.Normalize(entityType)
        ?? throw new ArgumentException(
            $"Documents are not available for entity type '{entityType}'. Supported types: {string.Join(", ", DocumentEntityTypes.All)}.");

    private Task<Parent> ResolveVisibleParentOfDocumentAsync(Document doc, DocumentCaller caller, CancellationToken ct)
    {
        // A stored type outside the list has no parent to check: not found.
        var type = DocumentEntityTypes.Normalize(doc.RelatedEntityType)
                   ?? throw new KeyNotFoundException($"Document {doc.Id} not found.");
        return ResolveVisibleParentAsync(type, doc.RelatedEntityId, caller, ct, notFound: $"Document {doc.Id} not found.");
    }

    /// <summary>
    /// The owning record when the caller can see it — the same rule as that
    /// record's own pages — else <see cref="KeyNotFoundException"/> (404).
    /// </summary>
    private async Task<Parent> ResolveVisibleParentAsync(
        string type, Guid id, DocumentCaller caller, CancellationToken ct, string? notFound = null)
    {
        Parent? parent = type switch
        {
            DocumentEntityTypes.ActionItem        => await LoadActionItemParentAsync(id, ct),
            DocumentEntityTypes.ActionItemSubItem => await LoadSubItemParentAsync(id, ct),
            DocumentEntityTypes.ActionItemUpdate  => await LoadUpdateParentAsync(id, ct),

            DocumentEntityTypes.Project => await LoadProjectParentAsync(type, id,
                await _dbContext.Projects.Where(p => p.Id == id).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct)),
            DocumentEntityTypes.Milestone => await LoadProjectParentAsync(type, id,
                await _dbContext.Milestones.Where(m => m.Id == id).Select(m => (Guid?)m.ProjectId).FirstOrDefaultAsync(ct)),
            DocumentEntityTypes.ProjectRisk => await LoadProjectParentAsync(type, id,
                await _dbContext.ProjectRisks.Where(r => r.Id == id).Select(r => (Guid?)r.ProjectId).FirstOrDefaultAsync(ct)),

            DocumentEntityTypes.KpiTarget or DocumentEntityTypes.KpiActual => await LoadKpiParentAsync(type, id, ct),

            DocumentEntityTypes.ProjectStatusUpdate => await LoadStatusUpdateParentAsync(id, ct),
            DocumentEntityTypes.ProjectDecision     => await LoadDecisionParentAsync(id, ct),
            DocumentEntityTypes.ProjectMeeting      => await LoadMeetingParentAsync(id, ct),

            _ => null,
        };

        if (parent is not null && DocumentEntityTypes.IsKpiType(type) && !await InKpiReadScopeAsync(parent, caller.UserId, ct))
            parent = null;

        return parent ?? throw new KeyNotFoundException(notFound ?? $"{type} {id} not found.");
    }

    /// <summary>
    /// A project, milestone or risk found through its query filter (null = hidden), with
    /// the caller's access to the project (P-2b). A record whose project is hidden is hidden.
    /// </summary>
    private async Task<Parent?> LoadProjectParentAsync(string type, Guid id, Guid? projectId)
    {
        if (projectId is null) return null;
        var access = await _access.GetAsync(projectId.Value);
        return access is null ? null : new Parent(type, id) { ProjectAccess = access };
    }

    /// <summary>
    /// 2026-12-08: through the status-update query filter — deleted drafts, the project's own
    /// visibility, and someone else's draft (not found, Admin included).
    /// </summary>
    private async Task<Parent?> LoadStatusUpdateParentAsync(Guid id, CancellationToken ct)
    {
        var row = await _dbContext.ProjectStatusUpdates
            .Where(u => u.Id == id)
            .Select(u => new { u.ProjectId, u.Status, u.AuthorUserId })
            .FirstOrDefaultAsync(ct);
        if (row is null) return null;
        var access = await _access.GetAsync(row.ProjectId);
        return access is null ? null : new Parent(DocumentEntityTypes.ProjectStatusUpdate, id)
        {
            ProjectAccess = access, StatusUpdateStatus = row.Status, StatusUpdateAuthorId = row.AuthorUserId,
        };
    }

    /// <summary>2026-12-08: through the decision query filter — deleted decisions and the project's own visibility.</summary>
    private async Task<Parent?> LoadDecisionParentAsync(Guid id, CancellationToken ct)
    {
        var row = await _dbContext.ProjectDecisions
            .Where(d => d.Id == id)
            .Select(d => new { d.ProjectId, d.Status })
            .FirstOrDefaultAsync(ct);
        if (row is null) return null;
        var access = await _access.GetAsync(row.ProjectId);
        return access is null ? null : new Parent(DocumentEntityTypes.ProjectDecision, id)
        {
            ProjectAccess = access, DecisionStatus = row.Status,
        };
    }

    /// <summary>WO-2026-14 MM-2: through the meeting query filter — deleted meetings and the project's own visibility.</summary>
    private async Task<Parent?> LoadMeetingParentAsync(Guid id, CancellationToken ct)
    {
        var projectId = await _dbContext.ProjectMeetings
            .Where(m => m.Id == id)
            .Select(m => (Guid?)m.ProjectId)
            .FirstOrDefaultAsync(ct);
        if (projectId is null) return null;
        var access = await _access.GetAsync(projectId.Value);
        return access is null ? null : new Parent(DocumentEntityTypes.ProjectMeeting, id) { ProjectAccess = access };
    }

    /// <summary>Through the action-item query filter (deleted, private workspace).</summary>
    private async Task<Parent?> LoadActionItemParentAsync(Guid id, CancellationToken ct)
    {
        var row = await _dbContext.ActionItems
            .Where(a => a.Id == id)
            .Select(a => new { a.Status, a.CreatedByUserId, Assignees = a.Assignees.Select(x => x.UserId).ToList() })
            .FirstOrDefaultAsync(ct);
        if (row is null) return null;

        var rights = row.Assignees;
        if (row.CreatedByUserId is not null) rights.Add(row.CreatedByUserId);
        return new Parent(DocumentEntityTypes.ActionItem, id) { ItemStatus = row.Status, DeleteRightsUserIds = rights };
    }

    /// <summary>Through the sub-item query filter (sub-item or parent deleted, private workspace).</summary>
    private async Task<Parent?> LoadSubItemParentAsync(Guid id, CancellationToken ct)
    {
        var row = await _dbContext.ActionItemSubItems
            .Where(s => s.Id == id)
            .Select(s => new
            {
                s.ActionItem.Status,
                s.ActionItem.CreatedByUserId,
                ParentAssignees = s.ActionItem.Assignees.Select(a => a.UserId).ToList(),
                SubAssignees    = s.Assignees.Select(a => a.UserId).ToList(),
            })
            .FirstOrDefaultAsync(ct);
        if (row is null) return null;

        var rights = row.ParentAssignees.Concat(row.SubAssignees).ToList();
        if (row.CreatedByUserId is not null) rights.Add(row.CreatedByUserId);
        return new Parent(DocumentEntityTypes.ActionItemSubItem, id) { ItemStatus = row.Status, DeleteRightsUserIds = rights };
    }

    /// <summary>Through the update query filter: someone else's draft is not found, Admin included.</summary>
    private async Task<Parent?> LoadUpdateParentAsync(Guid id, CancellationToken ct)
    {
        var row = await _dbContext.ActionItemUpdates
            .Where(u => u.Id == id)
            .Select(u => new { u.Status, u.AuthorUserId })
            .FirstOrDefaultAsync(ct);
        return row is null ? null
            : new Parent(DocumentEntityTypes.ActionItemUpdate, id) { UpdateStatus = row.Status, UpdateAuthorId = row.AuthorUserId };
    }

    /// <summary>
    /// WO-2026-11 P-2: the project-role ceiling on uploads and deletes. Callers who
    /// see the record at workspace level keep today's rights; through a project
    /// role, project / milestone / risk files need a project manager, action-item,
    /// sub-item and update files need the right to work on the item.
    /// </summary>
    private async Task EnsureProjectRoleWriteAsync(Parent parent, CancellationToken ct)
    {
        switch (parent.Type)
        {
            case DocumentEntityTypes.ActionItem:
                await _access.EnsureCanWorkOnItemAsync(parent.Id);
                break;
            case DocumentEntityTypes.ActionItemSubItem:
            {
                var itemId = await _dbContext.ActionItemSubItems.Where(s => s.Id == parent.Id)
                    .Select(s => s.ActionItemId).FirstAsync(ct);
                await _access.EnsureCanWorkOnItemAsync(itemId, parent.Id);
                break;
            }
            case DocumentEntityTypes.ActionItemUpdate:
            {
                var target = await _dbContext.ActionItemUpdates.Where(u => u.Id == parent.Id)
                    .Select(u => new { u.ActionItemId, u.SubItemId }).FirstAsync(ct);
                await _access.EnsureCanWorkOnItemAsync(target.ActionItemId, target.SubItemId);
                break;
            }
            case DocumentEntityTypes.Project:
                await _access.EnsureCanManageAsync(parent.Id);
                break;
            case DocumentEntityTypes.Milestone:
                await _access.EnsureCanManageAsync(await _dbContext.Milestones.Where(m => m.Id == parent.Id)
                    .Select(m => m.ProjectId).FirstAsync(ct));
                break;
            case DocumentEntityTypes.ProjectRisk:
                await _access.EnsureCanManageAsync(await _dbContext.ProjectRisks.Where(r => r.Id == parent.Id)
                    .Select(r => r.ProjectId).FirstAsync(ct));
                break;
            // 2026-12-08: the routes' own rule — whoever manages the project (an author who no longer does: 403).
            case DocumentEntityTypes.ProjectStatusUpdate:
            case DocumentEntityTypes.ProjectDecision:
                await _access.EnsureCanManageAsync(parent.ProjectAccess!.ProjectId);
                break;
        }
    }

    /// <summary>
    /// KPI records: drafts (CR-001-G) count as existing, so the query filters
    /// are bypassed and the deletion flags checked explicitly.
    /// </summary>
    private async Task<Parent?> LoadKpiParentAsync(string type, Guid id, CancellationToken ct)
    {
        Guid? orgUnitId = type == DocumentEntityTypes.KpiTarget
            ? await _dbContext.KpiTargets.IgnoreQueryFilters()
                .Where(t => t.Id == id && !t.Kpi!.IsDeleted && !t.Kpi.StrategicObjective!.IsDeleted)
                .Select(t => (Guid?)t.Kpi!.StrategicObjective!.OrgUnitId)
                .FirstOrDefaultAsync(ct)
            : await _dbContext.KpiActuals.IgnoreQueryFilters()
                .Where(a => a.Id == id && !a.IsDeleted && !a.KpiTarget!.Kpi!.IsDeleted
                            && !a.KpiTarget.Kpi.StrategicObjective!.IsDeleted)
                .Select(a => (Guid?)a.KpiTarget!.Kpi!.StrategicObjective!.OrgUnitId)
                .FirstOrDefaultAsync(ct);
        return orgUnitId is null ? null : new Parent(type, id) { KpiOrgUnitId = orgUnitId };
    }

    /// <summary>The KPI pages' own read rule: only a Strategy Editor is limited (to an org-unit subtree).</summary>
    private async Task<bool> InKpiReadScopeAsync(Parent parent, string userId, CancellationToken ct)
    {
        if (parent.KpiOrgUnitId is null) return true;
        var visible = await _scopeService.GetVisibleOrgUnitIdsAsync(userId, ct);
        return visible is null || visible.Contains(parent.KpiOrgUnitId.Value);
    }

    // ── Rules ────────────────────────────────────────────────────────────────

    private static void EnsureCanRead(Parent parent, DocumentCaller caller)
    {
        if (DocumentEntityTypes.IsActionItemType(parent.Type) && !caller.CanViewActionItems)
            throw new UnauthorizedAccessException("You need the ActionItems.View permission to see these files.");
        if (DocumentEntityTypes.IsProjectRecordType(parent.Type) && !caller.CanViewProjects)
            throw new UnauthorizedAccessException("You need the Projects.View permission to see these files.");
    }

    private static void EnsureCanWrite(Parent parent, DocumentCaller caller)
    {
        if (DocumentEntityTypes.IsActionItemType(parent.Type) && !caller.CanEditActionItems)
            throw new UnauthorizedAccessException("You need the ActionItems.Edit permission to add or remove these files.");
        if (DocumentEntityTypes.IsProjectRecordType(parent.Type) && !caller.CanEditProjects)
            throw new UnauthorizedAccessException("You need the Projects.Edit permission to add or remove these files.");
    }

    /// <summary>
    /// 2026-12-08: files on the project itself are read-only for everyone — the type is closed
    /// for writes (400, as the action-item comments of A-3), checked right after visibility.
    /// </summary>
    private static void RefuseProjectFileWrite(Parent parent)
    {
        if (!AcceptsNewFiles(parent.Type))
            throw new ArgumentException(parent.Type == DocumentEntityTypes.ProjectMeeting
                ? DocumentEntityTypes.MeetingFileClosedMessage      // WO-2026-14 MM-2
                : DocumentEntityTypes.ProjectFilesClosedMessage);
    }

    /// <summary>The 409 rules (WO-2026-11 A-4, D1 and Q11).</summary>
    private static void EnsureNotLocked(Parent parent)
    {
        var lockReason = LockReason(parent);
        if (lockReason is not null) throw new DocumentLockedException(lockReason);
    }

    public static bool ItemStatusLocksFiles(ActionStatus status) =>
        status is ActionStatus.Done or ActionStatus.Cancelled;

    private static string? LockReason(Parent parent) => parent.Type switch
    {
        DocumentEntityTypes.ActionItem when parent.ItemStatus is { } s && ItemStatusLocksFiles(s) =>
            $"Files cannot be added to or removed from an action item that is {Label(s)}. Add them to an action update instead.",
        DocumentEntityTypes.ActionItemSubItem when parent.ItemStatus is { } s && ItemStatusLocksFiles(s) =>
            $"Files on sub-items cannot be added or removed while the action item is {Label(s)}.",
        DocumentEntityTypes.ActionItemUpdate when parent.UpdateStatus == ActionItemUpdateStatus.Submitted =>
            "This action update has been submitted. Its files cannot be changed.",
        // 2026-12-08: the records' own locks — a submitted update and a decided / withdrawn
        // decision are read-only for every role; a decision's files also follow the open-project rule.
        DocumentEntityTypes.ProjectStatusUpdate when parent.StatusUpdateStatus == ProjectStatusUpdateStatus.Submitted =>
            StatusUpdateSubmittedFilesMessage,
        DocumentEntityTypes.ProjectDecision when parent.DecisionStatus == ProjectDecisionStatus.Decided =>
            DecisionDecidedFilesMessage,
        DocumentEntityTypes.ProjectDecision when parent.DecisionStatus == ProjectDecisionStatus.Withdrawn =>
            DecisionWithdrawnFilesMessage,
        DocumentEntityTypes.ProjectDecision when parent.ProjectAccess is { } access
                                                 && !ProjectDecisionRules.IsOpenForChanges(access.Status) =>
            DecisionFilesClosedMessage(access.Status),
        _ => null,
    };

    public const string StatusUpdateSubmittedFilesMessage = "This status update has been submitted. Its files cannot be changed.";
    public const string DecisionDecidedFilesMessage = "This decision has been decided. Its files cannot be changed.";
    public const string DecisionWithdrawnFilesMessage = "This decision has been withdrawn. Its files cannot be changed.";

    /// <summary>The decisions' closed-project reasons (<see cref="ProjectDecisionRules.ClosedReason"/>), worded for files.</summary>
    public static string DecisionFilesClosedMessage(ProjectStatus status) => status switch
    {
        ProjectStatus.PendingApproval => "This project is waiting for approval: files of its decisions cannot be added or removed until the request is approved or rejected.",
        ProjectStatus.Completed       => "This project is completed: files of its decisions cannot be added or removed.",
        _                             => "This project is cancelled: files of its decisions cannot be added or removed.",
    };

    private static string Label(ActionStatus status) => status == ActionStatus.Done ? "Done" : "Cancelled";

    private async Task EnsureKpiScopedWriteAsync(Parent parent, string userId, CancellationToken ct)
    {
        // Unchanged KPI evidence rule: a Strategy Editor writes only inside their org units (403).
        if (DocumentEntityTypes.IsKpiType(parent.Type) && parent.KpiOrgUnitId is { } orgUnitId)
            await _scopeService.EnsureCanWriteAsync(userId, orgUnitId, ct);
    }

    /// <summary>Admin is looked up only where it matters (item and sub-item files).</summary>
    private async Task<bool> IsAdminIfNeededAsync(Parent parent, DocumentCaller caller, CancellationToken ct) =>
        parent.Type is DocumentEntityTypes.ActionItem or DocumentEntityTypes.ActionItemSubItem
        && caller.CanEditActionItems
        && await _roles.IsInRoleAsync(caller.UserId, AppRoles.Admin, ct);

    /// <summary>
    /// Whether the caller may delete <paramref name="doc"/> (D4). Locks and the
    /// Edit permission are part of it, so the UI can show the button exactly when
    /// the delete would succeed. KPI types: the org-unit write scope is not
    /// evaluated here (the delete still enforces it with 403, as before).
    /// </summary>
    private static bool CanDelete(Parent parent, Document doc, DocumentCaller caller, bool isAdmin)
    {
        if (DocumentEntityTypes.IsActionItemType(parent.Type) && !caller.CanEditActionItems) return false;
        if (DocumentEntityTypes.IsProjectRecordType(parent.Type) && !caller.CanEditProjects) return false;
        if (LockReason(parent) is not null) return false;

        return parent.Type switch
        {
            // 2026-12-08: read-only. WO-2026-14 MM-2: a meeting's minutes file too.
            DocumentEntityTypes.Project or DocumentEntityTypes.ProjectMeeting => false,
            // 2026-12-08: the author of a draft who still manages the project (the update's own canEdit).
            DocumentEntityTypes.ProjectStatusUpdate =>
                parent.ProjectAccess is { CanManage: true }
                && string.Equals(parent.StatusUpdateAuthorId, caller.UserId, StringComparison.Ordinal),
            // 2026-12-08: the decision's canManage (manages, pending, project open — the locks above).
            DocumentEntityTypes.ProjectDecision =>
                parent.ProjectAccess is { } decisionAccess
                && ProjectDecisionRules.RightsOf(decisionAccess, decides: false, parent.DecisionStatus!.Value, isDeleted: false).CanManage,
            DocumentEntityTypes.ActionItem or DocumentEntityTypes.ActionItemSubItem =>
                isAdmin
                || string.Equals(doc.UploadedByUserId, caller.UserId, StringComparison.Ordinal)
                || parent.DeleteRightsUserIds.Contains(caller.UserId, StringComparer.Ordinal),
            DocumentEntityTypes.ActionItemUpdate =>
                string.Equals(parent.UpdateAuthorId, caller.UserId, StringComparison.Ordinal),
            // P-2b (fix 3, B6): whoever manages the project, or the uploader — through a
            // project role only the uploader must also be a manager (P-2 ceiling).
            DocumentEntityTypes.Milestone or DocumentEntityTypes.ProjectRisk =>
                parent.ProjectAccess is { } access
                && (access.CanManage
                    || (access.WorkspaceLevel && string.Equals(doc.UploadedByUserId, caller.UserId, StringComparison.OrdinalIgnoreCase))),
            _ => true,
        };
    }

    private static DocumentResponseDto ToDto(Document d, bool canDelete) => new()
    {
        Id                = d.Id,
        Name              = d.Name,
        FileName          = d.FileName,
        ContentType       = d.ContentType,
        FileSize          = d.FileSize,
        RelatedEntityType = d.RelatedEntityType,
        RelatedEntityId   = d.RelatedEntityId,
        UploadedByUserId  = d.UploadedByUserId,
        UploadedByName    = d.UploadedBy is null ? string.Empty : (d.UploadedBy.FirstName + " " + d.UploadedBy.LastName).Trim(),
        CreatedAt         = d.CreatedAt,
        CanDelete         = canDelete,
    };
}
