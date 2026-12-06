using System.Text.RegularExpressions;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboards;

/// <summary>
/// Name and text rules for dashboards, widgets and user groups (WO-2026-11 D-1).
/// Pure, shared by the validators, the services and the tests. Names are trimmed,
/// runs of white space become one space, 1–100 characters, no control characters,
/// unique among live rows without regard to case (<see cref="Normalize"/>).
/// </summary>
public static partial class DashboardNameRules
{
    public const int MaxNameLength              = 100;
    public const int MaxTitleLength             = 100;
    public const int MaxDashboardDescription    = 1000;
    public const int MaxGroupDescription        = 500;

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpaceRun();

    public static string Clean(string? raw) =>
        raw is null ? string.Empty : WhiteSpaceRun().Replace(raw.Trim(), " ");

    public static string Normalize(string cleanedName) => cleanedName.ToUpperInvariant();

    /// <summary>The rule <paramref name="raw"/> breaks as a name of a <paramref name="what"/> ("dashboard", "group"), or null.</summary>
    public static string? NameProblem(string? raw, string what)
    {
        var name = Clean(raw);
        if (name.Length == 0) return $"Enter a name for the {what}.";
        if (name.Any(char.IsControl)) return $"The {what} name contains a character that is not allowed.";
        if (name.Length > MaxNameLength) return $"The {what} name can be at most {MaxNameLength} characters.";
        return null;
    }

    public static string CleanNameOrThrow(string? raw, string what)
    {
        var problem = NameProblem(raw, what);
        if (problem is not null) throw new ArgumentException(problem);
        return Clean(raw);
    }

    /// <summary>Trimmed description, null when empty; 400 when longer than <paramref name="max"/>.</summary>
    public static string? CleanDescriptionOrThrow(string? raw, int max, string what)
    {
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        if (text.Length > max) throw new ArgumentException($"The {what} description can be at most {max} characters.");
        return text;
    }

    /// <summary>A widget's title override: cleaned, null when empty (= the catalogue's title); 400 when broken.</summary>
    public static string? CleanTitleOrThrow(string? raw)
    {
        var title = Clean(raw);
        if (title.Length == 0) return null;
        if (title.Any(char.IsControl)) throw new ArgumentException("The widget title contains a character that is not allowed.");
        if (title.Length > MaxTitleLength) throw new ArgumentException($"The widget title can be at most {MaxTitleLength} characters.");
        return title;
    }

    /// <summary>"Copy of X" for <paramref name="n"/> = 1, then "Copy of X (n)" — shortened so it fits 100 characters.</summary>
    public static string CopyName(string sourceName, int n)
    {
        var suffix = n <= 1 ? string.Empty : $" ({n})";
        const string prefix = "Copy of ";
        var room = MaxNameLength - prefix.Length - suffix.Length;
        var core = sourceName.Length <= room ? sourceName : sourceName[..room].TrimEnd();
        return prefix + core + suffix;
    }

    public static string DuplicateDashboardName(string name) =>
        $"A dashboard named \"{name}\" already exists (names are compared without regard to case).";

    public static string DuplicateGroupName(string name) =>
        $"A group named \"{name}\" already exists (names are compared without regard to case).";
}

/// <summary>
/// The person a dashboard is resolved for: their id, role ids (<c>AspNetRoles.Id</c>)
/// and live group ids. Only active users get one (WO-2026-11 D-1).
/// </summary>
public sealed record DashboardViewer(string UserId, IReadOnlySet<string> RoleIds, IReadOnlySet<Guid> GroupIds);

/// <summary>
/// Who a dashboard or widget is for (WO-2026-11 D-1). Pure; the single place the
/// target matching and the assignment ranking live.
/// </summary>
public static class DashboardAudience
{
    /// <summary>The target id of an <see cref="DashboardTargetType.Everyone"/> row: it names nobody in particular.</summary>
    public const string EveryoneId = "*";

    /// <summary>Whether one assignment / audience row names this viewer.</summary>
    public static bool Matches(DashboardTargetType type, string targetId, DashboardViewer viewer) => type switch
    {
        DashboardTargetType.User  => string.Equals(targetId, viewer.UserId, StringComparison.Ordinal),
        DashboardTargetType.Role  => viewer.RoleIds.Contains(targetId),
        DashboardTargetType.Group => Guid.TryParse(targetId, out var groupId) && viewer.GroupIds.Contains(groupId),
        DashboardTargetType.Everyone => true,
        _ => false,
    };

    /// <summary>
    /// Q2 ordering: an assignment to the user ranks first, then a group, then a role.
    /// "Everyone" ranks with a role (WO-2026-11 D-3, decision 2): it is every role at once, so the
    /// system dashboards and the ones made for a role are ordered together by sort order.
    /// </summary>
    public static int Rank(DashboardTargetType type) => type switch
    {
        DashboardTargetType.User  => 1,
        DashboardTargetType.Group => 2,
        DashboardTargetType.Role  => 3,
        DashboardTargetType.Everyone => 3,
        _ => int.MaxValue,
    };

