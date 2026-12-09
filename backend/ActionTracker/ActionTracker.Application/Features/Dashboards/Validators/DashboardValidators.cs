using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Services;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Enums;
using FluentValidation;

namespace ActionTracker.Application.Features.Dashboards.Validators;

// WO-2026-11 D-1. The services apply every rule again (and the ones that need the
// database); these give the client field-level 400s first.

public class CreateDashboardDtoValidator : AbstractValidator<CreateDashboardDto>
{
    public CreateDashboardDtoValidator()
    {
        RuleFor(x => x.Name).Custom((name, ctx) =>
        {
            var problem = DashboardNameRules.NameProblem(name, "dashboard");
            if (problem is not null) ctx.AddFailure(nameof(CreateDashboardDto.Name), problem);
        });
        RuleFor(x => x.Description).MaximumLength(DashboardNameRules.MaxDashboardDescription);
    }
}

public class UpdateDashboardDtoValidator : AbstractValidator<UpdateDashboardDto>
{
    public UpdateDashboardDtoValidator()
    {
        RuleFor(x => x.Name).Custom((name, ctx) =>
        {
            var problem = DashboardNameRules.NameProblem(name, "dashboard");
            if (problem is not null) ctx.AddFailure(nameof(UpdateDashboardDto.Name), problem);
        });
        RuleFor(x => x.Description).MaximumLength(DashboardNameRules.MaxDashboardDescription);
    }
}

public class CloneDashboardDtoValidator : AbstractValidator<CloneDashboardDto>
{
    public CloneDashboardDtoValidator()
    {
        RuleFor(x => x.Name).Custom((name, ctx) =>
        {
            if (string.IsNullOrWhiteSpace(name)) return;   // "Copy of …"
            var problem = DashboardNameRules.NameProblem(name, "dashboard");
            if (problem is not null) ctx.AddFailure(nameof(CloneDashboardDto.Name), problem);
        });
    }
}

public class AddDashboardWidgetDtoValidator : AbstractValidator<AddDashboardWidgetDto>
{
    public AddDashboardWidgetDtoValidator()
    {
        RuleFor(x => x.WidgetKey).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ColSpan!.Value)
            .InclusiveBetween(WidgetCatalog.MinColSpan, WidgetCatalog.MaxColSpan)
            .When(x => x.ColSpan.HasValue)
            .OverridePropertyName(nameof(AddDashboardWidgetDto.ColSpan));
        RuleFor(x => x.Title).MaximumLength(DashboardNameRules.MaxTitleLength);
    }
}

public class UpdateDashboardWidgetDtoValidator : AbstractValidator<UpdateDashboardWidgetDto>
{
    public UpdateDashboardWidgetDtoValidator()
    {
        RuleFor(x => x.ColSpan).InclusiveBetween(WidgetCatalog.MinColSpan, WidgetCatalog.MaxColSpan);
        RuleFor(x => x.Title).MaximumLength(DashboardNameRules.MaxTitleLength);
    }
}

public class ReorderDashboardWidgetsDtoValidator : AbstractValidator<ReorderDashboardWidgetsDto>
{
    public ReorderDashboardWidgetsDtoValidator()
    {
        RuleFor(x => x.WidgetIds)
            .NotNull()
            .Must(ids => ids is null || ids.Distinct().Count() == ids.Count)
            .WithMessage("Each widget can appear only once in the new order.");
        RuleForEach(x => x.WidgetIds).NotEqual(Guid.Empty).WithMessage("The new order contains an empty id.");
    }
}

public class DashboardTargetsDtoValidator : AbstractValidator<DashboardTargetsDto>
{
    public DashboardTargetsDtoValidator()
    {
        RuleFor(x => x.Targets)
            .NotNull()
            .Must(t => t is null || t.Count <= DashboardAdminService.MaxTargets)
            .WithMessage($"At most {DashboardAdminService.MaxTargets} roles, users and groups can be chosen.");
        RuleForEach(x => x.Targets).ChildRules(t =>
        {
            t.RuleFor(x => x.TargetType).IsInEnum().WithMessage("A target must be a role, a user, a group or everyone.");
            t.RuleFor(x => x.TargetId).NotEmpty().When(x => x.TargetType != DashboardTargetType.Everyone);   // everyone has no id
            t.RuleFor(x => x.TargetId).MaximumLength(450);
        });
    }
}

