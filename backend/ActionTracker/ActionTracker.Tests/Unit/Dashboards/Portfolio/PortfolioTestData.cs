using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.Services;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ActionTracker.Tests.Unit.Dashboards.Portfolio;

/// <summary>
/// WO-2026-12 F-6 — the portfolio fixture (AM-1, AM-2, AM-3, the F-6 row of the amendment table). W-1 to W-5 assert
/// against it: derive from this class, read the source with <see cref="Source"/> / <see cref="ComputeAsync"/>, and compare
/// with <see cref="ExpectedForExec"/> / <see cref="ExpectedDepartmentsForExec"/>. Every figure below was worked out by hand
/// from the rules; the clock is pinned to <see cref="Now"/> (Wednesday 2031-02-12, so "in the period" = Q1 2031).
/// <para><b>Org units</b> — root "Office of the VP" (head <see cref="HeadRoot"/>) with three departments: Academic Affairs
/// (<see cref="UnitA"/>, head <see cref="HeadA"/>, and its section <see cref="UnitA1"/>), Business Services (<see cref="UnitB"/>,
/// head <see cref="HeadB"/>) and Campus Life (<see cref="UnitC"/>, no head, nothing in it); "Another division" outside.</para>
/// <para><b>Workspaces</b> — <see cref="Office"/> (on the root, system thresholds 1 / 10); <see cref="SubA"/> (on section A1,
/// thresholds 3 / 15); <see cref="SubB"/> (on B, thresholds 2 / 5, its own calendar with a holiday on Wed 2031-03-19);
/// <see cref="Vault"/> (private, on B — the test viewer is not a member); <see cref="Elsewhere"/> (outside the root);
/// <see cref="NoUnit"/> (no org unit).</para>
/// <para><b>People</b> — <see cref="Exec"/>: the test viewer, member of Office, SubA, SubB, Elsewhere and NoUnit (not Vault).
/// <see cref="Vp"/>: holds VP, member of Office and SubA only. <see cref="Staff"/>: on Office's office-staff list and a member.
/// <see cref="FormerStaff"/>: on the list but no longer a member. <see cref="OutsideVp"/>: holds VP, member of SubB only.
/// <see cref="Vic"/>: member of Vault only.</para>
/// <para><b>Projects</b> (PF-01 … PF-15): late, on hold, behind baseline under different workspace thresholds, a workspace
/// calendar that changes a variance, gates and key milestones, a General and a Cancelled milestone, unbaselined, stale,
/// completed late, draft, in scope through its owner org unit only, out of scope, private (hidden from the viewer),
/// deleted with a live risk, decisions, a dependency, office actions of VP holders and office staff.</para>
/// </summary>
public abstract class PortfolioTestData : DashboardTestBase
{
    public static readonly DateTime Now   = new(2031, 2, 12, 9, 30, 0, DateTimeKind.Utc);
    public static readonly DateTime Today = Now.Date;
    public static readonly PortfolioPeriod Quarter = new(new DateOnly(2031, 1, 1), new DateOnly(2031, 3, 31));
    public static readonly DateOnly SubBHoliday = new(2031, 3, 19);

    public const string Exec = "u-exec", Vp = "u-vp", Staff = "u-staff", FormerStaff = "u-former-staff",
        OutsideVp = "u-outside-vp", Vic = "u-vic", Pm = "u-pm", HeadRoot = "u-head-root", HeadA = "u-head-a", HeadB = "u-head-b";

    public const string OfficeTitle = "TEST — Office of the VP";

    public readonly Guid RootUnit = Guid.NewGuid(), UnitA = Guid.NewGuid(), UnitA1 = Guid.NewGuid(), UnitB = Guid.NewGuid(),
        UnitC = Guid.NewGuid(), UnitOutside = Guid.NewGuid();

    public readonly Guid Office = Guid.NewGuid(), SubA = Guid.NewGuid(), SubB = Guid.NewGuid(), Vault = Guid.NewGuid(),
        Elsewhere = Guid.NewGuid(), NoUnit = Guid.NewGuid();

    public readonly Guid StandardCalendar = Guid.NewGuid(), BusinessCalendar = Guid.NewGuid();

    /// <summary>An active internal classification of SubA — on PF-04 (shown) and on PF-06 of SubB (another workspace's: not shown).</summary>
    public readonly Guid TeachingClassification = Guid.NewGuid();