    /// <summary>
    /// A widget's audience: no rows = everyone who sees the dashboard; rows = only
    /// those they match. Rows that all name a deleted role, an inactive user or a
    /// deleted group therefore match nobody.
    /// </summary>
    public static bool WidgetShownTo(IReadOnlyCollection<(DashboardTargetType Type, string TargetId)> audience, DashboardViewer viewer) =>
        audience.Count == 0 || audience.Any(a => Matches(a.Type, a.TargetId, viewer));

    /// <summary>
    /// The stored form of a target id: a group id as a lower-case "D" Guid, <see cref="EveryoneId"/> for
    /// everyone (whatever was sent), other ids trimmed. Null when it cannot be one.
    /// </summary>
    public static string? NormalizeTargetId(DashboardTargetType type, string? raw)
    {
        if (type == DashboardTargetType.Everyone) return EveryoneId;
        var id = raw?.Trim();
        if (string.IsNullOrEmpty(id)) return null;
        if (type == DashboardTargetType.Group)
            return Guid.TryParse(id, out var g) && g != Guid.Empty ? g.ToString() : null;
        return id;
    }
}

/// <summary>Workspace narrowing of a dashboard and a widget (WO-2026-11 D-1, Q3). Pure.</summary>
public static class DashboardScopeRules
{
    /// <summary>
    /// The workspaces a widget is limited to by its links: the dashboard's links
    /// (when it has any) intersected with the widget's (when it has any). Null = no
    /// links at all (the viewer's own scope, unchanged). An empty set = linked, but
    /// the two lists share no workspace: nothing — never "everything".
    /// <para>
    /// <paramref name="chosen"/> (WO-2026-11 D-3) is the workspace the viewer picked on the dashboard:
    /// one more link, so it can only narrow — a workspace outside the links leaves nothing.
    /// </para>
    /// </summary>
    public static HashSet<Guid>? Links(
        IReadOnlyCollection<Guid> dashboardLinks, IReadOnlyCollection<Guid> widgetLinks, Guid? chosen = null)
    {
        HashSet<Guid>? linked = dashboardLinks.Count > 0 ? dashboardLinks.ToHashSet() : null;
        if (widgetLinks.Count > 0)
        {
            if (linked is null) linked = widgetLinks.ToHashSet();
            else linked.IntersectWith(widgetLinks);
        }
        if (chosen is { } workspaceId)
        {
            if (linked is null) linked = new HashSet<Guid> { workspaceId };
            else linked.IntersectWith(new[] { workspaceId });
        }
        return linked;
    }
}

/// <summary>
/// WO-2026-11 D-2: a widget the caller's audience matches but whose required permission
/// they do not hold (403). The message names the permission.
/// </summary>
public sealed class DashboardWidgetForbiddenException : Exception
{
    public DashboardWidgetForbiddenException(string requiredPermission)
        : base($"This widget needs the {requiredPermission} permission.") => RequiredPermission = requiredPermission;

    public string RequiredPermission { get; }
}

/// <summary>
/// WO-2026-11 D-4: a builder save that changes something the caller's DashboardManagement
/// permissions do not cover (403). The message names the permission and what needs it.
/// </summary>
public sealed class DashboardManagementForbiddenException : Exception
{
    public DashboardManagementForbiddenException(string message) : base(message) { }
}

/// <summary>
/// The version of a stored dashboard definition (WO-2026-11 D-4): the time of its last write
/// (<c>UpdatedAt</c>, or <c>CreatedAt</c> before the first one) in ticks. Every write to a
/// dashboard, its widgets, links or assignments stamps <c>UpdatedAt</c>, so the version changes
/// with each of them.
/// </summary>
public static class DashboardVersion
{
    public const string Conflict =
        "This dashboard was changed by someone else after you opened it. Nothing was saved. Reload it to see their changes.";

    public const string Missing = "The dashboard version is missing or not valid. Reload the dashboard and save again.";

    public static DateTime Stamp(DateTime createdAt, DateTime? updatedAt) => updatedAt ?? createdAt;

    public static string Of(DateTime createdAt, DateTime? updatedAt) =>
        Stamp(createdAt, updatedAt).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The stamp a version stands for; null when it is not one.</summary>
    public static DateTime? Parse(string? version) =>
        long.TryParse(version, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var ticks)
        && ticks > 0 && ticks <= DateTime.MaxValue.Ticks
            ? new DateTime(ticks, DateTimeKind.Utc)
            : null;
}

/// <summary>
/// A dashboard or group change the current state forbids (409): a duplicate name,
/// a restore onto a taken name, any change to a system dashboard other than its
/// assignments. The message says why.
/// </summary>
public sealed class DashboardConflictException : Exception
{
    public DashboardConflictException(string message) : base(message) { }

    /// <summary>The 409 for a change to a system dashboard.</summary>
    public static DashboardConflictException SystemLocked(string name, string what) =>
        new($"\"{name}\" is a system dashboard: {what}. Only its assignments can change; clone it to make a version you can edit.");
}

/// <summary>
/// WO-2026-11 D-5: a drill-down request that does not fit the widget (400) — a measure the widget
/// has no period for, an unknown measure, a level the widget does not open. The message says which.
/// </summary>
public sealed class DashboardDrillRequestException : ArgumentException
{
    public DashboardDrillRequestException(string message) : base(message) { }
}
