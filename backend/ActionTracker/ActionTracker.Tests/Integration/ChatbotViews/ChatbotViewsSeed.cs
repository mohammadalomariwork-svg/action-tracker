using Microsoft.Data.SqlClient;
using static ActionTracker.Tests.Integration.ChatbotViews.ChatbotViewsDb;

namespace ActionTracker.Tests.Integration.ChatbotViews;

/// <summary>
/// WO-2026-15 RV-1 — the data the chatbot-view tests read: public records the views must show, and
/// records of a private workspace or soft-deleted (also only through a join) that they must never show.
/// Every name of the second kind contains <see cref="HiddenMark"/> and every code <see cref="HiddenCode"/>,
/// so a scan of every value finds any leak; their ids are <see cref="HiddenIds"/>.
/// </summary>
internal static class ChatbotViewsSeed
{
    public const string HiddenMark = "HIDDEN";
    public const string HiddenCode = "HID-";

    public const string Pm = "rv1-pm", Sponsor = "rv1-sponsor", AddPm = "rv1-addpm", Viewer = "rv1-viewer",
        Team = "rv1-team", Assignee = "rv1-assignee", Inactive = "rv1-inactive", Creator = "rv1-creator",
        SubAssignee = "rv1-subassignee", PrivatePm = "rv1-privatepm";

    public static readonly string[] Users = { Pm, Sponsor, AddPm, Viewer, Team, Assignee, Inactive, Creator, SubAssignee, PrivatePm };

    public static readonly Guid OuLive = G(1), OuDeleted = G(2);
    public static readonly Guid WsPublic = G(10), WsInactive = G(11), WsPrivate = G(12);
    public static readonly Guid PlanLive = G(20), PlanArchived = G(21), PlanDeleted = G(22), PlanDraft = G(23),
        PlanOldColumn = G(24), PlanPrivateOnly = G(25);
    public static readonly Guid ObjLive = G(30), ObjOfArchivedPlan = G(31), ObjDeleted = G(32), ObjOfDeletedPlan = G(33);
    public static readonly Guid ClsLive = G(40), ClsDeleted = G(41), ClsOtherWorkspace = G(42);
    public static readonly Guid PA = G(50), PB = G(51), PC = G(52), PF = G(53), PDeleted = G(54), PPrivate = G(55);
    public static readonly Guid MA1 = G(60), MAGeneral = G(61), MADeleted = G(62), MB1 = G(63),
        MOfDeletedProject = G(64), MPrivate = G(65);
    public static readonly Guid IA1 = G(70), IA2 = G(71), IADeleted = G(72), IA4 = G(73), IS1 = G(74), IS2 = G(75),
        IS3 = G(76), IPrivate = G(77), IOfPrivateProject = G(78), IOfDeletedProject = G(79), IInPrivateWorkspace = G(80),
        IA5 = G(81), IA6 = G(82);
    public static readonly Guid S1 = G(90), SDeleted = G(91), SPrivate = G(92), SOfDeletedItem = G(93);
    public static readonly Guid TagAlpha = G(100), TagBeta = G(101), TagPrivate = G(102), TagGamma = G(103);

    /// <summary>Ids that no view may show in any column.</summary>
    public static readonly Guid[] HiddenIds =
    {
        WsPrivate, OuDeleted, PlanDeleted, PlanDraft, PlanOldColumn, PlanPrivateOnly, ObjDeleted, ClsDeleted,
        ClsOtherWorkspace, PDeleted, PPrivate, MADeleted, MOfDeletedProject, MPrivate, IADeleted, IPrivate,
        IOfPrivateProject, IOfDeletedProject, IInPrivateWorkspace, SDeleted, SPrivate, SOfDeletedItem, TagPrivate,
    };

    public static string Email(string user) => user + "@ku.test";

    private static Guid G(int n) => new($"00000000-0000-0000-0000-{n:D12}");

