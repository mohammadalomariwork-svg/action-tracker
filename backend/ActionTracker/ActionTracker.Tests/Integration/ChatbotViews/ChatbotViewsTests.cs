using System.ComponentModel;
using System.Reflection;
using System.Text.RegularExpressions;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Xunit;
using static ActionTracker.Tests.Integration.ChatbotViews.ChatbotViewsDb;
using static ActionTracker.Tests.Integration.ChatbotViews.ChatbotViewsSeed;

namespace ActionTracker.Tests.Integration.ChatbotViews;

/// <summary>
/// One LocalDB database for <see cref="ChatbotViewsTests"/>: the HR mirror's stand-in, the migrations up to
/// the one before RV-1, the seed, then RV-1 and every later migration over the data.
/// </summary>
public sealed class ChatbotViewsWorld : IAsyncLifetime
{
    public string Cs { get; private set; } = "";
    public DateTime Today { get; } = DateTime.UtcNow.Date;

    public async Task InitializeAsync()
    {
        Cs = await CreateAsync("World");
        await using (var c = await OpenAsync(Cs)) await CreateHrMirrorAsync(c);
        await MigrateAsync(Cs, Previous);
        await using (var c = await OpenAsync(Cs)) await SeedAsync(c, Today);
        await MigrateAsync(Cs);
    }

    public Task DisposeAsync() => DropAsync(Cs);
}

/// <summary>
/// WO-2026-15 RV-1 — the chatbot views on SQL Server (LocalDB at compatibility level 130): their columns,
/// that no record of a private workspace and no soft-deleted record appears (also through a join), that each
/// public record appears exactly once, counts equal rows, the stored open / overdue rule, the HR match and
/// the code names against the C# enums.
/// </summary>
public class ChatbotViewsTests : IClassFixture<ChatbotViewsWorld>
{
    private readonly ChatbotViewsWorld _world;

    public ChatbotViewsTests(ChatbotViewsWorld world) => _world = world;