    /// <summary>Projects by code (PF-01 … PF-15), milestones by code (PF01-M1 …), action items by name (i-01a …, i-s1 …).</summary>
    public readonly Dictionary<string, Guid> Projects = new(), Milestones = new(), Items = new();

    public Guid P(string code) => Projects[code];

    protected PortfolioTestData()
    {
        foreach (var id in new[] { Exec, Staff, FormerStaff, Vic, Pm, HeadRoot, HeadA, HeadB }) User(id);
        User(Vp, AppRoles.VP);
        User(OutsideVp, AppRoles.VP);

        Db.OrgUnits.AddRange(
            new OrgUnit { Id = RootUnit, Name = "TEST — Office of the VP (unit)", Level = 2, HeadUserId = HeadRoot },
            new OrgUnit { Id = UnitA, Name = "Academic Affairs", Level = 3, ParentId = RootUnit, HeadUserId = HeadA },
            new OrgUnit { Id = UnitA1, Name = "Curriculum section", Level = 4, ParentId = UnitA },
            new OrgUnit { Id = UnitB, Name = "Business Services", Level = 3, ParentId = RootUnit, HeadUserId = HeadB },
            new OrgUnit { Id = UnitC, Name = "Campus Life", Level = 3, ParentId = RootUnit },
            new OrgUnit { Id = UnitOutside, Name = "Another division", Level = 2 });

        Db.WorkCalendars.AddRange(Calendar(StandardCalendar, "TEST — Standard", isDefault: true),
            Calendar(BusinessCalendar, "TEST — Business calendar", isDefault: false, holiday: SubBHoliday));

        Db.Workspaces.AddRange(
            Ws(Office, OfficeTitle, RootUnit, [Exec, Vp, Staff]),
            Ws(SubA, "TEST — Academic Affairs", UnitA1, [Exec, Vp], amber: 3, red: 15),
            Ws(SubB, "TEST — Business Services", UnitB, [Exec, OutsideVp], amber: 2, red: 5, calendar: BusinessCalendar),
            Ws(Vault, "TEST — Vault", UnitB, [Vic], isPrivate: true),
            Ws(Elsewhere, "TEST — Elsewhere", UnitOutside, [Exec]),
            Ws(NoUnit, "TEST — No unit", null, [Exec]));
        Db.WorkspaceProjectClassifications.Add(new WorkspaceProjectClassification
        {
            Id = TeachingClassification, WorkspaceId = SubA, Name = "TEST — Teaching", NormalizedName = "TEST — TEACHING",
            SortOrder = 1, IsActive = true,
        });
        Db.WorkspaceOfficeStaff.AddRange(
            new WorkspaceOfficeStaff { WorkspaceId = Office, UserId = Staff, AddedAt = Now.AddDays(-30) },
            new WorkspaceOfficeStaff { WorkspaceId = Office, UserId = FormerStaff, AddedAt = Now.AddDays(-30) });
        Commit();

        SeedProjects();
        SeedItems();
        SeedRisksDecisionsUpdates();
        Commit();
        Db.ResetProjectRoles();
    }

    // ── Services ─────────────────────────────────────────────────────────────

