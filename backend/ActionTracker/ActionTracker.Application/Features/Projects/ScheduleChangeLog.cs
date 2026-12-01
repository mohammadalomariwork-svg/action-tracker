using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Projects;

/// <summary>
/// WO-2026-11 P-4b (AM-6, rule 6): records a change of planned dates made after the
/// project's baseline — the project's own dates, a milestone's or a project action
/// item's — as a tracked <see cref="ProjectScheduleChange"/>, saved with the change itself.
/// Nothing is recorded while the project has no baseline (Draft) or when neither date
/// changes by calendar day. "Changed by" is the request user (null in system context).
/// </summary>
public static class ScheduleChangeLog
{
    public const int ReasonMaxLength = 1000;

    public const string ReasonTooLong = "The reason for the schedule change can be at most 1000 characters.";

    /// <summary>D3: the reason is required when the project's planned end moves later.</summary>
    public const string ReasonRequiredForLaterEnd =
        "Give a reason for the schedule change: the project's planned end moves later than it was.";

    /// <summary>Same calendar day (a null start equals only a null start).</summary>
    public static bool SameDay(DateTime? a, DateTime? b) =>
        a is null ? b is null : b is not null && a.Value.Date == b.Value.Date;

    /// <summary>The reason trimmed, null when blank; 400 when too long.</summary>
    public static string? CleanReason(string? reason)
    {
        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return null;
        if (trimmed.Length > ReasonMaxLength) throw new ProjectRuleViolationException(ReasonTooLong);
        return trimmed;
    }

    /// <summary>Adds the change when the project has a baseline and a date changes; returns whether it did.</summary>
    public static bool Record(
        IAppDbContext db, bool projectHasBaseline, Guid projectId,
        ScheduleChangeRecordType recordType, Guid recordId, string recordCode, string recordName,
        DateTime? oldStart, DateTime oldEnd, DateTime? newStart, DateTime newEnd,
        ScheduleChangeCause cause, string? reason, Guid? workflowRequestId = null)
    {
        if (!projectHasBaseline) return false;
        if (SameDay(oldStart, newStart) && SameDay(oldEnd, newEnd)) return false;

        db.ProjectScheduleChanges.Add(new ProjectScheduleChange
        {
            Id                = Guid.NewGuid(),
            ProjectId         = projectId,
            RecordType        = recordType,
            RecordId          = recordId,
            RecordCode        = Truncate(recordCode, 50),
            RecordName        = Truncate(recordName, 255),
            OldStartDate      = oldStart,
            OldEndDate        = oldEnd,
            NewStartDate      = newStart,
            NewEndDate        = newEnd,
            ChangedByUserId   = db.CurrentUserId,
            ChangedAt         = DateTime.UtcNow,
            Reason            = string.IsNullOrWhiteSpace(reason) ? null : Truncate(reason.Trim(), 2000),
            Cause             = cause,
            WorkflowRequestId = workflowRequestId,
        });
        return true;
    }

    private static string Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) ? string.Empty : value.Length <= max ? value : value[..max];
}
