namespace ActionTracker.Application.Features.OutlookAddin;

/// <summary>The record types an <c>EmailLink</c> points at (WO-2026-13 O-1; the table's check constraint allows exactly these).</summary>
public static class EmailLinkEntityTypes
{
    public const string ActionItem = "ActionItem";
    public const string Project    = "Project";

    /// <summary>The longest e-mail message id accepted (the column's length).</summary>
    public const int InternetMessageIdMaxLength = 500;
}
