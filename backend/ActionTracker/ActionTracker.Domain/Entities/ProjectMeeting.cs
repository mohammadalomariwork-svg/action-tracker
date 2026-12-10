using ActionTracker.Domain.Enums;

namespace ActionTracker.Domain.Entities;

/// <summary>
/// A meeting of a project, made from its uploaded minutes (WO-2026-14 MM-2). The minutes file is
/// stored as one <see cref="Document"/> of type <c>ProjectMeeting</c>; the document service's
/// checked answer is kept in <see cref="ExtractionJson"/> and its action items become
/// <see cref="ProjectMeetingAction"/> rows. The AI proposes, a person confirms: nothing here is an
/// action item, an assignment or a notification to anyone but the uploader.
/// <para>
/// Follows the project's visibility (query filter: hidden or deleted project → not found, back with
/// it) plus its own soft delete. <see cref="Status"/> is a concurrency token. A project is required
/// in this version (Q17 leaves room for a later meeting outside a project).
/// </para>
/// </summary>
public class ProjectMeeting
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }

    /// <summary>The upload's title, else the document's title, else the file name.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The title the uploader typed, if any — it wins over the document's own title when the minutes are read.</summary>
    public string? UploadTitle { get; set; }

    public string? MeetingNumber { get; set; }

    /// <summary>The meeting's date in the minutes, else the document's date.</summary>
    public DateOnly? MeetingDate { get; set; }

    public string? MeetingTime { get; set; }
    public string? Location { get; set; }
    public string? Duration { get; set; }
    public DateOnly? NextMeetingDate { get; set; }

    /// <summary>The document's summary as the model wrote it — plain text.</summary>
    public string? Summary { get; set; }

    /// <summary>The answer said the document carries a confidentiality marker (Q3: a notice, nothing blocked).</summary>
    public bool IsConfidentialInDocument { get; set; }

    public ProjectMeetingStatus Status { get; set; } = ProjectMeetingStatus.Processing;

    /// <summary>Why the reading failed, as a kind (the ConverterAPI's failure kinds and the application's own).</summary>
    public string? FailureKind { get; set; }

    /// <summary>The application's own sentence for <see cref="FailureKind"/> — never the service's text.</summary>
    public string? FailureMessage { get; set; }

    /// <summary>SHA-256 of the stored file, lower-case hex (the same file twice on one project is asked about).</summary>
    public string FileSha256 { get; set; } = string.Empty;

    /// <summary>The document service's job id; stored before anything else once the job is started.</summary>
    public string? ConverterJobId { get; set; }

    public int? PagesDone { get; set; }
    public int? PagesTotal { get; set; }

    /// <summary>The service's warning (pages not read, answer cut) and the application's own (lists cut at their caps).</summary>
    public string? Warning { get; set; }

    public string? Model { get; set; }
    public long? InputTokens { get; set; }
    public long? OutputTokens { get; set; }
    public decimal? Cost { get; set; }
    public long? DurationMs { get; set; }

    /// <summary>Which embedded prompts and schema read the file (e.g. <c>committee-sample-2026-12</c>).</summary>
    public string PromptVersion { get; set; } = string.Empty;

    /// <summary>The checked answer (plain text values, lists at their caps) as JSON; null until it is read.</summary>
    public string? ExtractionJson { get; set; }

    public string UploadedByUserId { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadyAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    /// <summary>1 for the upload; one more for each retry. A job of an earlier attempt stops on its own.</summary>
    public int AttemptCount { get; set; } = 1;

    /// <summary>When the current attempt started (upload or retry): the longest wait and the hourly limit count from it.</summary>
    public DateTime AttemptStartedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Set — and saved — just before the file is sent for the current attempt. A re-run of the job
    /// that finds it set without a job id does not send the file again: the attempt fails, Retry is offered.
    /// </summary>
    public DateTime? FileSentAt { get; set; }

    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string? DeletedByUserId { get; set; }

    // Navigation
    public Project Project { get; set; } = null!;
    public ApplicationUser UploadedBy { get; set; } = null!;
    public ICollection<ProjectMeetingAction> Actions { get; set; } = new List<ProjectMeetingAction>();
}
