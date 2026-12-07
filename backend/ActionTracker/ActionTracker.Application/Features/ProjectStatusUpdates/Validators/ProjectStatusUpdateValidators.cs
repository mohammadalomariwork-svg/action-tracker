using ActionTracker.Application.Features.ProjectStatusUpdates.DTOs;
using FluentValidation;

namespace ActionTracker.Application.Features.ProjectStatusUpdates.Validators;

/// <summary>
/// Field rules of a project status update (WO-2026-12 F-2): Done, Next and Blockers at most
/// 4,000 characters each, the headline issue and the ask of the sponsor at most 200 (after
/// trimming), a report date, and text in at least one of the five fields. "Not after today"
/// needs the workspace's time zone and is checked by the service.
/// </summary>
public static class ProjectStatusUpdateFieldRules
{
    public const int TextMaxLength = 4000;
    public const int ShortTextMaxLength = 200;

    public const string EmptyMessage =
        "A status update needs text in at least one of Done, Next, Blockers, Headline issue or Ask of the sponsor.";

    public static bool HasText(string? value) => !string.IsNullOrWhiteSpace(value);

    public static bool AnyText(string? done, string? next, string? blockers, string? headline, string? ask) =>
        HasText(done) || HasText(next) || HasText(blockers) || HasText(headline) || HasText(ask);

    public static bool FitsTrimmed(string? value, int max) => value == null || value.Trim().Length <= max;

    public static string TooLongMessage(string field, int max) => $"{field} must not exceed {max:N0} characters.";

    public static IRuleBuilderOptions<T, string?> MaxTrimmed<T>(this IRuleBuilder<T, string?> rule, int max, string field) =>
        rule.Must(v => FitsTrimmed(v, max)).WithMessage(TooLongMessage(field, max));

    /// <summary>
    /// The same field rules for the service (callers that skip the validator): 400
    /// (<see cref="ActionTracker.Application.Features.Projects.ProjectRuleViolationException"/>) with the reason.
    /// </summary>
    public static void EnsureValid(string? done, string? next, string? blockers, string? headline, string? ask)
    {
        void Max(string? v, int max, string field)
        {
            if (!FitsTrimmed(v, max))
                throw new ActionTracker.Application.Features.Projects.ProjectRuleViolationException(TooLongMessage(field, max));
        }
        Max(done, TextMaxLength, "Done");
        Max(next, TextMaxLength, "Next");
        Max(blockers, TextMaxLength, "Blockers");
        Max(headline, ShortTextMaxLength, "Headline issue");
        Max(ask, ShortTextMaxLength, "Ask of the sponsor");
        if (!AnyText(done, next, blockers, headline, ask))
            throw new ActionTracker.Application.Features.Projects.ProjectRuleViolationException(EmptyMessage);
    }
}

public class CreateProjectStatusUpdateValidator : AbstractValidator<CreateProjectStatusUpdateDto>
{
    public CreateProjectStatusUpdateValidator()
    {
        RuleFor(x => x.ReportDate).NotEmpty().WithMessage("Report date is required.");
        RuleFor(x => x.Done).MaxTrimmed(ProjectStatusUpdateFieldRules.TextMaxLength, "Done");
        RuleFor(x => x.Next).MaxTrimmed(ProjectStatusUpdateFieldRules.TextMaxLength, "Next");
        RuleFor(x => x.Blockers).MaxTrimmed(ProjectStatusUpdateFieldRules.TextMaxLength, "Blockers");
        RuleFor(x => x.HeadlineIssue).MaxTrimmed(ProjectStatusUpdateFieldRules.ShortTextMaxLength, "Headline issue");
        RuleFor(x => x.AskOfSponsor).MaxTrimmed(ProjectStatusUpdateFieldRules.ShortTextMaxLength, "Ask of the sponsor");
        RuleFor(x => x)
            .Must(x => ProjectStatusUpdateFieldRules.AnyText(x.Done, x.Next, x.Blockers, x.HeadlineIssue, x.AskOfSponsor))
            .WithName("Text")
            .WithMessage(ProjectStatusUpdateFieldRules.EmptyMessage);
    }
}

public class EditProjectStatusUpdateValidator : AbstractValidator<EditProjectStatusUpdateDto>
{
    public EditProjectStatusUpdateValidator()
    {
        RuleFor(x => x.ReportDate).NotEmpty().WithMessage("Report date is required.");
        RuleFor(x => x.Done).MaxTrimmed(ProjectStatusUpdateFieldRules.TextMaxLength, "Done");
        RuleFor(x => x.Next).MaxTrimmed(ProjectStatusUpdateFieldRules.TextMaxLength, "Next");
        RuleFor(x => x.Blockers).MaxTrimmed(ProjectStatusUpdateFieldRules.TextMaxLength, "Blockers");
        RuleFor(x => x.HeadlineIssue).MaxTrimmed(ProjectStatusUpdateFieldRules.ShortTextMaxLength, "Headline issue");
        RuleFor(x => x.AskOfSponsor).MaxTrimmed(ProjectStatusUpdateFieldRules.ShortTextMaxLength, "Ask of the sponsor");
        RuleFor(x => x)
            .Must(x => ProjectStatusUpdateFieldRules.AnyText(x.Done, x.Next, x.Blockers, x.HeadlineIssue, x.AskOfSponsor))
            .WithName("Text")
            .WithMessage(ProjectStatusUpdateFieldRules.EmptyMessage);
    }
}
