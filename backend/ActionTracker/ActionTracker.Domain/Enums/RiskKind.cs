using System.ComponentModel;

namespace ActionTracker.Domain.Enums;

/// <summary>
/// What a project risk register row is (WO-2026-12 F-1): a <see cref="Risk"/> that may
/// happen, or an <see cref="Issue"/> that has happened. Rows that existed before F-1 are Risks.
/// </summary>
public enum RiskKind
{
    [Description("Risk")]
    Risk = 0,

    [Description("Issue")]
    Issue = 1
}