    /// <summary>The columns agreed in the plan (owner, 2026-12-10), in order.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> ExpectedColumns = new Dictionary<string, string[]>
    {
        ["vw_CodeNames"] = new[] { "CodeSet", "Code", "Name" },
        ["vw_Users"] = new[]
        {
            "UserId", "UserName", "DisplayName", "Email", "IsActive", "OrgUnitId", "OrgUnitName",
            "EmployeeNumber", "EmployeeName", "Position", "Department", "HrMatchCount",
        },
        ["vw_Projects"] = new[]
        {
            "ProjectId", "ProjectCode", "ProjectName", "Description", "StatusCode", "StatusName", "PriorityCode",
            "PriorityName", "GlobalClassificationCode", "GlobalClassificationName", "InternalClassificationId",
            "InternalClassificationName", "WorkspaceId", "WorkspaceName", "WorkspaceIsActive", "OwnerOrgUnitId",
            "OwnerOrgUnitName", "PlannedStartDate", "PlannedEndDate", "BaselineStartDate", "BaselineEndDate",
            "ActualStartDate", "ActualEndDate", "LeadPmUserId", "LeadPmUserName", "LeadPmDisplayName", "LeadPmEmail",
            "LeadPmEmployeeNumber", "StrategicObjectiveId", "StrategicObjectiveCode", "StrategicObjectiveStatement",
            "StrategicPlanId", "StrategicPlanName", "StrategicPlanStatusCode", "StrategicPlanStatusName",
            "StrategicPlanIsArchived", "MilestonesTotal", "MilestonesCompleted", "ActionItemsTotal", "ActionItemsDone",
            "ActionItemsOpen", "ActionItemsOverdue", "CreatedAt", "UpdatedAt",
        },
        ["vw_ProjectPeople"] = new[]
        {
            "ProjectId", "ProjectCode", "ProjectName", "RoleKey", "RoleName", "ProjectMemberRoleCode",
            "UserId", "UserName", "DisplayName", "Email", "EmployeeNumber", "IsActive",
        },
        ["vw_Milestones"] = new[]
        {
            "MilestoneId", "MilestoneCode", "MilestoneName", "Description", "ProjectId", "ProjectCode", "ProjectName",
            "WorkspaceId", "WorkspaceName", "SequenceOrder", "PhaseCode", "PhaseName", "StatusCode", "StatusName",
            "PlannedStartDate", "PlannedDueDate", "BaselineStartDate", "BaselineDueDate", "ActualCompletionDate",
            "CompletionPercentage", "IsDeadlineFixed", "IsGate", "IsKeyMilestone", "IsGeneral", "CreatedAt", "UpdatedAt",
        },
        ["vw_ActionItems"] = new[]
        {
            "ActionItemId", "ActionCode", "Title", "Description", "StatusCode", "StatusName", "PriorityCode",
            "PriorityName", "IsOpen", "IsOverdue", "WorkspaceId", "WorkspaceName", "IsStandalone", "ProjectId",
            "ProjectCode", "ProjectName", "MilestoneId", "MilestoneCode", "MilestoneName", "PlannedStartDate",
            "PlannedEndDate", "BaselineStartDate", "BaselineEndDate", "ActualStartDate", "ActualEndDate", "Progress",
            "IsEscalated", "SourceCode", "SourceName", "SourceReference", "SourceDate", "CreatedByUserId",
            "CreatedByUserName", "CreatedByDisplayName", "CreatedByEmail", "CreatedByEmployeeNumber", "Tags",
            "SubItemsTotal", "SubItemsDone", "AssigneeCount", "CreatedAt", "UpdatedAt",
        },
        ["vw_ActionItemAssignees"] = new[]
        {
            "ActionItemId", "ActionCode", "ActionTitle", "WorkspaceId", "ProjectId", "ProjectCode",
            "UserId", "UserName", "DisplayName", "Email", "EmployeeNumber", "IsActive",
        },
        ["vw_ActionItemSubItems"] = new[]
        {
            "SubItemId", "ActionItemId", "ActionCode", "ActionTitle", "ProjectId", "ProjectCode", "Title", "Description",
            "StartDate", "EndDate", "SortOrder", "IsDone", "DoneAt", "DoneByUserId", "DoneByDisplayName", "Assignees",
            "AssigneeCount", "CreatedAt", "UpdatedAt",
        },
        ["vw_WorkspaceStrategies"] = new[]
        {
            "WorkspaceId", "WorkspaceName", "WorkspaceIsActive", "StrategicPlanId", "StrategicPlanName", "PlanOrgUnitId",
            "PlanOrgUnitName", "StartYear", "EndYear", "StatusCode", "StatusName", "IsArchived", "LinkedAt",
        },
    };

    /// <summary>vw_Users' columns with their types — the same with or without the HR mirror.</summary>
    public static readonly string[] UserColumnTypes =
    {
        "UserId:nvarchar:900:0:0", "UserName:nvarchar:512:0:0", "DisplayName:nvarchar:-1:0:0", "Email:nvarchar:512:0:0",
        "IsActive:bit:1:1:0", "OrgUnitId:uniqueidentifier:16:0:0", "OrgUnitName:nvarchar:400:0:0",
        "EmployeeNumber:nvarchar:510:0:0", "EmployeeName:nvarchar:8000:0:0", "Position:nvarchar:1920:0:0",
        "Department:nvarchar:1920:0:0", "HrMatchCount:int:4:10:0",
    };

    /// <summary>Each code set of vw_CodeNames and the C# enum it names.</summary>
    public static readonly IReadOnlyDictionary<string, Type> CodeSets = new Dictionary<string, Type>
    {
        ["ActionStatus"] = typeof(ActionStatus),
        ["ActionPriority"] = typeof(ActionPriority),
        ["ActionSource"] = typeof(ActionSource),
        ["ProjectStatus"] = typeof(ProjectStatus),
        ["ProjectType"] = typeof(ProjectType),
        ["ProjectPhase"] = typeof(ProjectPhase),
        ["MilestoneStatus"] = typeof(MilestoneStatus),
        ["ProjectMemberRole"] = typeof(ProjectMemberRole),
        ["StrategicPlanStatus"] = typeof(StrategicPlanStatus),
    };

    private async Task<List<Dictionary<string, object?>>> View(string view, string where = "")
    {
        await using var c = await OpenAsync(_world.Cs);
        return await RowsAsync(c, $"SELECT * FROM chatbot.{view} {where}");
    }