    protected sealed class FixedClock(DateTime utc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utc, TimeSpan.Zero);
    }

    protected OfficeScopeService Offices() => new(Db, Access(), new OrgUnitScopeResolver(Db, UserManager));

    protected WorkCalendarService Calendars() =>
        new(Db, Access(), new WorkCalendarCache(), NullLogger<WorkCalendarService>.Instance);

    protected PortfolioSource Source(PortfolioOptions? options = null) =>
        new(Db, Access(), Offices(), Calendars(), Options.Create(options ?? new PortfolioOptions()), new FixedClock(Now));

    /// <summary>
    /// The source as <paramref name="user"/>, the office decided from the given pin / choice / offered workspaces (no
    /// offered list given: the chosen workspace is the one offered — W-1: a choice must be offered).
    /// </summary>
    protected Task<PortfolioData> ComputeAsync(
        string user, Guid? pinned = null, Guid? chosen = null, IReadOnlyList<Guid>? offered = null,
        DashboardNarrowing? covered = null, PortfolioPeriod? period = null, PortfolioOptions? options = null) =>
        As(user, () => Source(options).ComputeAsync(
            covered, PortfolioOfficeChoice.Fixed(pinned, chosen, offered ?? (chosen is { } c ? [c] : Array.Empty<Guid>())), period, default));

    /// <summary>"A" / "B" / "C" / "Other" for a department id (null = Other).</summary>
    protected string DepartmentKey(Guid? id) =>
        id is null ? "Other" : id == UnitA ? "A" : id == UnitB ? "B" : id == UnitC ? "C" : "?" + id;

    // ── The expected figures (viewer Exec, office = Office, no narrowing, period Q1 2031) ──────────────────

    /// <summary>One project row as the widgets read it.</summary>
    public sealed record ExpectedProject
    {
        public required string Code { get; init; }
        public required string Department { get; init; }
        public string? Rag { get; init; }
        public required string Health { get; init; }
        public string? RagHealth { get; init; }
        public int Amber { get; init; } = 1;
        public int Red { get; init; } = 10;
        public bool WorkspaceThresholds { get; init; }
        public int? Variance { get; init; }
        public int? FinishVariance { get; init; }
        public decimal PercentComplete { get; init; }
        public decimal? PlannedPercent { get; init; }
        public string? NextMilestone { get; init; }
        public string? NextForecast { get; init; }
        public int MilestonesTotal { get; init; }
        public int MilestonesDone { get; init; }
        public int MilestonesLate { get; init; }
        public int MilestonesAtRisk { get; init; }
        public int MilestonesDueSoon { get; init; }
        public int MilestonesDueInPeriod { get; init; }
        public int MilestonesOnTimeInPeriod { get; init; }
        public int Gates { get; init; }
        public int KeyMilestones { get; init; }
        public int ActionsOpen { get; init; }
        public int ActionsOverdue { get; init; }
        public int OfficeActionsOpen { get; init; }
        public int OfficeActionsOverdue { get; init; }
        public int ActiveRisks { get; init; }
        public int ActiveIssues { get; init; }
        public int ActiveCritical { get; init; }
        public int ActiveHigh { get; init; }
        public int ActiveMedium { get; init; }
        public int ActiveLow { get; init; }
        public int DecisionsPending { get; init; }
        public int DecisionsOld { get; init; }
        public int DecisionsOverdue { get; init; }
        public int? OldestPendingDecisionDays { get; init; }
        public int? DaysSinceStatusUpdate { get; init; }
        public bool IsStale { get; init; }
        public string? HeadlineIssue { get; init; }
        public string? AskOfSponsor { get; init; }
    }

    /// <summary>The rows in the source's order: Red, Amber, Green, then no RAG; each by planned end.</summary>
    public static readonly IReadOnlyList<ExpectedProject> ExpectedForExec =
    [
        // Red: Delayed (planned end 02-07 before today); 5 WD behind (02-03..02-07). Dept A through its owner org unit.
        new()
        {
            Code = "PF-01", Department = "A", Rag = "Red", Health = "Delayed", RagHealth = "Delayed", Variance = 5,
            PercentComplete = 50.0m, PlannedPercent = 100.0m, NextMilestone = "PF01-M2", NextForecast = "Overdue",
            MilestonesTotal = 2, MilestonesDone = 1, MilestonesLate = 1, MilestonesDueInPeriod = 2, Gates = 1,
            ActionsOpen = 1, ActionsOverdue = 1, OfficeActionsOpen = 1, OfficeActionsOverdue = 1,
            ActiveRisks = 1, ActiveMedium = 1, DaysSinceStatusUpdate = 7,
            HeadlineIssue = "Integration slipped", AskOfSponsor = "Extend the build window",
        },
        // Red: On Hold, judged as if Active — its planned end (02-10) has passed. Its own health reads "On hold". Stale (37 days).
        new()
        {
            Code = "PF-07", Department = "A", Rag = "Red", Health = "OnHold", RagHealth = "Delayed",
            Amber = 3, Red = 15, WorkspaceThresholds = true, Variance = 0, PercentComplete = 0m, PlannedPercent = 100.0m,
            IsStale = true,
        },
        // Amber: 5 WD behind on SubB's calendar (6 on the standard one — the 03-19 holiday), thresholds 2 / 5.
        new()
        {
            Code = "PF-03", Department = "B", Rag = "Amber", Health = "OnTrack", RagHealth = "OnTrack",
            Amber = 2, Red = 5, WorkspaceThresholds = true, Variance = 5, PercentComplete = 0m, PlannedPercent = 54.0m,
            DaysSinceStatusUpdate = 2, HeadlineIssue = "Vendor contract signed late", AskOfSponsor = "Approve the revised budget",
        },
        // Amber: 15 WD behind — Red under the system thresholds, Amber under SubA's 3 / 15.
        new()
        {
            Code = "PF-02", Department = "A", Rag = "Amber", Health = "OnTrack", RagHealth = "OnTrack",
            Amber = 3, Red = 15, WorkspaceThresholds = true, Variance = 15, PercentComplete = 20.0m, PlannedPercent = 35.0m,
            NextMilestone = "PF02-M1", NextForecast = "At risk +10",
            MilestonesTotal = 2, MilestonesAtRisk = 2, MilestonesDueSoon = 1, MilestonesDueInPeriod = 1, KeyMilestones = 1,
        },
        // Amber: health At risk (an overdue item); no variance. Stale (last update 23 days ago).
        new()
        {
            Code = "PF-06", Department = "B", Rag = "Amber", Health = "AtRisk", RagHealth = "AtRisk",
            Amber = 2, Red = 5, WorkspaceThresholds = true, Variance = 0, PercentComplete = 0m, PlannedPercent = 26.0m,
            ActionsOpen = 1, ActionsOverdue = 1, ActiveRisks = 1, ActiveIssues = 1, ActiveCritical = 1, ActiveHigh = 1,
            DaysSinceStatusUpdate = 23, IsStale = true, HeadlineIssue = "Old headline",
        },
        // Green, with two pending decisions (one old and overdue, 23 days).
        new()
        {
            Code = "PF-14", Department = "Other", Rag = "Green", Health = "OnTrack", RagHealth = "OnTrack", Variance = 0,
            PercentComplete = 0m, PlannedPercent = 0.0m, NextMilestone = "PF14-M1", NextForecast = "Not started",
            MilestonesTotal = 1, MilestonesDueInPeriod = 1, KeyMilestones = 1,
            DecisionsPending = 2, DecisionsOld = 1, DecisionsOverdue = 1, OldestPendingDecisionDays = 23,
        },
        // Green: gates; a General milestone (not "next") and a Cancelled one (not counted).
        new()
        {
            Code = "PF-04", Department = "A", Rag = "Green", Health = "OnTrack", RagHealth = "OnTrack",
            Amber = 3, Red = 15, WorkspaceThresholds = true, Variance = 0, PercentComplete = 66.7m, PlannedPercent = 36.7m,
            NextMilestone = "PF04-M2", NextForecast = "On track",
            MilestonesTotal = 3, MilestonesDone = 1, MilestonesDueSoon = 1, MilestonesDueInPeriod = 2, MilestonesOnTimeInPeriod = 1,
            Gates = 2, KeyMilestones = 1, ActionsOpen = 1, OfficeActionsOpen = 1,
        },
        // Green: no baseline (health alone); stale (actual start 41 days ago, no update).
        new()
        {
            Code = "PF-05", Department = "Other", Rag = "Green", Health = "OnTrack", RagHealth = "OnTrack",
            PercentComplete = 0m, IsStale = true,
        },
        // Green: workspace outside the root; in scope through its owner org unit (B) only.
        new()
        {
            Code = "PF-10", Department = "B", Rag = "Green", Health = "OnTrack", RagHealth = "OnTrack",
            PercentComplete = 0m, ActionsOpen = 1, OfficeActionsOpen = 1,
        },
        // No RAG: Completed, 3 WD after its baseline end (AM-8). Dept B through its owner org unit.
        new()
        {
            Code = "PF-08", Department = "B", Health = "Completed", Variance = 3, FinishVariance = 3,
            PercentComplete = 100m, PlannedPercent = 100.0m,
        },
        // No RAG: Draft.
        new()
        {
            Code = "PF-09", Department = "B", Health = "NotStarted", Amber = 2, Red = 5, WorkspaceThresholds = true,
            PercentComplete = 0m,
        },
    ];

    /// <summary>One department row (project figures over Active and On Hold projects; office actions over all).</summary>
    public sealed record ExpectedDepartment(
        string Key, string Name, string? Head, int ProjectCount, int UnderWay, int Strategic, int Operational,
        int Red, int Amber, int Green, decimal? MeanPercent, decimal? MeanPlanned, int DueSoon, int Overdue,
        int OfficeOpen, int OfficeOverdue);

    public static readonly IReadOnlyList<ExpectedDepartment> ExpectedDepartmentsForExec =
    [
        // PF-01, 02, 04, 07: % (50 + 20 + 66.7 + 0) / 4 = 34.2; planned (100 + 35 + 36.7 + 100) / 4 = 67.9.
        new("A", "Academic Affairs", HeadA + " Test", 4, 4, 2, 2, 2, 1, 1, 34.2m, 67.9m, 2, 1, 2, 1),
        // PF-03, 06, 08, 09, 10 — under way 03, 06, 10; planned (54 + 26) / 2 (PF-10 has no baseline).
        new("B", "Business Services", HeadB + " Test", 5, 3, 1, 2, 0, 2, 1, 0.0m, 40.0m, 0, 0, 2, 0),
        new("C", "Campus Life", null, 0, 0, 0, 0, 0, 0, 0, null, null, 0, 0, 0, 0),
        // PF-05, PF-14 and the standalone office actions of the Office workspace; named after the office workspace.
        new("Other", OfficeTitle, HeadRoot + " Test", 2, 2, 1, 1, 0, 0, 2, 0.0m, 0.0m, 0, 0, 1, 1),
    ];

    /// <summary>The viewer's office actions: (item, department, open, overdue).</summary>
    public static readonly IReadOnlyList<(string Item, string Department, bool Open, bool Overdue)> ExpectedOfficeActionsForExec =
    [
        ("i-01b", "A", true, true),        // VP holder, project item, overdue
        ("i-04b", "A", false, false),      // VP holder, done
        ("i-04c", "A", true, false),       // office staff (not a VP)
        ("i-10a", "B", true, false),       // project in scope through its owner org unit; workspace outside the root
        ("i-s1", "Other", true, true),     // office staff, standalone in the office workspace, overdue
        ("i-s2", "B", true, false),        // VP holder, standalone in SubB
        ("i-s6", "Other", false, false),   // VP holder, standalone, done
    ];

    /// <summary>Milestone forecasts of the row set (Cancelled = null).</summary>
    public static readonly IReadOnlyDictionary<string, string?> ExpectedForecasts = new Dictionary<string, string?>
    {
        ["PF01-M1"] = "Done late", ["PF01-M2"] = "Overdue",
        ["PF02-M1"] = "At risk +10", ["PF02-M2"] = "At risk +15",
        ["PF04-M1"] = "Done", ["PF04-M2"] = "On track", ["PF04-M3"] = "Not started", ["PF04-M4"] = null,
        ["PF14-M1"] = "Not started",
    };

    /// <summary>The rows the VP (member of Office and SubA only) sees.</summary>
    public static readonly IReadOnlyList<string> ExpectedCodesForVp = ["PF-01", "PF-07", "PF-02", "PF-14", "PF-04", "PF-05", "PF-08"];

    // ── Seeding ──────────────────────────────────────────────────────────────

    private void Commit()
    {
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    private static DateTime D(int month, int day, int year = 2031) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    private static WorkCalendar Calendar(Guid id, string name, bool isDefault, DateOnly? holiday = null)
    {
        var calendar = new WorkCalendar { Id = id, Name = name, IsDefault = isDefault, IsActive = true };
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            var working = day is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
            calendar.Days.Add(new WorkCalendarDay
            {
                WorkCalendarId = id, DayOfWeek = day, IsWorkingDay = working,
                StartTime = working ? new TimeOnly(8, 0) : null, EndTime = working ? new TimeOnly(17, 0) : null,
            });
        }
        if (holiday is { } h)
            calendar.Exceptions.Add(new WorkCalendarException
            {
                WorkCalendarId = id, Name = "TEST — Holiday", StartDate = h, EndDate = h, IsWorkingDay = false,
            });
        return calendar;
    }

    private static Workspace Ws(Guid id, string title, Guid? orgUnit, string[] members, bool isPrivate = false,
        int? amber = null, int? red = null, Guid? calendar = null)
    {
        var ws = new Workspace
        {
            Id = id, Title = title, OrganizationUnit = "Unit", OrgUnitId = orgUnit, IsPrivate = isPrivate, IsActive = true,
            HealthAmberFromWorkingDays = amber, HealthRedAboveWorkingDays = red, WorkCalendarId = calendar,
            CreatedAt = D(11, 1, 2030),
        };
        foreach (var m in members) ws.Members.Add(new WorkspaceMember { WorkspaceId = id, UserId = m, UserName = m });
        return ws;
    }

    private void Project(
        string code, string name, Guid workspace, ProjectStatus status, ProjectType type, DateTime start, DateTime end,
        DateTime? baselineStart = null, DateTime? baselineEnd = null, DateTime? actualStart = null, DateTime? actualEnd = null,
        Guid? owner = null, bool deleted = false, Guid? classification = null)
    {
        var p = new Project
        {
            Id = Guid.NewGuid(), ProjectCode = code, Name = name, WorkspaceId = workspace, Status = status, ProjectType = type,
            Priority = ActionPriority.Medium, ProjectManagerUserId = Pm, OwnerOrgUnitId = owner,
            PlannedStartDate = start, PlannedEndDate = end, BaselinePlannedStartDate = baselineStart,
            BaselinePlannedEndDate = baselineEnd, IsBaselined = baselineEnd is not null,
            ActualStartDate = actualStart, ActualEndDate = actualEnd, IsDeleted = deleted, CreatedAt = D(12, 1, 2030),
            InternalClassificationId = classification,
        };
        Db.Projects.Add(p);
        Projects[code] = p.Id;
    }

    private void Milestone(
        string code, string project, MilestoneStatus status, DateTime start, DateTime due, DateTime? baselineStart,
        DateTime? baselineDue, decimal completion = 0, DateTime? completed = null, bool gate = false, bool key = false,
        bool general = false)
    {
        var m = new Milestone
        {
            Id = Guid.NewGuid(), MilestoneCode = code, Name = "TEST — " + code, ProjectId = P(project), Status = status,
            PlannedStartDate = start, PlannedDueDate = due, BaselinePlannedStartDate = baselineStart,
            BaselinePlannedDueDate = baselineDue, CompletionPercentage = completion, ActualCompletionDate = completed,
            IsGate = gate, IsKeyMilestone = key, IsGeneral = general,
        };
        Db.Milestones.Add(m);
        Milestones[code] = m.Id;
    }

    private void Item(string name, Guid workspace, string? project, ActionStatus status, DateTime due, string creator,
        bool deleted = false)
    {
        var a = new ActionItem
        {
            Id = Guid.NewGuid(), ActionId = "ACT-" + name, Title = "TEST — " + name, Description = "",
            WorkspaceId = workspace, ProjectId = project is null ? null : P(project), IsStandalone = project is null,
            Status = status, Priority = ActionPriority.Medium, StartDate = D(1, 6), DueDate = due,
            CreatedByUserId = creator, CreatedAt = D(1, 6), IsDeleted = deleted,
        };
        Db.ActionItems.Add(a);
        Items[name] = a.Id;
    }

    private void SeedProjects()
    {
        Project("PF-01", "TEST — Late build", Office, ProjectStatus.Active, ProjectType.Strategic, D(1, 6), D(2, 7),
            D(1, 6), D(1, 31), actualStart: D(1, 6), owner: UnitA);
        Milestone("PF01-M1", "PF-01", MilestoneStatus.Completed, D(1, 6), D(1, 10), D(1, 6), D(1, 10), 100, D(1, 14), gate: true);
        Milestone("PF01-M2", "PF-01", MilestoneStatus.InProgress, D(1, 13), D(2, 7), D(1, 13), D(1, 31), 60);

        Project("PF-02", "TEST — Curriculum refresh", SubA, ProjectStatus.Active, ProjectType.Operational, D(2, 3), D(4, 4),
            D(2, 3), D(3, 14), actualStart: D(2, 3));
        Milestone("PF02-M1", "PF-02", MilestoneStatus.InProgress, D(2, 3), D(2, 28), D(2, 3), D(2, 14), 40, key: true);
        Milestone("PF02-M2", "PF-02", MilestoneStatus.NotStarted, D(3, 3), D(4, 4), D(2, 17), D(3, 14));

        Project("PF-03", "TEST — Vendor onboarding", SubB, ProjectStatus.Active, ProjectType.Strategic, D(1, 6), D(3, 24),
            D(1, 6), D(3, 14), actualStart: D(2, 3));

        Project("PF-04", "TEST — Gate programme", SubA, ProjectStatus.Active, ProjectType.Operational, D(1, 6), D(6, 30),
            D(1, 6), D(6, 30), actualStart: D(2, 3), classification: TeachingClassification);
        Milestone("PF04-M1", "PF-04", MilestoneStatus.Completed, D(1, 27), D(2, 7), D(1, 27), D(2, 7), 100, D(2, 6), gate: true);
        Milestone("PF04-M2", "PF-04", MilestoneStatus.InProgress, D(2, 10), D(3, 7), D(2, 10), D(3, 7), 10, gate: true, key: true);
        Milestone("PF04-M3", "PF-04", MilestoneStatus.NotStarted, D(1, 6), D(6, 30), null, D(6, 30), general: true);
        Milestone("PF04-M4", "PF-04", MilestoneStatus.Cancelled, D(2, 17), D(3, 3), D(2, 17), D(3, 3));

        Project("PF-05", "TEST — Unbaselined pilot", Office, ProjectStatus.Active, ProjectType.Operational, D(1, 2), D(9, 30),
            actualStart: D(1, 2));

        Project("PF-06", "TEST — Procurement upgrade", SubB, ProjectStatus.Active, ProjectType.Operational, D(1, 6), D(5, 30),
            D(1, 6), D(5, 30), actualStart: D(1, 6), classification: TeachingClassification);   // another workspace's: not shown

        Project("PF-07", "TEST — Paused review", SubA, ProjectStatus.OnHold, ProjectType.Strategic, D(1, 6), D(2, 10),
            D(1, 6), D(2, 10), actualStart: D(1, 6));

        Project("PF-08", "TEST — Closed system", Office, ProjectStatus.Completed, ProjectType.Strategic, D(11, 4, 2030), D(1, 22),
            D(11, 4, 2030), D(1, 17), actualStart: D(11, 4, 2030), actualEnd: D(1, 22), owner: UnitB);

        Project("PF-09", "TEST — Draft idea", SubB, ProjectStatus.Draft, ProjectType.Operational, D(4, 1), D(8, 29));

        Project("PF-10", "TEST — Shared services", Elsewhere, ProjectStatus.Active, ProjectType.Operational, D(2, 3), D(12, 31),
            actualStart: D(2, 3), owner: UnitB);

        Project("PF-11", "TEST — Outside scope", Elsewhere, ProjectStatus.Active, ProjectType.Operational, D(2, 3), D(1, 30),
            actualStart: D(2, 3));

        Project("PF-12", "TEST — Vault project", Vault, ProjectStatus.Active, ProjectType.Strategic, D(1, 6), D(1, 31),
            D(1, 6), D(1, 24), actualStart: D(1, 6));
        Milestone("PF12-M1", "PF-12", MilestoneStatus.InProgress, D(1, 6), D(1, 31), D(1, 6), D(1, 24), 50, gate: true);

        Project("PF-13", "TEST — Deleted project", SubA, ProjectStatus.Active, ProjectType.Strategic, D(1, 6), D(1, 31),
            D(1, 6), D(1, 24), actualStart: D(1, 6), deleted: true);
        Milestone("PF13-M1", "PF-13", MilestoneStatus.InProgress, D(1, 6), D(1, 31), D(1, 6), D(1, 24), 50, gate: true);

        Project("PF-14", "TEST — Integration hub", Office, ProjectStatus.Active, ProjectType.Strategic, D(1, 6), D(4, 30),
            D(1, 6), D(4, 30), actualStart: D(2, 3));
        Milestone("PF14-M1", "PF-14", MilestoneStatus.NotStarted, D(3, 10), D(3, 21), D(3, 10), D(3, 21), key: true);

        Project("PF-15", "TEST — No unit project", NoUnit, ProjectStatus.Active, ProjectType.Operational, D(2, 3), D(6, 30),
            actualStart: D(2, 3));
        Commit();

        // A dependency (display only; W-5's watch-list reads it): Gate 2 of PF-04 → the integration test of PF-14.
        Db.ProjectDependencies.Add(new ProjectDependency
        {
            Id = Guid.NewGuid(), PredecessorProjectId = P("PF-04"), PredecessorMilestoneId = Milestones["PF04-M2"],
            SuccessorProjectId = P("PF-14"), SuccessorMilestoneId = Milestones["PF14-M1"], CreatedByUserId = Pm, CreatedAt = D(1, 6),
        });
    }

    private void SeedItems()
    {
        Item("i-01a", Office, "PF-01", ActionStatus.Done, D(1, 31), Exec);
        Item("i-01b", Office, "PF-01", ActionStatus.InProgress, D(2, 5), Vp);
        Item("i-04a", SubA, "PF-04", ActionStatus.Done, D(1, 31), Exec);
        Item("i-04b", SubA, "PF-04", ActionStatus.Done, D(1, 31), Vp);
        Item("i-04c", SubA, "PF-04", ActionStatus.ToDo, D(3, 31), Staff);
        Item("i-06a", SubB, "PF-06", ActionStatus.InProgress, D(2, 11), OutsideVp);   // a VP, but not of the office
        Item("i-10a", Elsewhere, "PF-10", ActionStatus.ToDo, D(3, 31), Vp);
        Item("i-11a", Elsewhere, "PF-11", ActionStatus.ToDo, D(3, 31), Vp);              // project out of scope
        Item("i-12a", Vault, "PF-12", ActionStatus.ToDo, D(2, 3), Vp);                   // hidden from the viewer
        Item("i-13a", SubA, "PF-13", ActionStatus.ToDo, D(2, 3), Vp, deleted: true);     // deleted with its project
        Item("i-s1", Office, null, ActionStatus.ToDo, D(2, 3), Staff);
        Item("i-s2", SubB, null, ActionStatus.ToDo, D(2, 20), Vp);
        Item("i-s3", SubA, null, ActionStatus.ToDo, D(2, 20), Exec);                     // not an office creator
        Item("i-s4", Office, null, ActionStatus.ToDo, D(2, 20), FormerStaff);            // listed, no longer a member
        Item("i-s5", Elsewhere, null, ActionStatus.ToDo, D(2, 20), Vp);                  // workspace outside the scope
        Item("i-s6", Office, null, ActionStatus.Done, D(1, 31), Vp);
    }

    private void SeedRisksDecisionsUpdates()
    {
        void Risk(string project, RiskKind kind, RiskRating rating, RiskStatus status) =>
            Db.ProjectRisks.Add(new ProjectRisk
            {
                Id = Guid.NewGuid(), RiskCode = "RSK-" + Guid.NewGuid().ToString("N")[..4], Title = "TEST — risk",
                ProjectId = P(project), Kind = kind, RiskRating = rating, Status = status, RiskScore = 10,
            });
        Risk("PF-01", RiskKind.Risk, RiskRating.Medium, RiskStatus.Open);
        Risk("PF-04", RiskKind.Risk, RiskRating.Low, RiskStatus.Closed);
        Risk("PF-06", RiskKind.Risk, RiskRating.High, RiskStatus.Open);
        Risk("PF-06", RiskKind.Issue, RiskRating.Critical, RiskStatus.Open);
        Risk("PF-06", RiskKind.Risk, RiskRating.Medium, RiskStatus.Closed);
        Risk("PF-12", RiskKind.Risk, RiskRating.Critical, RiskStatus.Open);   // hidden project
        Risk("PF-13", RiskKind.Risk, RiskRating.Critical, RiskStatus.Open);   // deleted project, the risk itself live (F-1)

        void Decision(string project, string code, ProjectDecisionStatus status, DateTime raised, DateTime? neededBy) =>
            Db.ProjectDecisions.Add(new ProjectDecision
            {
                Id = Guid.NewGuid(), ProjectId = P(project), DecisionCode = code, Title = "TEST — " + code, Status = status,
                DecisionOwnerUserId = Pm, RaisedByUserId = Pm, RaisedAt = raised, NeededByDate = neededBy,
                DecisionText = status == ProjectDecisionStatus.Decided ? "Done" : null,
            });
        Decision("PF-14", "DEC-001", ProjectDecisionStatus.Pending, D(1, 20), D(2, 5));
        Decision("PF-14", "DEC-002", ProjectDecisionStatus.Pending, D(2, 10), null);
        Decision("PF-14", "DEC-003", ProjectDecisionStatus.Decided, D(1, 5), null);
        Decision("PF-12", "DEC-001", ProjectDecisionStatus.Pending, D(1, 5), null);   // hidden project
        Decision("PF-13", "DEC-001", ProjectDecisionStatus.Pending, D(1, 5), null);   // deleted project

        void Update(string project, DateTime? submitted, DateTime report, string? headline, string? ask, string author = Pm) =>
            Db.ProjectStatusUpdates.Add(new ProjectStatusUpdate
            {
                Id = Guid.NewGuid(), ProjectId = P(project), ReportDate = report, HeadlineIssue = headline, AskOfSponsor = ask,
                Done = "TEST", Status = submitted is null ? ProjectStatusUpdateStatus.Draft : ProjectStatusUpdateStatus.Submitted,
                SubmittedAt = submitted, AuthorUserId = author,
            });
        Update("PF-01", D(2, 5).AddHours(10), D(2, 5), "Integration slipped", "Extend the build window");
        Update("PF-01", D(1, 20).AddHours(10), D(1, 20), "Older", null);
        Update("PF-03", D(2, 10).AddHours(8), D(2, 9), "Vendor contract signed late", "Approve the revised budget");
        Update("PF-06", D(1, 20).AddHours(9), D(1, 19), "Old headline", null);
        Update("PF-06", null, D(2, 11), "A newer draft", "Not counted");   // a draft never counts
    }
}