public class DashboardWorkspacesDtoValidator : AbstractValidator<DashboardWorkspacesDto>
{
    public DashboardWorkspacesDtoValidator()
    {
        RuleFor(x => x.WorkspaceIds)
            .NotNull()
            .Must(ids => ids is null || ids.Count <= DashboardAdminService.MaxWorkspaceLinks)
            .WithMessage($"At most {DashboardAdminService.MaxWorkspaceLinks} workspaces can be linked.");
        RuleForEach(x => x.WorkspaceIds).NotEqual(Guid.Empty).WithMessage("The workspace list contains an empty id.");
    }
}

// WO-2026-11 D-4: the builder's save and preview. The service checks every rule again with the
// widget's number in the message; these give field-level 400s for malformed bodies.

public class DashboardDefinitionWidgetDtoValidator : AbstractValidator<DashboardDefinitionWidgetDto>
{
    public DashboardDefinitionWidgetDtoValidator()
    {
        RuleFor(x => x.WidgetKey).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ColSpan).InclusiveBetween(WidgetCatalog.MinColSpan, WidgetCatalog.MaxColSpan);
        RuleFor(x => x.Title).MaximumLength(DashboardNameRules.MaxTitleLength);
        RuleFor(x => x.WorkspaceIds)
            .Must(ids => ids is null || ids.Count <= DashboardAdminService.MaxWorkspaceLinks)
            .WithMessage($"At most {DashboardAdminService.MaxWorkspaceLinks} workspaces can be linked.");
        RuleForEach(x => x.WorkspaceIds).NotEqual(Guid.Empty).WithMessage("The workspace list contains an empty id.");
        RuleFor(x => x.Audience)
            .Must(t => t is null || t.Count <= DashboardAdminService.MaxTargets)
            .WithMessage($"At most {DashboardAdminService.MaxTargets} roles, users and groups can be chosen.");
        RuleForEach(x => x.Audience).ChildRules(TargetRules);
    }

    internal static void TargetRules(InlineValidator<DashboardTargetInputDto> t)
    {
        t.RuleFor(x => x.TargetType).IsInEnum().WithMessage("A target must be a role, a user, a group or everyone.");
        t.RuleFor(x => x.TargetId).NotEmpty().When(x => x.TargetType != DashboardTargetType.Everyone);
        t.RuleFor(x => x.TargetId).MaximumLength(450);
    }
}

public class SaveDashboardDefinitionDtoValidator : AbstractValidator<SaveDashboardDefinitionDto>
{
    public SaveDashboardDefinitionDtoValidator()
    {
        RuleFor(x => x.Version).NotEmpty().WithMessage(DashboardVersion.Missing);
        RuleFor(x => x.Name).Custom((name, ctx) =>
        {
            var problem = DashboardNameRules.NameProblem(name, "dashboard");
            if (problem is not null) ctx.AddFailure(nameof(SaveDashboardDefinitionDto.Name), problem);
        });
        RuleFor(x => x.Description).MaximumLength(DashboardNameRules.MaxDashboardDescription);
        RuleFor(x => x.WorkspaceIds)
            .NotNull()
            .Must(ids => ids is null || ids.Count <= DashboardAdminService.MaxWorkspaceLinks)
            .WithMessage($"At most {DashboardAdminService.MaxWorkspaceLinks} workspaces can be linked.");
        RuleForEach(x => x.WorkspaceIds).NotEqual(Guid.Empty).WithMessage("The workspace list contains an empty id.");
        RuleFor(x => x.Assignments)
            .NotNull()
            .Must(t => t is null || t.Count <= DashboardAdminService.MaxTargets)
            .WithMessage($"At most {DashboardAdminService.MaxTargets} roles, users and groups can be chosen.");
        RuleForEach(x => x.Assignments).ChildRules(DashboardDefinitionWidgetDtoValidator.TargetRules);
        RuleFor(x => x.Widgets)
            .NotNull()
            .Must(w => w is null || w.Count <= DashboardAdminService.MaxWidgets)
            .WithMessage($"A dashboard can hold at most {DashboardAdminService.MaxWidgets} widgets.");
        RuleForEach(x => x.Widgets).SetValidator(new DashboardDefinitionWidgetDtoValidator());

        // WO-2026-12 F-8: the context settings (null = keep).
        When(x => x.Context is not null, () =>
        {
            RuleFor(x => x.Context!.FilterBar).NotNull().OverridePropertyName("Context.FilterBar");
            RuleFor(x => x.Context!.DrillTargets).NotNull().OverridePropertyName("Context.DrillTargets");
            RuleFor(x => x.Context!.Requires).IsInEnum().OverridePropertyName("Context.Requires")
                .WithMessage("A dashboard is opened with no parameter, a department or a project.");
            RuleFor(x => x.Context!.PaperSize).IsInEnum().OverridePropertyName("Context.PaperSize")
                .WithMessage("A dashboard prints on A4 or A3 landscape.");
        });
    }
}