    public static async Task SeedAsync(SqlConnection c, DateTime today)
    {
        Task Row(string table, Dictionary<string, object?> v) => InsertAsync(c, table, v);
        var past = today.AddDays(-10);
        var future = today.AddDays(10);
        var endOfTime = new DateTime(4712, 12, 31);

        // ── Org units, people, HR mirror ─────────────────────────────────────
        await Row("OrgUnits", new() { ["Id"] = OuLive, ["Name"] = "RV1 Unit", ["Level"] = 2, ["IsDeleted"] = false });
        await Row("OrgUnits", new() { ["Id"] = OuDeleted, ["Name"] = "HIDDEN deleted unit", ["Level"] = 2, ["IsDeleted"] = true });

        Task User(string id, string first, string last, string? display = null, bool active = true, Guid? orgUnit = null) =>
            Row("AspNetUsers", new()
            {
                ["Id"] = id, ["UserName"] = Email(id), ["NormalizedUserName"] = Email(id).ToUpperInvariant(),
                ["Email"] = Email(id), ["NormalizedEmail"] = Email(id).ToUpperInvariant(), ["FirstName"] = first,
                ["LastName"] = last, ["DisplayName"] = display, ["IsActive"] = active, ["OrgUnitId"] = orgUnit,
                ["LoginProvider"] = "AzureAD", ["CreatedAt"] = today,
            });
        await User(Pm, "Paula", "Manager", orgUnit: OuLive);
        await User(Sponsor, "Sam", "Sponsor", display: "Sam Sponsor (display)", orgUnit: OuDeleted);
        await User(AddPm, "Adam", "Addpm");
        await User(Viewer, "Vera", "Viewer");
        await User(Team, "Tom", "Team");
        await User(Assignee, "Asha", "Assignee");
        await User(Inactive, "Ivan", "Inactive", active: false);
        await User(Creator, "Cleo", "Creator");
        await User(SubAssignee, "Sara", "Sub", display: "Sara & Co <sub>");
        await User(PrivatePm, "Pia", "Private");

        Task Hr(string empNo, string name, string position, string department, string email, DateTime? terminated, DateTime effectiveEnd) =>
            Row("ku_employee_info", new()
            {
                ["EmpNo"] = empNo, ["EmployeeName"] = name, ["Position"] = position, ["Department"] = department,
                ["EmailAddress"] = email, ["TerminationDate"] = terminated, ["EffectiveEndDate"] = effectiveEnd,
            });
        await Hr("E100", "Paula HR", "Lead", "Operations", Email(Pm), null, endOfTime);
        // Two rows for one person — the ended one first, its e-mail in capitals (matched without regard to case).
        await Hr("E201", "Asha Old", "Old position", "Old department", Email(Assignee).ToUpperInvariant(), new DateTime(2020, 1, 31), new DateTime(2020, 1, 31));
        await Hr("E202", "Asha HR", "Current position", "Projects", Email(Assignee), null, endOfTime);
        await Hr("E999", "Nobody", "None", "None", "nobody@ku.test", null, endOfTime);

        // ── Strategy: plans, links, objectives ────────────────────────────────
        Task Plan(Guid id, string name, int status, int startYear, bool deleted = false, bool draft = false, Guid? original = null) =>
            Row("StrategicPlans", new()
            {
                ["Id"] = id, ["OrgUnitId"] = OuLive, ["Name"] = name, ["StartYear"] = startYear, ["DurationYears"] = 5,
                ["Status"] = status, ["IsDeleted"] = deleted, ["IsDraft"] = draft, ["OriginalPlanId"] = original,
            });
        await Plan(PlanLive, "RV1 Plan live", 2, 2026);
        await Plan(PlanArchived, "RV1 Plan archived", 3, 2021);
        await Plan(PlanDeleted, "HIDDEN deleted plan", 2, 2026, deleted: true);
        await Plan(PlanDraft, "HIDDEN draft plan", 2, 2026, draft: true, original: PlanLive);
        await Plan(PlanOldColumn, "HIDDEN plan of the old workspace column", 0, 2026);
        await Plan(PlanPrivateOnly, "HIDDEN plan linked to a private workspace only", 0, 2026);

        // The inactive workspace names a plan in the old column only: no view may show it.
        await Row("Workspaces", new() { ["Id"] = WsPublic, ["Title"] = "RV1 Public workspace", ["IsActive"] = true, ["IsPrivate"] = false });
        await Row("Workspaces", new() { ["Id"] = WsInactive, ["Title"] = "RV1 Inactive workspace", ["IsActive"] = false, ["IsPrivate"] = false, ["StrategicPlanId"] = PlanOldColumn });
        await Row("Workspaces", new() { ["Id"] = WsPrivate, ["Title"] = "HIDDEN private workspace", ["IsActive"] = true, ["IsPrivate"] = true });

        var linked = new DateTime(2026, 12, 1, 9, 0, 0);
        foreach (var (ws, plan, n) in new[]
                 {
                     (WsPublic, PlanLive, 0), (WsPublic, PlanArchived, 1), (WsPublic, PlanDeleted, 2), (WsPublic, PlanDraft, 3),
                     (WsPrivate, PlanLive, 4), (WsPrivate, PlanPrivateOnly, 5),
                 })
            await Row("WorkspaceStrategicPlans", new() { ["WorkspaceId"] = ws, ["StrategicPlanId"] = plan, ["LinkedAt"] = linked.AddMinutes(n) });

        Task Objective(Guid id, string code, string statement, Guid plan, bool deleted = false) =>
            Row("StrategicObjectives", new()
            {
                ["Id"] = id, ["ObjectiveCode"] = code, ["Statement"] = statement, ["Description"] = statement,
                ["OrgUnitId"] = OuLive, ["StrategicPlanId"] = plan, ["IsDeleted"] = deleted, ["IsDraft"] = false,
            });
        await Objective(ObjLive, "SO-901", "RV1 Objective live", PlanLive);
        await Objective(ObjOfArchivedPlan, "SO-902", "RV1 Objective of the archived plan", PlanArchived);
        await Objective(ObjDeleted, "SO-903", "HIDDEN deleted objective", PlanLive, deleted: true);
        await Objective(ObjOfDeletedPlan, "SO-904", "RV1 Objective of the deleted plan", PlanDeleted);

        Task Classification(Guid id, Guid ws, string name, bool deleted = false) =>
            Row("WorkspaceProjectClassifications", new()
            {
                ["Id"] = id, ["WorkspaceId"] = ws, ["Name"] = name, ["NormalizedName"] = name.ToUpperInvariant(),
                ["SortOrder"] = 0, ["IsActive"] = true, ["IsDeleted"] = deleted,
            });
        await Classification(ClsLive, WsPublic, "RV1 Class live");
        await Classification(ClsDeleted, WsPublic, "HIDDEN deleted class", deleted: true);
        await Classification(ClsOtherWorkspace, WsInactive, "HIDDEN class of another workspace");

        // ── Projects and their people ─────────────────────────────────────────
        Task Project(Guid id, string code, string name, Guid ws, int type, int status, Guid? objective, string pm,
            Guid? owner = null, Guid? classification = null, bool deleted = false, DateTime? actualEnd = null) =>
            Row("Projects", new()
            {
                ["Id"] = id, ["ProjectCode"] = code, ["Name"] = name, ["Description"] = name + " description",
                ["WorkspaceId"] = ws, ["ProjectType"] = type, ["Status"] = status, ["StrategicObjectiveId"] = objective,
                ["Priority"] = 3, ["ProjectManagerUserId"] = pm, ["OwnerOrgUnitId"] = owner,
                ["PlannedStartDate"] = today.AddDays(-30), ["PlannedEndDate"] = today.AddDays(60),
                ["BaselinePlannedStartDate"] = today.AddDays(-30), ["BaselinePlannedEndDate"] = today.AddDays(50),
                ["ActualStartDate"] = today.AddDays(-29), ["ActualEndDate"] = actualEnd, ["Currency"] = "AED",
                ["IsBaselined"] = true, ["IsDeleted"] = deleted, ["InternalClassificationId"] = classification,
                ["CreatedAt"] = today.AddDays(-40),
            });
        await Project(PA, "PRJ-RV1-A", "RV1 Project A", WsPublic, 2, 2, ObjLive, Pm, OuLive, ClsLive);
        await Project(PB, "PRJ-RV1-B", "RV1 Project B", WsPublic, 2, 3, ObjOfArchivedPlan, Pm, OuDeleted, ClsDeleted);
        await Project(PC, "PRJ-RV1-C", "RV1 Project C", WsPublic, 1, 1, ObjDeleted, AddPm, classification: ClsOtherWorkspace);
        await Project(PF, "PRJ-RV1-F", "RV1 Project F", WsInactive, 2, 4, ObjOfDeletedPlan, Pm, actualEnd: today.AddDays(-1));
        await Project(PDeleted, "PRJ-HID-D", "HIDDEN deleted project", WsPublic, 1, 2, null, Pm, deleted: true);
        await Project(PPrivate, "PRJ-HID-E", "HIDDEN private project", WsPrivate, 1, 2, null, PrivatePm);

        foreach (var (project, user) in new[] { (PA, Sponsor), (PDeleted, Sponsor), (PPrivate, Sponsor) })
            await Row("ProjectSponsors", new() { ["ProjectId"] = project, ["UserId"] = user });
        foreach (var (project, user, role) in new[]
                 {
                     (PA, AddPm, 1), (PA, Viewer, 2), (PA, Team, 3), (PA, Pm, 2), (PPrivate, Team, 3), (PDeleted, Viewer, 2),
                 })
            await Row("ProjectMembers", new() { ["Id"] = Guid.NewGuid(), ["ProjectId"] = project, ["UserId"] = user, ["Role"] = role });

        // ── Milestones ───────────────────────────────────────────────────────
        Task Milestone(Guid id, string code, string name, Guid project, int? phase, int status, bool general = false,
            bool gate = false, bool key = false, bool deleted = false) =>
            Row("Milestones", new()
            {
                ["Id"] = id, ["MilestoneCode"] = code, ["Name"] = name, ["Description"] = name + " description",
                ["ProjectId"] = project, ["SequenceOrder"] = 1, ["PlannedStartDate"] = today.AddDays(-20),
                ["PlannedDueDate"] = today.AddDays(20), ["Phase"] = phase, ["Status"] = status,
                ["CompletionPercentage"] = 40m, ["IsGeneral"] = general, ["IsGate"] = gate, ["IsKeyMilestone"] = key,
                ["IsDeleted"] = deleted, ["CreatedAt"] = today.AddDays(-25),
            });
        await Milestone(MA1, "MS-RV1-A1", "RV1 Milestone A1", PA, 2, 2, gate: true, key: true);
        await Milestone(MAGeneral, "MS-RV1-AG", "General", PA, null, 1, general: true);
        await Milestone(MADeleted, "MS-HID-A2", "HIDDEN deleted milestone", PA, 1, 1, deleted: true);
        await Milestone(MB1, "MS-RV1-B1", "RV1 Milestone B1", PB, 3, 3);
        await Milestone(MOfDeletedProject, "MS-HID-D1", "HIDDEN milestone of a deleted project", PDeleted, 1, 1);
        await Milestone(MPrivate, "MS-HID-E1", "HIDDEN private milestone", PPrivate, 1, 1);

        // ── Action items ─────────────────────────────────────────────────────
        Task Item(Guid id, string code, string title, Guid ws, Guid? project, Guid? milestone, int status, DateTime due,
            bool deleted = false, DateTime? updatedAt = null, int source = 0, string? sourceReference = null, string? creator = Creator) =>
            Row("ActionItems", new()
            {
                ["Id"] = id, ["ActionId"] = code, ["Title"] = title, ["Description"] = title + " description",
                ["WorkspaceId"] = ws, ["ProjectId"] = project, ["MilestoneId"] = milestone, ["IsStandalone"] = project is null,
                ["Priority"] = 4, ["Status"] = status, ["StartDate"] = due.AddDays(-5), ["DueDate"] = due,
                ["Progress"] = 30, ["IsEscalated"] = status == 2, ["CreatedByUserId"] = creator,
                ["CreatedAt"] = today.AddDays(-15), ["UpdatedAt"] = updatedAt ?? today, ["IsDeleted"] = deleted,
                ["Source"] = source, ["SourceReference"] = sourceReference, ["SourceDate"] = source == 0 ? null : past,
            });
        await Item(IA1, "RV1-A1", "RV1 Item A1", WsPublic, PA, MA1, 2, past, source: 1, sourceReference: "Board 7");
        await Item(IA2, "RV1-A2", "RV1 Item A2", WsPublic, PA, MADeleted, 4, past);
        await Item(IADeleted, "HID-A3", "HIDDEN deleted item", WsPublic, PA, MA1, 1, future, deleted: true);
        await Item(IA4, "RV1-A4", "RV1 Item A4 (milestone of a private project)", WsPublic, PA, MPrivate, 1, future);
        // Status Overdue with a later due date, and a milestone of another (public) project: shown without it.
        await Item(IA5, "RV1-A5", "RV1 Item A5", WsPublic, PA, MB1, 5, future);
        // Due today: not overdue (the rule is "before today").
        await Item(IA6, "RV1-A6", "RV1 Item A6", WsPublic, PA, null, 1, today);
        await Item(IS1, "RV1-S1", "RV1 Standalone S1", WsPublic, null, null, 5, future);
        await Item(IS2, "RV1-S2", "RV1 Standalone S2", WsPublic, null, null, 1, future, updatedAt: new DateTime(1, 1, 1));
        await Item(IS3, "RV1-S3", "RV1 Standalone S3", WsPublic, null, null, 6, past, creator: null);
        await Item(IPrivate, "HID-P1", "HIDDEN private item", WsPrivate, null, null, 1, future);
        await Item(IOfPrivateProject, "HID-E1", "HIDDEN item of a private project", WsPrivate, PPrivate, MPrivate, 1, future);
        await Item(IOfDeletedProject, "HID-D1", "HIDDEN item of a deleted project", WsPublic, PDeleted, MOfDeletedProject, 1, future);
        await Item(IInPrivateWorkspace, "HID-X1", "HIDDEN item in a private workspace under a public project", WsPrivate, PA, null, 2, past);

        foreach (var (item, user) in new[]
                 {
                     (IA1, Assignee), (IA1, Inactive), (IS1, Team), (IPrivate, Team), (IOfPrivateProject, Pm),
                     (IOfDeletedProject, Team), (IInPrivateWorkspace, Team), (IADeleted, Team),
                 })
            await Row("ActionItemAssignees", new() { ["ActionItemId"] = item, ["UserId"] = user });

        Task Tag(Guid id, Guid ws, string name) =>
            Row("Tags", new() { ["Id"] = id, ["WorkspaceId"] = ws, ["Name"] = name, ["NormalizedName"] = name.ToUpperInvariant() });
        await Tag(TagAlpha, WsPublic, "alpha");
        await Tag(TagBeta, WsPublic, "beta & co");
        await Tag(TagPrivate, WsPrivate, "HIDDEN private tag");
        // Text that looks like an XML reference must come back as written.
        await Tag(TagGamma, WsPublic, "gamma &lt; <delta>");
        // The private workspace's tag on a public item (another workspace's tag): never shown.
        foreach (var (item, tag) in new[] { (IA1, TagBeta), (IA1, TagGamma), (IA1, TagAlpha), (IA1, TagPrivate), (IPrivate, TagPrivate) })
            await Row("ActionItemTags", new() { ["ActionItemId"] = item, ["TagId"] = tag });

        Task SubItem(Guid id, Guid item, string title, bool done = false, bool deleted = false) =>
            Row("ActionItemSubItems", new()
            {
                ["Id"] = id, ["ActionItemId"] = item, ["Title"] = title, ["Description"] = title + " description",
                ["StartDate"] = today.AddDays(-3), ["EndDate"] = today.AddDays(3), ["SortOrder"] = 1, ["IsDone"] = done,
                ["DoneAt"] = done ? today : null, ["DoneByUserId"] = done ? SubAssignee : null, ["IsDeleted"] = deleted,
                ["DeletedWithParent"] = false, ["CreatedAt"] = today.AddDays(-4),
            });
        await SubItem(S1, IA1, "RV1 Sub-item 1", done: true);
        await SubItem(SDeleted, IA1, "HIDDEN deleted sub-item", deleted: true);
        await SubItem(SPrivate, IPrivate, "HIDDEN private sub-item");
        await SubItem(SOfDeletedItem, IADeleted, "HIDDEN sub-item of a deleted item");
        foreach (var (sub, user) in new[] { (S1, SubAssignee), (S1, Pm), (SPrivate, Team), (SDeleted, Team), (SOfDeletedItem, Team) })
            await Row("ActionItemSubItemAssignees", new() { ["SubItemId"] = sub, ["UserId"] = user });
    }
}
