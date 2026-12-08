using System.ComponentModel;

namespace ActionTracker.Domain.Enums;

/// <summary>
/// Where an action item came from (WO-2026-12 F-5): typed in by hand, agreed in a meeting
/// (minutes), asked for in an e-mail, or raised for a project milestone. Items that existed
/// before F-5 are <see cref="Manual"/>.
/// </summary>
public enum ActionSource
{
    [Description("Manual")]
    Manual = 0,

    [Description("Meeting")]
    Meeting = 1,

    [Description("E-mail")]
    Email = 2,

    [Description("Project milestone")]
    ProjectMilestone = 3
}
