using ActionTracker.Application.Features.Dashboards.DTOs;
using FluentValidation;

namespace ActionTracker.Application.Features.Dashboards.Validators;

/// <summary>
/// WO-2026-15 DB-3: the list is required and at most <see cref="DashboardUserLayoutRules.MaxRequestIds"/> long. Which
/// ids count is the service's decision (only the widgets shown to the caller) — never a 400 that could tell a hidden
/// widget from a made-up id.
/// </summary>
public class DashboardMyLayoutDtoValidator : AbstractValidator<DashboardMyLayoutDto>
{
    public DashboardMyLayoutDtoValidator()
    {
        RuleFor(x => x.WidgetIds)
            .NotNull().WithMessage("Send the widget ids in the order you want.")
            .Must(ids => ids is null || ids.Count <= DashboardUserLayoutRules.MaxRequestIds)
            .WithMessage($"Send at most {DashboardUserLayoutRules.MaxRequestIds} widget ids.");
    }
}