    private static Guid? Id(Dictionary<string, object?> row, string column) => row[column] as Guid?;

    /// <summary>Some columns of a row as one text, "null" for an empty value.</summary>
    private static string Vals(Dictionary<string, object?> row, params string[] columns) =>
        string.Join("|", columns.Select(c => row[c]?.ToString() ?? "null"));

    // ── Columns and shape ────────────────────────────────────────────────────

    [Fact]
    public async Task The_schema_holds_exactly_the_nine_views_with_the_agreed_columns_not_schema_bound()
    {
        await using var c = await OpenAsync(_world.Cs);
        var views = (await RowsAsync(c,
                "SELECT o.name, o.type, m.is_schema_bound FROM sys.objects o LEFT JOIN sys.sql_modules m ON m.object_id = o.object_id " +
                "WHERE o.schema_id = SCHEMA_ID(N'chatbot') ORDER BY o.name"))
            .Select(r => $"{r["name"]}:{((string)r["type"]!).Trim()}:{r["is_schema_bound"]}").ToList();
        views.Should().BeEquivalentTo(Views.Select(v => $"{v}:V:False"));

        foreach (var view in Views)
            (await ColumnsAsync(c, view)).Select(d => d.Split(':')[0])
                .Should().Equal(ExpectedColumns[view], view);
        (await ColumnsAsync(c, "vw_Users")).Should().Equal(UserColumnTypes);
    }

    // ── Left out: private workspaces and soft-deleted records ────────────────

    [Fact]
    public async Task No_view_shows_a_record_of_a_private_workspace_or_a_soft_deleted_record_in_any_column()
    {
        var hidden = HiddenIds.ToHashSet();
        foreach (var view in Views)
        {
            var rows = await View(view);
            rows.Should().NotBeEmpty(view);
            foreach (var row in rows)
            foreach (var (column, value) in row)
            {
                if (value is Guid g)
                    hidden.Should().NotContain(g, $"{view}.{column}");
                if (value is string s)
                {
                    s.Should().NotContain(HiddenMark, $"{view}.{column}");
                    s.Should().NotContain(HiddenCode, $"{view}.{column}");
                }
            }
        }
    }

    [Fact]
    public async Task Each_public_record_appears_exactly_once_in_its_view()
    {
        (await View("vw_Projects")).Select(r => Id(r, "ProjectId")).Should().BeEquivalentTo(new Guid?[] { PA, PB, PC, PF });
        (await View("vw_Milestones")).Select(r => Id(r, "MilestoneId")).Should().BeEquivalentTo(new Guid?[] { MA1, MAGeneral, MB1 });
        (await View("vw_ActionItems")).Select(r => Id(r, "ActionItemId"))
            .Should().BeEquivalentTo(new Guid?[] { IA1, IA2, IA4, IA5, IA6, IS1, IS2, IS3 });
        (await View("vw_ActionItemSubItems")).Select(r => Id(r, "SubItemId")).Should().BeEquivalentTo(new Guid?[] { S1 });
        (await View("vw_ActionItemAssignees")).Select(r => $"{r["ActionItemId"]}|{r["UserId"]}")
            .Should().BeEquivalentTo($"{IA1}|{Assignee}", $"{IA1}|{Inactive}", $"{IS1}|{Team}");
        (await View("vw_ProjectPeople")).Select(r => $"{r["ProjectId"]}|{r["UserId"]}|{r["RoleKey"]}")
            .Should().BeEquivalentTo(
                $"{PA}|{Pm}|LeadProjectManager", $"{PA}|{Sponsor}|Sponsor", $"{PA}|{AddPm}|ProjectManager",
                $"{PA}|{Viewer}|Viewer", $"{PA}|{Team}|TeamMember", $"{PA}|{Pm}|Viewer",
                $"{PB}|{Pm}|LeadProjectManager", $"{PC}|{AddPm}|LeadProjectManager", $"{PF}|{Pm}|LeadProjectManager");
        (await View("vw_WorkspaceStrategies")).Select(r => $"{r["WorkspaceId"]}|{r["StrategicPlanId"]}")
            .Should().BeEquivalentTo($"{WsPublic}|{PlanLive}", $"{WsPublic}|{PlanArchived}");

        var users = (await View("vw_Users")).Select(r => (string)r["UserId"]!).ToList();
        users.Should().OnlyHaveUniqueItems();
        users.Should().Contain(Users);
    }

