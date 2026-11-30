namespace ActionTracker.Application.Features.Projects;

/// <summary>
/// A refusal whose message is written for users (WO-2026-11 P-4). The exception
/// middleware puts the message into the response's <c>message</c> in every
/// environment — before P-4, a refusal that reached the middleware showed only
/// "Bad Request" / "Unprocessable Entity" in Production.
/// </summary>
public interface IUserFacingException
{
}

/// <summary>
/// A write refused because of the state of the project or its milestones — 409.
/// Derives from <see cref="InvalidOperationException"/>; the middleware maps this
/// type (and its subtypes) to 409 before its generic 422 case, and controllers
/// that catch <see cref="InvalidOperationException"/> let it pass.
/// </summary>
public class ProjectRuleConflictException : InvalidOperationException, IUserFacingException
{
    public ProjectRuleConflictException(string message) : base(message) { }
}

/// <summary>
/// The project is Pending Approval, Completed or Cancelled: its milestones and
/// action items cannot be added, changed or removed (P-4, rule 3).
/// </summary>
public sealed class ProjectClosedForChangesException : ProjectRuleConflictException
{
    public ProjectClosedForChangesException(string message) : base(message) { }
}

/// <summary>A milestone cannot be deleted while it holds live action items (P-4, D7).</summary>
public sealed class MilestoneHasItemsException : ProjectRuleConflictException
{
    public MilestoneHasItemsException(string message) : base(message) { }
}

/// <summary>
/// A project-rule refusal of the request's values — 400 with the reason
/// (e.g. a milestone of another project). An <see cref="ArgumentException"/>, so
/// controllers that already answer <see cref="ArgumentException"/> keep doing so.
/// </summary>
public class ProjectRuleViolationException : ArgumentException, IUserFacingException
{
    public ProjectRuleViolationException(string message) : base(message) { }
}

/// <summary>
/// Planned dates outside their milestone, or a milestone outside its project
/// (P-4, rule 5 — Q17), or a change that would leave live children outside.
/// </summary>
public sealed class PlannedDatesOutsideException : ProjectRuleViolationException
{
    public PlannedDatesOutsideException(string message) : base(message) { }
}
