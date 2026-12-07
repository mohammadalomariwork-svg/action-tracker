using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ProjectRisks;

/// <summary>
/// WO-2026-12 F-1 — the kind of a risk register row as the API reads and writes it: the C# name
/// ("Risk" / "Issue"), as for <c>Status</c> and <c>RiskRating</c>. One parser for the validators,
/// the service and the list filter. A number or any other text is not a kind.
/// </summary>
public static class ProjectRiskKinds
{
    public const string Message = "Kind must be Risk or Issue.";

    /// <summary>The kind named by <paramref name="value"/> (any case, surrounding spaces ignored).</summary>
    public static bool TryParse(string? value, out RiskKind kind)
    {
        kind = RiskKind.Risk;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var name = value.Trim();
        foreach (var k in Enum.GetValues<RiskKind>())
        {
            if (!string.Equals(k.ToString(), name, StringComparison.OrdinalIgnoreCase)) continue;
            kind = k;
            return true;
        }
        return false;
    }

    /// <summary>For a validator: missing (null) is accepted — create = Risk, update = keep.</summary>
    public static bool IsMissingOrKnown(string? value) => value is null || TryParse(value, out _);
}
