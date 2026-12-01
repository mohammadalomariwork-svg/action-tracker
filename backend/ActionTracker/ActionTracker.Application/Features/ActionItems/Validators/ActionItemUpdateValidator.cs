using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Tags;
using FluentValidation;

namespace ActionTracker.Application.Features.ActionItems.Validators;

/// <summary>
/// PUT /api/action-items/{id}. The tag rules (WO-2026-11 A-5) and the schedule-change reason (P-4b) — the other
/// fields keep their data annotations and the service's checks.
/// </summary>
public class ActionItemUpdateValidator : AbstractValidator<ActionItemUpdateDto>
{
    public ActionItemUpdateValidator()
    {
        RuleFor(x => x.Tags)
            .Must(tags => TagRules.Problem(tags) is null)
            .WithMessage(x => TagRules.Problem(x.Tags) ?? string.Empty);

        // WO-2026-11 P-4b: the optional reason stored with a schedule change.
        RuleFor(x => x.ScheduleChangeReason)
            .Must(r => r is null || r.Trim().Length <= ScheduleChangeLog.ReasonMaxLength)
            .WithMessage(ScheduleChangeLog.ReasonTooLong);
    }
}
