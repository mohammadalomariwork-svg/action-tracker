using ActionTracker.Application.Features.ProjectDecisions.DTOs;
using FluentValidation;

namespace ActionTracker.Application.Features.ProjectDecisions.Validators;

/// <summary>
/// The field rules of <see cref="ProjectDecisionFieldRules"/> at the route (400 before the
/// service). The service applies them again for callers that skip the validator.
/// </summary>
internal static class ProjectDecisionValidation
{
    public static IRuleBuilderOptions<T, string?> MaxTrimmed<T>(this IRuleBuilder<T, string?> rule, int max, string field) =>
        rule.Must(v => ProjectDecisionFieldRules.FitsTrimmed(v, max))
            .WithMessage(ProjectDecisionFieldRules.TooLongMessage(field, max));
}

public class CreateProjectDecisionValidator : AbstractValidator<CreateProjectDecisionDto>
{
    public CreateProjectDecisionValidator()
    {
        RuleFor(x => x.Title).Must(ProjectDecisionFieldRules.HasText).WithMessage(ProjectDecisionFieldRules.TitleRequired);
        RuleFor(x => x.Title).Must(v => ProjectDecisionFieldRules.FitsTrimmed(v, ProjectDecisionFieldRules.TitleMaxLength))
            .WithMessage(ProjectDecisionFieldRules.TooLongMessage("Title", ProjectDecisionFieldRules.TitleMaxLength));
        RuleFor(x => x.Description).MaxTrimmed(ProjectDecisionFieldRules.TextMaxLength, "Description");
        RuleFor(x => x.ImpactIfLate).MaxTrimmed(ProjectDecisionFieldRules.ImpactMaxLength, "Impact if late");
        RuleFor(x => x.DecisionOwnerUserId).Must(ProjectDecisionFieldRules.HasText).WithMessage(ProjectDecisionFieldRules.OwnerRequired);
    }
}

public class UpdateProjectDecisionValidator : AbstractValidator<UpdateProjectDecisionDto>
{
    public UpdateProjectDecisionValidator()
    {
        RuleFor(x => x.Title).Must(ProjectDecisionFieldRules.HasText).WithMessage(ProjectDecisionFieldRules.TitleRequired);
        RuleFor(x => x.Title).Must(v => ProjectDecisionFieldRules.FitsTrimmed(v, ProjectDecisionFieldRules.TitleMaxLength))
            .WithMessage(ProjectDecisionFieldRules.TooLongMessage("Title", ProjectDecisionFieldRules.TitleMaxLength));
        RuleFor(x => x.Description).MaxTrimmed(ProjectDecisionFieldRules.TextMaxLength, "Description");
        RuleFor(x => x.ImpactIfLate).MaxTrimmed(ProjectDecisionFieldRules.ImpactMaxLength, "Impact if late");
        RuleFor(x => x.DecisionOwnerUserId).Must(ProjectDecisionFieldRules.HasText).WithMessage(ProjectDecisionFieldRules.OwnerRequired);
    }
}

public class DecideProjectDecisionValidator : AbstractValidator<DecideProjectDecisionDto>
{
    public DecideProjectDecisionValidator()
    {
        RuleFor(x => x.DecisionText).Must(ProjectDecisionFieldRules.HasText).WithMessage(ProjectDecisionFieldRules.DecisionTextRequired);
        RuleFor(x => x.DecisionText).Must(v => ProjectDecisionFieldRules.FitsTrimmed(v, ProjectDecisionFieldRules.TextMaxLength))
            .WithMessage(ProjectDecisionFieldRules.TooLongMessage("Decision", ProjectDecisionFieldRules.TextMaxLength));
    }
}