    [Fact]
    public async Task A_linked_record_that_is_deleted_or_of_another_workspace_shows_as_empty()
    {
        var projects = (await View("vw_Projects")).ToDictionary(r => Id(r, "ProjectId")!.Value);

        var a = projects[PA];
        a["InternalClassificationName"].Should().Be("RV1 Class live");
        a["OwnerOrgUnitName"].Should().Be("RV1 Unit");
        a["StrategicObjectiveCode"].Should().Be("SO-901");
        a["StrategicPlanId"].Should().Be(PlanLive);
        a["StrategicPlanStatusName"].Should().Be("Approved");
        a["StrategicPlanIsArchived"].Should().Be(false);
        a["WorkspaceIsActive"].Should().Be(true);

        var b = projects[PB];
        b["InternalClassificationId"].Should().BeNull("its classification is soft-deleted");
        b["InternalClassificationName"].Should().BeNull();
        b["OwnerOrgUnitId"].Should().BeNull("its owner org unit is soft-deleted");
        b["OwnerOrgUnitName"].Should().BeNull();
        b["StrategicPlanId"].Should().Be(PlanArchived);
        b["StrategicPlanIsArchived"].Should().Be(true, "an archived plan keeps its projects");
        b["StrategicPlanStatusName"].Should().Be("Archived");

        var cProject = projects[PC];
        cProject["InternalClassificationId"].Should().BeNull("the classification belongs to another workspace");
        cProject["StrategicObjectiveId"].Should().BeNull("its objective is soft-deleted");
        cProject["StrategicPlanId"].Should().BeNull();
        cProject["StrategicPlanIsArchived"].Should().BeNull();

        var f = projects[PF];
        f["StrategicObjectiveCode"].Should().Be("SO-904");
        f["StrategicPlanId"].Should().BeNull("the objective's plan is soft-deleted");
        f["WorkspaceIsActive"].Should().Be(false, "inactive workspaces are kept, marked");

        var items = (await View("vw_ActionItems")).ToDictionary(r => Id(r, "ActionItemId")!.Value);
        items[IA1]["MilestoneCode"].Should().Be("MS-RV1-A1");
        items[IA2]["MilestoneId"].Should().BeNull("its milestone is soft-deleted");
        items[IA4]["MilestoneId"].Should().BeNull("its milestone belongs to a private project");
        items[IA5]["MilestoneId"].Should().BeNull("its milestone belongs to another project");
        items[IS1]["ProjectId"].Should().BeNull();
        items[IS1]["IsStandalone"].Should().Be(true);

        var sponsor = (await View("vw_Users", $"WHERE UserId = N'{Sponsor}'")).Single();
        sponsor["OrgUnitId"].Should().BeNull("the user's org unit is soft-deleted");
    }

    // ── Counts, rules, names ─────────────────────────────────────────────────

