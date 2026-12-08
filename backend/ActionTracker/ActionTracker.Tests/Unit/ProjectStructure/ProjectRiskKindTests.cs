using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.ProjectRisks;
using ActionTracker.Application.Features.ProjectRisks.DTOs;
using ActionTracker.Application.Features.ProjectRisks.Validators;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectStructure;

/// <summary>
/// WO-2026-12 F-1 — the kind of a risk register row (Risk / Issue) on the EF model (InMemory):
/// missing = Risk on create and keep on update, editable like any risk field by whoever manages
/// the project, refused when it names no kind; the list filter and the stats by kind agree with
/// each other, and a hidden project's rows are in neither.
/// </summary>
public class ProjectRiskKindTests : IDisposable
{
    private const string Lead = "rk-lead", Team = "rk-team", Outsider = "rk-outsider";

    private string? _user;
    private readonly AppDbContext _db;
    private Guid _project, _risk, _issue, _hiddenProject;

    public ProjectRiskKindTests()
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(c => c.UserId).Returns(() => _user);
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, currentUser.Object);
        foreach (var id in new[] { Lead, Team, Outsider })
            _db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = id + "@ku.test", FirstName = id, LastName = "x", IsActive = true });
        _db.SaveChanges();
        Seed();
    }

    public void Dispose() => _db.Dispose();

    private void Seed()
    {
        var ws = new Workspace { Id = Guid.NewGuid(), Title = "WS", OrganizationUnit = "Org" };
        // A private workspace the outsider is not in: its project's risks must count nowhere for them.
        var hiddenWs = new Workspace { Id = Guid.NewGuid(), Title = "Vault", OrganizationUnit = "Org", IsPrivate = true };
        hiddenWs.Admins.Add(new WorkspaceAdmin { WorkspaceId = hiddenWs.Id, AdminUserId = Lead, AdminUserName = Lead });
        _db.Workspaces.AddRange(ws, hiddenWs);

        Project NewProject(Guid wsId) => new()
        {
            Id = Guid.NewGuid(), ProjectCode = "PRJ-RK-" + Guid.NewGuid().ToString("N")[..5], Name = "Risky", WorkspaceId = wsId,
            ProjectType = ProjectType.Operational, Status = ProjectStatus.Active, Priority = ActionPriority.Medium,
            ProjectManagerUserId = Lead, PlannedStartDate = DateTime.UtcNow.Date, PlannedEndDate = DateTime.UtcNow.Date.AddDays(30),
        };
        var p = NewProject(ws.Id);
        p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = p.Id, UserId = Team, Role = ProjectMemberRole.TeamMember });
        var hidden = NewProject(hiddenWs.Id);
        _db.Projects.AddRange(p, hidden);

        ProjectRisk NewRisk(Guid project, string code, RiskKind kind, RiskStatus status = RiskStatus.Open) => new()
        {
            Id = Guid.NewGuid(), RiskCode = code, ProjectId = project, Title = code, Description = code, Category = "Technical",
            ProbabilityScore = 2, ImpactScore = 3, RiskScore = 6, RiskRating = RiskRating.Medium, Status = status, Kind = kind,
        };
        var risk = NewRisk(p.Id, "RISK-001", RiskKind.Risk);
        var issue = NewRisk(p.Id, "RISK-002", RiskKind.Issue);
        _db.ProjectRisks.AddRange(risk, issue, NewRisk(p.Id, "RISK-003", RiskKind.Issue, RiskStatus.Closed),
            NewRisk(hidden.Id, "RISK-001", RiskKind.Issue), NewRisk(hidden.Id, "RISK-002", RiskKind.Risk));
        _db.SaveChanges();
        (_project, _risk, _issue, _hiddenProject) = (p.Id, risk.Id, issue.Id, hidden.Id);
        _db.ChangeTracker.Clear();
    }

    private ProjectRiskService As(string? user)
    {
        _user = user;
        _db.ChangeTracker.Clear();
        return new ProjectRiskService(_db, Mock.Of<IUserLookupService>(), NullLogger<ProjectRiskService>.Instance);
    }

    private static CreateProjectRiskDto NewDto(Guid project, string? kind) => new()
    {
        ProjectId = project, Title = "New", Description = "New", Category = "Technical", ProbabilityScore = 1, ImpactScore = 1, Kind = kind,
    };

    private async Task<UpdateProjectRiskDto> PutAsync(Guid id, string? kind)
    {
        var r = await _db.ProjectRisks.AsNoTracking().FirstAsync(x => x.Id == id);
        return new UpdateProjectRiskDto
        {
            Title = r.Title, Description = r.Description, Category = r.Category, ProbabilityScore = r.ProbabilityScore,
            ImpactScore = r.ImpactScore, Status = r.Status.ToString(), DueDate = r.DueDate, ClosedDate = r.ClosedDate, Kind = kind,
        };
    }

    // ── Parsing ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Risk", true, RiskKind.Risk)]
    [InlineData("Issue", true, RiskKind.Issue)]
    [InlineData(" issue ", true, RiskKind.Issue)]
    [InlineData("RISK", true, RiskKind.Risk)]
    [InlineData("1", false, RiskKind.Risk)]
    [InlineData("0", false, RiskKind.Risk)]
    [InlineData("Problem", false, RiskKind.Risk)]
    [InlineData("", false, RiskKind.Risk)]
    [InlineData(null, false, RiskKind.Risk)]
    public void TryParse_reads_the_names_only(string? value, bool ok, RiskKind expected)
    {
        ProjectRiskKinds.TryParse(value, out var kind).Should().Be(ok);
        if (ok) kind.Should().Be(expected);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("Issue", true)]
    [InlineData("risk", true)]
    [InlineData("Problem", false)]
    [InlineData("1", false)]
    [InlineData("", false)]
    public void Both_validators_accept_a_missing_or_named_kind_only(string? kind, bool valid)
    {
        var create = new CreateProjectRiskDtoValidator().Validate(NewDto(Guid.NewGuid(), kind));
        var update = new UpdateProjectRiskDtoValidator().Validate(new UpdateProjectRiskDto
        {
            Title = "T", Description = "D", Category = "Technical", ProbabilityScore = 1, ImpactScore = 1, Status = "Open", Kind = kind,
        });
        create.IsValid.Should().Be(valid);
        update.IsValid.Should().Be(valid);
        if (!valid)
        {
            create.Errors.Should().ContainSingle(e => e.PropertyName == "Kind").Which.ErrorMessage.Should().Be(ProjectRiskKinds.Message);
            update.Errors.Should().ContainSingle(e => e.PropertyName == "Kind").Which.ErrorMessage.Should().Be(ProjectRiskKinds.Message);
        }
    }

    // ── Create and update ────────────────────────────────────────────────────

    [Fact]
    public async Task Create_is_a_Risk_unless_it_says_Issue()
    {
        (await As(Lead).CreateAsync(NewDto(_project, null), Lead, "Lead")).Kind.Should().Be("Risk");
        var issue = await As(Lead).CreateAsync(NewDto(_project, "issue"), Lead, "Lead");
        issue.Kind.Should().Be("Issue");
        (await _db.ProjectRisks.AsNoTracking().FirstAsync(r => r.Id == issue.Id)).Kind.Should().Be(RiskKind.Issue);
    }

    [Fact]
    public async Task Update_keeps_the_kind_when_missing_and_changes_it_when_sent()
    {
        var put = await PutAsync(_issue, null);
        put.Title = "Renamed";
        var kept = await As(Lead).UpdateAsync(_project, _issue, put);
        (kept.Title, kept.Kind).Should().Be(("Renamed", "Issue"));

        (await As(Lead).UpdateAsync(_project, _issue, await PutAsync(_issue, "Risk"))).Kind.Should().Be("Risk");
        (await As(Lead).UpdateAsync(_project, _risk, await PutAsync(_risk, "Issue"))).Kind.Should().Be("Issue");
        (await As(Lead).GetByIdAsync(_project, _risk))!.Kind.Should().Be("Issue");
    }

    [Fact]
    public async Task The_service_refuses_a_kind_the_validator_would_have_refused()
    {
        await As(Lead).Invoking(s => s.CreateAsync(NewDto(_project, "Problem"), Lead, "Lead")).Should()
            .ThrowAsync<ArgumentException>().WithMessage(ProjectRiskKinds.Message);
        var put = await PutAsync(_risk, "2");
        await As(Lead).Invoking(s => s.UpdateAsync(_project, _risk, put)).Should().ThrowAsync<ArgumentException>().WithMessage(ProjectRiskKinds.Message);
        (await _db.ProjectRisks.AsNoTracking().FirstAsync(r => r.Id == _risk)).Kind.Should().Be(RiskKind.Risk);
    }

    [Fact]
    public async Task Only_a_manager_changes_the_kind()
    {
        var put = await PutAsync(_risk, "Issue");
        await As(Team).Invoking(s => s.UpdateAsync(_project, _risk, put)).Should().ThrowAsync<ProjectAccessDeniedException>();
        (await _db.ProjectRisks.AsNoTracking().FirstAsync(r => r.Id == _risk)).Kind.Should().Be(RiskKind.Risk);
    }

    // ── List filter and stats ────────────────────────────────────────────────

    [Fact]
    public async Task The_kind_filter_lists_one_kind_and_the_rows_say_their_kind()
    {
        var issues = await As(Lead).GetByProjectAsync(_project, 1, 50, null, null, null, "Issue");
        issues.Items.Select(i => i.RiskCode).Should().BeEquivalentTo("RISK-002", "RISK-003");
        issues.Items.Should().OnlyContain(i => i.Kind == "Issue");

        var risks = await As(Lead).GetByProjectAsync(_project, 1, 50, null, null, null, "risk");
        risks.Items.Select(i => i.RiskCode).Should().Equal("RISK-001");
        risks.Items.Single().Kind.Should().Be("Risk");

        (await As(Lead).GetByProjectAsync(_project, 1, 50, "Open", null, null, "Issue")).Items.Select(i => i.RiskCode).Should().Equal("RISK-002");
        (await As(Lead).GetByProjectAsync(_project, 1, 50, null, null, null, null)).TotalCount.Should().Be(3);
    }

    [Theory]
    [InlineData("Problem")]
    [InlineData("1")]
    public async Task A_filter_that_names_no_kind_is_refused(string kind) =>
        await As(Lead).Invoking(s => s.GetByProjectAsync(_project, 1, 50, null, null, null, kind)).Should()
            .ThrowAsync<ArgumentException>().WithMessage(ProjectRiskKinds.Message);

    [Fact]
    public async Task Stats_by_kind_equal_the_filtered_lists_and_add_up_to_the_total()
    {
        var stats = await As(Lead).GetStatsAsync(_project);
        (stats.RiskCount, stats.IssueCount, stats.TotalRisks).Should().Be((1, 2, 3));
        stats.RiskCount.Should().Be((await As(Lead).GetByProjectAsync(_project, 1, 50, null, null, null, "Risk")).TotalCount);
        stats.IssueCount.Should().Be((await As(Lead).GetByProjectAsync(_project, 1, 50, null, null, null, "Issue")).TotalCount);
        stats.OpenRisks.Should().Be(2, "Open counts both kinds, as before F-1 (the Risks tab's number)");
    }

    [Fact]
    public async Task A_hidden_project_contributes_to_no_list_and_no_count()
    {
        // WO-2026-12 AM-9: a project the caller cannot see is answered like one that does not exist (404), not
        // with empty figures.
        await As(Outsider).Invoking(s => s.GetStatsAsync(_hiddenProject)).Should().ThrowAsync<KeyNotFoundException>();
        await As(Outsider).Invoking(s => s.GetByProjectAsync(_hiddenProject, 1, 50, null, null, null, "Issue")).Should()
            .ThrowAsync<KeyNotFoundException>();

        var asAdmin = await As(Lead).GetStatsAsync(_hiddenProject);
        (asAdmin.RiskCount, asAdmin.IssueCount).Should().Be((1, 1), "the private workspace's admin sees them");
    }
}
