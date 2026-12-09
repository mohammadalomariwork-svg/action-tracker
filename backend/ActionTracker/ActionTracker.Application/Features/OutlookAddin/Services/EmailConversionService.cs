using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Documents;
using ActionTracker.Application.Features.Documents.Interfaces;
using ActionTracker.Application.Features.OutlookAddin.DTOs;
using ActionTracker.Application.Features.OutlookAddin.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Application.Features.Projects.Interfaces;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static ActionTracker.Application.Features.OutlookAddin.EmailConversionRules;

namespace ActionTracker.Application.Features.OutlookAddin.Services;

/// <inheritdoc />
public class EmailConversionService : IEmailConversionService
{
    /// <summary>The reason given for a file that failed for a reason other than a rule (details in the log).</summary>
    public const string FileNotSaved = "The file could not be saved. Try adding it on the record's page.";

    /// <summary>The longest document name (the Documents.Name column); a longer file name is cut for the name.</summary>
    public const int DocumentNameMaxLength = 255;

    private readonly IAppDbContext _db;
    private readonly IActionItemService _actionItems;
    private readonly IProjectService _projects;
    private readonly IDocumentService _documents;
    private readonly IWorkCalendarService _calendars;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailConversionService> _logger;

    public EmailConversionService(
        IAppDbContext db,
        IActionItemService actionItems,
        IProjectService projects,
        IDocumentService documents,
        IWorkCalendarService calendars,
        IServiceScopeFactory scopeFactory,
        ILogger<EmailConversionService> logger)
    {
        _db = db;
        _actionItems = actionItems;
        _projects = projects;
        _documents = documents;
        _calendars = calendars;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    public (string? Text, bool Cut) PrepareDescription(string? description, string entityType) =>
        Description(description, DescriptionMaxLength(entityType));

    /// <inheritdoc />
    public async Task<EmailActionItemResultDto> CreateActionItemAsync(
        ActionItemCreateDto item, EmailOrigin email, bool descriptionCut,
        IReadOnlyList<IFormFile> files, DocumentCaller caller, CancellationToken ct)
    {
        // Source (O-2): Email, "<sender>, <received day>", the day the e-mail arrived in the workspace
        // calendar's time zone. A hidden or unknown workspace resolves to the default calendar, so this
        // tells nothing; the service's own checks (where the item may go) run first inside CreateAsync.
        DateTime? receivedDay = email.ReceivedAtUtc is { } at ? await LocalDayAsync(item.WorkspaceId, at, ct) : null;
        item.Source = ActionSource.Email;
        item.SourceReference = SourceReference(email, receivedDay);
        item.SourceDate = receivedDay;

        ActionItemResponseDto created;
        Guid linkId;
        await using (var transaction = await BeginTransactionAsync(ct))
        {
            created = await _actionItems.CreateAsync(item, caller.UserId, ct);
            linkId = AddLink(email, EmailLinkEntityTypes.ActionItem, created.Id, caller.UserId);
            await _db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }

        var attached = await AttachAsync(DocumentEntityTypes.ActionItem, created.Id, files, caller, ct);
        return new EmailActionItemResultDto
        {
            ActionItem = created,
            EmailLinkId = linkId,
            DescriptionCut = descriptionCut,
            EmailTextCut = email.BodyTextCut,
            Files = attached,
        };
    }

    /// <inheritdoc />
    public async Task<EmailProjectResultDto> CreateProjectAsync(
        ProjectCreateDto project, EmailOrigin email, bool descriptionCut,
        IReadOnlyList<IFormFile> files, DocumentCaller caller, CancellationToken ct)
    {
        ProjectResponseDto created;
        Guid linkId;
        await using (var transaction = await BeginTransactionAsync(ct))
        {
            created = await _projects.CreateAsync(project, caller.UserId, ct);
            linkId = AddLink(email, EmailLinkEntityTypes.Project, created.Id, caller.UserId);
            await _db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }

        // POST /api/projects sends these from its controller after the save; the same call, after the commit.
        QueueProjectCreatedNotifications(created.Id, caller.UserId);

        var attached = await AttachAsync(DocumentEntityTypes.Project, created.Id, files, caller, ct);
        return new EmailProjectResultDto
        {
            Project = created,
            EmailLinkId = linkId,
            DescriptionCut = descriptionCut,
            EmailTextCut = email.BodyTextCut,
            Files = attached,
        };
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private Guid AddLink(EmailOrigin email, string entityType, Guid entityId, string userId)
    {
        var link = new EmailLink
        {
            Id = Guid.NewGuid(),
            InternetMessageId = email.InternetMessageId,
            ConversationId = email.ConversationId,
            Subject = email.Subject,
            SenderName = email.SenderName,
            SenderEmail = email.SenderEmail,
            ReceivedAt = email.ReceivedAtUtc,
            BodyText = email.BodyText,
            EntityType = entityType,
            EntityId = entityId,
            CreatedByUserId = userId,
            CreatedAt = DateTime.UtcNow,
        };
        _db.EmailLinks.Add(link);
        return link.Id;
    }

    /// <summary>
    /// Each file through DocumentService, one by one, after the record is saved: attached, or skipped
    /// with DocumentService's reason. A failure that is not a rule is logged without the file's name and
    /// reported with <see cref="FileNotSaved"/>; its unsaved row is dropped so the next file can save.
    /// </summary>
    private async Task<List<ConvertedFileDto>> AttachAsync(
        string entityType, Guid entityId, IReadOnlyList<IFormFile> files, DocumentCaller caller, CancellationToken ct)
    {
        var result = new List<ConvertedFileDto>(files.Count);
        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file.FileName ?? string.Empty);
            var entry = new ConvertedFileDto { FileName = fileName, Size = file.Length };
            try
            {
                var name = fileName.Length > DocumentNameMaxLength ? fileName[..DocumentNameMaxLength] : fileName;
                var document = await _documents.UploadAsync(entityType, entityId, name, file, caller, ct);
                entry.Status = ConvertedFileStatus.Attached;
                entry.DocumentId = document.Id;
            }
            catch (Exception ex) when (IsRefusal(ex))
            {
                entry.Status = ConvertedFileStatus.Skipped;
                entry.Reason = ex.Message;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(
                    "A file sent with an e-mail conversion could not be saved for {EntityType} {EntityId} ({Error}).",
                    entityType, entityId, ex.GetType().Name);
                DropUnsavedDocuments();
                entry.Status = ConvertedFileStatus.Skipped;
                entry.Reason = FileNotSaved;
            }
            result.Add(entry);
        }
        return result;
    }