    [Fact]
    public async Task Project_counts_equal_the_rows_of_the_milestone_and_action_item_views()
    {
        var milestones = await View("vw_Milestones");
        var items = await View("vw_ActionItems");
        foreach (var p in await View("vw_Projects"))
        {
            var id = Id(p, "ProjectId");
            var mine = items.Where(i => Id(i, "ProjectId") == id).ToList();
            var ms = milestones.Where(m => Id(m, "ProjectId") == id).ToList();
            p["MilestonesTotal"].Should().Be(ms.Count);
            p["MilestonesCompleted"].Should().Be(ms.Count(m => (int)m["StatusCode"]! == 3));
            p["ActionItemsTotal"].Should().Be(mine.Count);
            p["ActionItemsDone"].Should().Be(mine.Count(i => (int)i["StatusCode"]! == 4));
            p["ActionItemsOpen"].Should().Be(mine.Count(i => (bool)i["IsOpen"]!));
            p["ActionItemsOverdue"].Should().Be(mine.Count(i => (bool)i["IsOverdue"]!));
        }

        // By hand: project A holds A1 (open, overdue), A2 (done), A4 (open), A5 (open, status Overdue) and A6
        // (open, due today: not overdue); its deleted item and the item in a private workspace are not counted.
        // Its milestones: A1 and General (the deleted one is not).
        var a = (await View("vw_Projects", $"WHERE ProjectId = '{PA}'")).Single();
        Vals(a, "ActionItemsTotal", "ActionItemsDone", "ActionItemsOpen", "ActionItemsOverdue").Should().Be("5|1|4|2");
        Vals(a, "MilestonesTotal", "MilestonesCompleted").Should().Be("2|0");
        Vals((await View("vw_Projects", $"WHERE ProjectId = '{PB}'")).Single(), "MilestonesTotal", "MilestonesCompleted")
            .Should().Be("1|1");

        var assignees = await View("vw_ActionItemAssignees");
        var subItems = await View("vw_ActionItemSubItems");
        foreach (var i in items)
        {
            var id = Id(i, "ActionItemId");
            i["AssigneeCount"].Should().Be(assignees.Count(x => Id(x, "ActionItemId") == id));
            i["SubItemsTotal"].Should().Be(subItems.Count(s => Id(s, "ActionItemId") == id));
            i["SubItemsDone"].Should().Be(subItems.Count(s => Id(s, "ActionItemId") == id && (bool)s["IsDone"]!));
        }
        var s1 = subItems.Single();
        s1["AssigneeCount"].Should().Be(((string)s1["Assignees"]!).Split("; ").Length);
    }

    [Fact]
    public async Task IsOpen_and_IsOverdue_are_the_applications_stored_rule()
    {
        var items = await View("vw_ActionItems");
        items.Should().HaveCount(8);
        foreach (var i in items)
        {
            var status = (ActionStatus)(int)i["StatusCode"]!;
            var due = (DateTime)i["PlannedEndDate"]!;
            i["IsOpen"].Should().Be(ActionItemRules.IsOpen(status), $"{i["ActionCode"]}");
            i["IsOverdue"].Should().Be(ActionItemRules.IsOverdue(status, due, _world.Today), $"{i["ActionCode"]}");
        }
        // The seed covers each branch: in progress and past (overdue), done and past (not), to do and future
        // (open, not overdue), status Overdue and future (overdue), to do and due today (not overdue), deferred
        // and past (not open).
        items.Select(i => $"{i["ActionCode"]}:{i["IsOpen"]}:{i["IsOverdue"]}").Should().BeEquivalentTo(
            "RV1-A1:True:True", "RV1-A2:False:False", "RV1-A4:True:False", "RV1-A5:True:True", "RV1-A6:True:False",
            "RV1-S1:True:True", "RV1-S2:True:False", "RV1-S3:False:False");
    }

    [Fact]
    public async Task HR_columns_come_from_one_matching_row_and_HrMatchCount_counts_the_matches()
    {
        var users = (await View("vw_Users")).ToDictionary(r => (string)r["UserId"]!);

        var pm = users[Pm];
        Vals(pm, "EmployeeNumber", "EmployeeName", "Position", "Department", "HrMatchCount")
            .Should().Be("E100|Paula HR|Lead|Operations|1");
        pm["DisplayName"].Should().Be("Paula Manager", "no display name: first and last name");
        pm["OrgUnitName"].Should().Be("RV1 Unit");

        // Two rows match (one in capitals, ended): the one not terminated is used, and both are counted.
        var assignee = users[Assignee];
        Vals(assignee, "EmployeeNumber", "Position", "Department", "HrMatchCount")
            .Should().Be("E202|Current position|Projects|2");

        var sponsor = users[Sponsor];
        Vals(sponsor, "EmployeeNumber", "EmployeeName", "Position", "Department", "HrMatchCount")
            .Should().Be("null|null|null|null|0");
        sponsor["DisplayName"].Should().Be("Sam Sponsor (display)");
        users[Inactive]["IsActive"].Should().Be(false);

        (await View("vw_Projects", $"WHERE ProjectId = '{PA}'")).Single()["LeadPmEmployeeNumber"].Should().Be("E100");
        (await View("vw_ActionItemAssignees", $"WHERE UserId = N'{Assignee}'")).Single()["EmployeeNumber"].Should().Be("E202");
        (await View("vw_ProjectPeople", $"WHERE UserId = N'{Pm}' AND RoleKey = N'LeadProjectManager' AND ProjectId = '{PA}'"))
            .Single()["EmployeeNumber"].Should().Be("E100");
    }

