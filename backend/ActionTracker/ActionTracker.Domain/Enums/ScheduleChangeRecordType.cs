namespace ActionTracker.Domain.Enums;

/// <summary>The kind of record a schedule change is about (WO-2026-11 P-4b).</summary>
public enum ScheduleChangeRecordType
{
    Project    = 1,
    Milestone  = 2,
    ActionItem = 3,
}
