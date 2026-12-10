using ActionTracker.Application.Features.DocumentAi.DTOs;
using FluentValidation;

namespace ActionTracker.Application.Features.DocumentAi.Validators;

/// <summary>
/// <c>PUT /api/document-ai-config</c> (WO-2026-14 MM-1) — 400 with the rule's sentence. The
/// sentences come from <see cref="DocumentAiRules"/> and never repeat a value sent (the key).
/// </summary>
public sealed class UpdateDocumentAiConfigValidator : AbstractValidator<UpdateDocumentAiConfigDto>
{
    public UpdateDocumentAiConfigValidator()
    {
        RuleFor(d => d.BaseUrl)
            .Custom((url, context) =>
            {
                if (url is not null && DocumentAiRules.BaseUrlProblem(url) is { } problem)
                    context.AddFailure(nameof(UpdateDocumentAiConfigDto.BaseUrl), problem);
            });

        RuleFor(d => d.ApiKey)
            .Custom((key, context) =>
            {
                if (!string.IsNullOrWhiteSpace(key) && DocumentAiRules.ApiKeyProblem(key) is { } problem)
                    context.AddFailure(nameof(UpdateDocumentAiConfigDto.ApiKey), problem);
            });

        RuleFor(d => d.MaxWaitMinutes)
            .Custom((minutes, context) =>
            {
                if (minutes is int m && DocumentAiRules.MaxWaitMinutesProblem(m) is { } problem)
                    context.AddFailure(nameof(UpdateDocumentAiConfigDto.MaxWaitMinutes), problem);
            });

        RuleFor(d => d.ImportsPerUserPerHour)
            .Custom((imports, context) =>
            {
                if (imports is int n && DocumentAiRules.ImportsPerHourProblem(n) is { } problem)
                    context.AddFailure(nameof(UpdateDocumentAiConfigDto.ImportsPerUserPerHour), problem);
            });
    }
}