    [Theory]
    [InlineData("SET QUOTED_IDENTIFIER ON; SET ARITHABORT ON;")]
    [InlineData("SET QUOTED_IDENTIFIER OFF; SET ARITHABORT OFF;")]
    public async Task Tags_and_sub_item_assignees_are_one_text_whatever_the_session_settings(string settings)
    {
        // sqlcmd without -I reads with QUOTED_IDENTIFIER OFF, where SQL Server refuses XML methods: the lists
        // use none, and '&', '<', '>' and text that looks like an XML reference come back as written.
        await using var c = await OpenAsync(_world.Cs);
        await ExecAsync(c, settings);
        (await ScalarAsync(c, $"SELECT Tags FROM chatbot.vw_ActionItems WHERE ActionItemId = '{IA1}'"))
            .Should().Be("alpha; beta & co; gamma &lt; <delta>", "only the item's own workspace's tags, by name");
        (await ScalarAsync(c, $"SELECT Tags FROM chatbot.vw_ActionItems WHERE ActionItemId = '{IS1}'")).Should().BeNull();
        (await ScalarAsync(c, $"SELECT Assignees FROM chatbot.vw_ActionItemSubItems WHERE SubItemId = '{S1}'"))
            .Should().Be($"Paula Manager <{Email(Pm)}>; Sara & Co <sub> <{Email(SubAssignee)}>");
        (await ScalarAsync(c, $"SELECT DoneByDisplayName FROM chatbot.vw_ActionItemSubItems WHERE SubItemId = '{S1}'"))
            .Should().Be("Sara & Co <sub>");
    }

    [Fact]
    public async Task Names_and_other_columns_read_as_stored()
    {
        var a1 = (await View("vw_ActionItems", $"WHERE ActionItemId = '{IA1}'")).Single();
        Vals(a1, "StatusName", "PriorityName", "SourceName", "SourceReference")
            .Should().Be("In Progress|Critical|Meeting|Board 7");
        a1["CreatedByDisplayName"].Should().Be("Cleo Creator");
        a1["CreatedByEmployeeNumber"].Should().BeNull();
        a1["IsEscalated"].Should().Be(true);
        (await View("vw_ActionItems", $"WHERE ActionItemId = '{IS3}'")).Single()["CreatedByUserId"].Should().BeNull();

        (await View("vw_ActionItems", $"WHERE ActionItemId = '{IS2}'")).Single()["UpdatedAt"]
            .Should().BeNull("0001-01-01 (items created as Done) is shown empty");
        (await View("vw_ActionItems", $"WHERE ActionItemId = '{IS1}'")).Single()["UpdatedAt"].Should().NotBeNull();

        var a = (await View("vw_Projects", $"WHERE ProjectId = '{PA}'")).Single();
        Vals(a, "StatusName", "PriorityName", "GlobalClassificationName", "LeadPmDisplayName")
            .Should().Be("Active|High|Strategic|Paula Manager");

        var ms = (await View("vw_Milestones")).ToDictionary(r => Id(r, "MilestoneId")!.Value);
        Vals(ms[MA1], "PhaseName", "StatusName", "IsGate", "IsKeyMilestone").Should().Be("Planning|In Progress|True|True");
        Vals(ms[MAGeneral], "PhaseCode", "PhaseName", "IsGeneral").Should().Be("null|null|True");

        foreach (var person in await View("vw_ProjectPeople"))
        {
            if (person["ProjectMemberRoleCode"] is int role)
            {
                person["RoleKey"].Should().Be(((ProjectMemberRole)role).ToString());
                person["RoleName"].Should().Be(ScreenName((ProjectMemberRole)role));
            }
            else
            {
                person["RoleName"].Should().Be(person["RoleKey"] switch
                {
                    "LeadProjectManager" => "Lead project manager",
                    "Sponsor" => "Sponsor",
                    _ => "(unexpected key)",
                });
            }
        }

        var strategies = (await View("vw_WorkspaceStrategies")).ToDictionary(r => Id(r, "StrategicPlanId")!.Value);
        Vals(strategies[PlanArchived], "IsArchived", "StatusName", "StartYear", "EndYear").Should().Be("True|Archived|2021|2025");
        Vals(strategies[PlanLive], "IsArchived", "StatusName", "PlanOrgUnitName", "EndYear").Should().Be("False|Approved|RV1 Unit|2030");
    }