    /// <summary>The refusals DocumentService gives with a reason meant for the user.</summary>
    private static bool IsRefusal(Exception ex) => ex is ArgumentException
        or UnauthorizedAccessException
        or KeyNotFoundException
        or DocumentLockedException
        or IUserFacingException;

    private void DropUnsavedDocuments()
    {
        if (_db is not DbContext context) return;
        foreach (var entry in context.ChangeTracker.Entries<Document>().Where(e => e.State == EntityState.Added).ToList())
            entry.State = EntityState.Detached;
    }

    /// <summary>The record's description limit, read from the column (Description of ActionItems / Projects).</summary>
    private int DescriptionMaxLength(string entityType)
    {
        var clr = entityType == EmailLinkEntityTypes.Project ? typeof(Project) : typeof(ActionItem);
        var max = (_db as DbContext)?.Model.FindEntityType(clr)?.FindProperty(nameof(ActionItem.Description))?.GetMaxLength();
        return max ?? throw new InvalidOperationException($"The description of {clr.Name} has no length limit in the model.");
    }

    /// <summary>The day <paramref name="utc"/> falls on in the workspace calendar's time zone (UTC without a calendar).</summary>
    private async Task<DateTime> LocalDayAsync(Guid workspaceId, DateTime utc, CancellationToken ct)
    {
        string? timeZoneId = null;
        try
        {
            timeZoneId = (await _calendars.GetForWorkspaceAsync(workspaceId, ct))?.TimeZoneId;
        }
        catch (InvalidOperationException)
        {
            // No calendar is configured: the UTC day, as ActionItemActualDates does.
        }
        return ActionItemActualDates.Today(timeZoneId, utc);
    }

    /// <summary>
    /// A database transaction on a real database (as <c>WorkCalendarService</c> opens one); none on the
    /// tests' InMemory provider, which has none.
    /// </summary>
    private async Task<IDbContextTransaction?> BeginTransactionAsync(CancellationToken ct) =>
        _db is DbContext context
        && context.Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory"
        && context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync(ct)
            : null;

    private void QueueProjectCreatedNotifications(Guid projectId, string userId)
    {
        // Queued in the system context, like every newer background notification (CLAUDE.md, F-2).
        using (ExecutionContext.SuppressFlow())
        {
            _ = Task.Run(async () =>
            {
                using var scope = _scopeFactory.CreateScope();
                var workflow = scope.ServiceProvider.GetRequiredService<IProjectWorkflowService>();
                try { await workflow.SendProjectCreatedNotificationsAsync(projectId, userId); }
                catch (Exception ex) { _logger.LogError(ex, "Error sending project creation notifications"); }
            });
        }
    }
}
