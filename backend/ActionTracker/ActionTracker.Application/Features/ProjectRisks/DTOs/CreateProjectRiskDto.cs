namespace ActionTracker.Application.Features.ProjectRisks.DTOs;

public class CreateProjectRiskDto
{
    public Guid ProjectId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int ProbabilityScore { get; set; }
    public int ImpactScore { get; set; }
    public string? Status { get; set; }

    /// <summary>WO-2026-12 F-1: "Risk" or "Issue"; missing = Risk.</summary>
    public string? Kind { get; set; }
    public string? MitigationPlan { get; set; }
    public string? ContingencyPlan { get; set; }
    public string? RiskOwnerUserId { get; set; }
    public DateTime? DueDate { get; set; }
    public string? Notes { get; set; }
}