    // ── Code names = the screens' texts of the C# enums ──────────────────────

    /// <summary>
    /// The name a view gives an enum member: its <c>[Description]</c> (what the screens show); a member
    /// without one (StrategicPlanStatus) gets its C# name in sentence case — "PendingApproval" →
    /// "Pending approval", the strategy screens' and <c>DashboardAnalyticsService.PlanStatusLabel</c>'s text.
    /// </summary>
    public static string ScreenName(Enum value)
    {
        var description = value.GetType().GetField(value.ToString())?.GetCustomAttribute<DescriptionAttribute>()?.Description;
        if (description is not null) return description;
        var words = Regex.Replace(value.ToString(), "(?<=[a-z0-9])(?=[A-Z])", " ");
        return words[..1] + words[1..].ToLowerInvariant();
    }

    /// <summary>Every difference between an enum and the rows a view gives its code set (empty = equal).</summary>
    public static List<string> Differences(Type enumType, IEnumerable<(int Code, string Name)> rows)
    {
        var expected = Enum.GetValues(enumType).Cast<Enum>()
            .ToDictionary(v => Convert.ToInt32(v), v => $"{v} = \"{ScreenName(v)}\"");
        var actual = rows.ToDictionary(r => r.Code, r => r.Name);
        var problems = new List<string>();
        foreach (var (code, member) in expected)
        {
            if (!actual.TryGetValue(code, out var name)) problems.Add($"{enumType.Name} {code} ({member}) is not named by the view");
            else if ($"{Enum.ToObject(enumType, code)} = \"{name}\"" != member) problems.Add($"{enumType.Name} {code}: view says \"{name}\", expected {member}");
        }
        foreach (var code in actual.Keys.Where(k => !expected.ContainsKey(k)))
            problems.Add($"{enumType.Name} {code} (\"{actual[code]}\") is in the view but not in the enum");
        return problems;
    }

    [Fact]
    public async Task vw_CodeNames_names_every_member_of_each_enum_with_the_screens_text_and_nothing_else()
    {
        var rows = await View("vw_CodeNames");
        rows.Select(r => (string)r["CodeSet"]!).Distinct().Should().BeEquivalentTo(CodeSets.Keys,
            "every code set the views use is mapped to its C# enum here");
        rows.Select(r => $"{r["CodeSet"]}|{r["Code"]}").Should().OnlyHaveUniqueItems();

        foreach (var (set, type) in CodeSets)
        {
            type.Name.Should().Be(set, "a code set is named after its enum");
            Differences(type, rows.Where(r => (string)r["CodeSet"]! == set).Select(r => ((int)r["Code"]!, (string)r["Name"]!)))
                .Should().BeEmpty();
        }
    }

    private enum ProbeStatus { [Description("First")] First = 1, SecondValue = 2, AddedLater = 3 }

    [Fact]
    public void The_enum_comparison_fails_when_an_enum_gains_a_value_the_view_does_not_name()
    {
        // As if ProbeStatus.AddedLater had just been added to the enum and not to vw_CodeNames.
        Differences(typeof(ProbeStatus), new[] { (1, "First"), (2, "Second value") })
            .Should().ContainSingle().Which.Should().Contain("3 (AddedLater = \"Added later\") is not named by the view");
        Differences(typeof(ProbeStatus), new[] { (1, "First"), (2, "Second Value"), (3, "Added later") })
            .Should().ContainSingle().Which.Should().Contain("view says \"Second Value\"");
        Differences(typeof(ProbeStatus), new[] { (1, "First"), (2, "Second value"), (3, "Added later"), (4, "Gone") })
            .Should().ContainSingle().Which.Should().Contain("is in the view but not in the enum");
        Differences(typeof(ProbeStatus), new[] { (1, "First"), (2, "Second value"), (3, "Added later") }).Should().BeEmpty();
    }
}