public class DashboardPreviewRequestDtoValidator : AbstractValidator<DashboardPreviewRequestDto>
{
    public DashboardPreviewRequestDtoValidator()
    {
        RuleFor(x => x.Widgets)
            .Must(w => w is null || w.Count <= DashboardAdminService.MaxWidgets)
            .WithMessage($"A dashboard can hold at most {DashboardAdminService.MaxWidgets} widgets.");
        RuleForEach(x => x.Widgets).SetValidator(new DashboardDefinitionWidgetDtoValidator());
        RuleFor(x => x.Assignments)
            .Must(t => t is null || t.Count <= DashboardAdminService.MaxTargets)
            .WithMessage($"At most {DashboardAdminService.MaxTargets} roles, users and groups can be chosen.");
        RuleFor(x => x.As!.TargetType)
            .Must(t => t is DashboardTargetType.Role or DashboardTargetType.User)
            .When(x => x.As is not null)
            .OverridePropertyName("As")
            .WithMessage("A dashboard can be previewed as a role or as a user.");
        RuleFor(x => x.As!.TargetId).NotEmpty().MaximumLength(450).When(x => x.As is not null).OverridePropertyName("As");
    }
}

public class CreateUserGroupDtoValidator : AbstractValidator<CreateUserGroupDto>
{
    public CreateUserGroupDtoValidator()
    {
        RuleFor(x => x.Name).Custom((name, ctx) =>
        {
            var problem = DashboardNameRules.NameProblem(name, "group");
            if (problem is not null) ctx.AddFailure(nameof(CreateUserGroupDto.Name), problem);
        });
        RuleFor(x => x.Description).MaximumLength(DashboardNameRules.MaxGroupDescription);
    }
}

public class UpdateUserGroupDtoValidator : AbstractValidator<UpdateUserGroupDto>
{
    public UpdateUserGroupDtoValidator()
    {
        RuleFor(x => x.Name).Custom((name, ctx) =>
        {
            var problem = DashboardNameRules.NameProblem(name, "group");
            if (problem is not null) ctx.AddFailure(nameof(UpdateUserGroupDto.Name), problem);
        });
        RuleFor(x => x.Description).MaximumLength(DashboardNameRules.MaxGroupDescription);
    }
}

public class AddUserGroupMembersDtoValidator : AbstractValidator<AddUserGroupMembersDto>
{
    public AddUserGroupMembersDtoValidator()
    {
        RuleFor(x => x.UserIds)
            .NotEmpty().WithMessage("Choose at least one user.")
            .Must(ids => ids is null || ids.Count <= UserGroupService.MaxMembersPerRequest)
            .WithMessage($"At most {UserGroupService.MaxMembersPerRequest} users can be added at once.");
        RuleForEach(x => x.UserIds).NotEmpty().MaximumLength(450);
    }
}
