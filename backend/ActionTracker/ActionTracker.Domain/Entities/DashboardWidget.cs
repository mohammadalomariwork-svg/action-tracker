namespace ActionTracker.Domain.Entities;

/// <summary>
/// One widget on a dashboard (WO-2026-11 D-1): a key of the widget catalogue with
/// its own title, position, width and settings. Shown to everyone who sees the
/// dashboard unless <see cref="Audience"/> has rows, and only to users who hold the
/// catalogue's required permission for the key. Removing a widget deletes the row
/// (with its audience and workspace rows).
/// </summary>
public class DashboardWidget
{
    public Guid Id { get; set; }

    public Guid DashboardId { get; set; }

    /// <summary>A key of the widget catalogue (e.g. <c>actions.status</c>); never changes.</summary>
    public string WidgetKey { get; set; } = string.Empty;

    /// <summary>Title override (≤ 100); null = the catalogue's title.</summary>
    public string? Title { get; set; }

    /// <summary>1-based position on the dashboard, dense.</summary>
    public int SortOrder { get; set; }

    /// <summary>Grid columns the widget spans, 1 to 3.</summary>
    public int ColSpan { get; set; } = 1;

    /// <summary>Widget settings as a JSON object, validated against the key's settings schema.</summary>
    public string ConfigJson { get; set; } = "{}";

    /// <summary>False = hidden from everyone (the builder's show / hide switch).</summary>
    public bool IsVisible { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByUserId { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedByUserId { get; set; }

    // Navigation
    public Dashboard Dashboard { get; set; } = null!;
    public ICollection<DashboardWidgetAudience> Audience { get; set; } = new List<DashboardWidgetAudience>();
    public ICollection<DashboardWidgetWorkspace> Workspaces { get; set; } = new List<DashboardWidgetWorkspace>();
}
