using System.Security.Cryptography;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.UserManagement.DTOs;
using ActionTracker.Application.Features.UserManagement.Interfaces;
using ActionTracker.Domain.Constants;
using ActionTracker.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tools.DemoData;

/// <summary>A department (or the office itself) of the demo story.</summary>
public sealed class DemoDept(string key, string name, string code, string shortName)
{
    public string Key { get; } = key;
    public string Name { get; } = name;
    public string Code { get; } = code;
    public string ShortName { get; } = shortName;
    public Guid UnitId { get; set; }
    public Guid WorkspaceId { get; set; }
    public DemoUser Head { get; set; } = null!;
    public List<DemoUser> Pms { get; } = [];
    public List<DemoUser> Members { get; } = [];
    public List<Guid> Classifications { get; } = [];
    public List<Guid> Objectives { get; } = [];
    public override string ToString() => Name;
}

/// <summary>
/// DEMO-1: the story, written through the API as the demo people. Every step is a route the screens use,
/// called as the person who would press the button; only the dates the API stamps with "now" are moved
/// back afterwards (<see cref="DemoBackdating"/>, D1–D9).
/// </summary>
public sealed partial class DemoLoader
{
    private readonly DemoApiFactory _factory;
    private readonly DemoApi _api;
    private readonly DemoClock _clock;
    private readonly Random _random = new(20261223);
    private readonly Action<string> _log;

    public DemoLoader(DemoApiFactory factory, DemoApi api, DemoClock clock, Action<string> log)
    {
        _factory = factory;
        _api = api;
        _clock = clock;
        _log = log;
    }

    public static async Task<DemoClock> ClockAsync(DemoApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var calendar = await scope.ServiceProvider.GetRequiredService<IWorkCalendarService>().GetDefaultAsync();
        return new DemoClock(calendar);
    }

    // ── People ───────────────────────────────────────────────────────────────

    public DemoUser Admin { get; } = new("admin1", "DEMO — Admin 1", "demo.admin1@demo.invalid", AppRoles.Admin);
    public DemoUser Vp { get; } = new("vp1", "DEMO — VP 1", "demo.vp1@demo.invalid", AppRoles.VP);
    public DemoUser Assistant { get; } = new("assistant1", "DEMO — Executive assistant 1", "demo.assistant1@demo.invalid", AppRoles.TeamMember);
    public DemoUser StrategyLead { get; } = new("strategy1", "DEMO — Strategy lead 1", "demo.strategy1@demo.invalid", AppRoles.TeamMember);
    public List<DemoUser> Heads { get; } = Enumerable.Range(1, 4)
        .Select(n => new DemoUser($"head{n}", $"DEMO — Department head {n}", $"demo.head{n}@demo.invalid", AppRoles.ProjectSponsor)).ToList();
    public List<DemoUser> Pms { get; } = Enumerable.Range(1, 6)
        .Select(n => new DemoUser($"pm{n}", $"DEMO — Project manager {n}", $"demo.pm{n}@demo.invalid", AppRoles.ProjectManager)).ToList();
    public List<DemoUser> Members { get; } = Enumerable.Range(1, 8)
        .Select(n => new DemoUser($"member{n}", $"DEMO — Team member {n}", $"demo.member{n}@demo.invalid", AppRoles.TeamMember)).ToList();

    public IEnumerable<DemoUser> Everyone =>
        new[] { Admin, Vp, Assistant, StrategyLead }.Concat(Heads).Concat(Pms).Concat(Members);

    /// <summary>The two passwords shown once at the end (never written anywhere).</summary>
    public string VpPassword { get; private set; } = string.Empty;
    public string AdminPassword { get; private set; } = string.Empty;

    // ── Organisation ─────────────────────────────────────────────────────────

    public Guid RootUnitId { get; private set; }
    public DemoDept Office { get; } = new("OFF", "Office of Campus Operations", "DEMO-OCO", "Office");
    public List<DemoDept> Depts { get; } =
    [
        new("FE", "Facilities & Estates", "DEMO-FE", "Facilities"),
        new("SC", "Smart Campus", "DEMO-SC", "Smart Campus"),
        new("PC", "Procurement & Contracts", "DEMO-PC", "Procurement"),
        new("HSE", "Health, Safety & Environment", "DEMO-HSE", "HSE"),
    ];

    public IEnumerable<DemoDept> AllUnits => Depts.Prepend(Office);
    public DemoDept Dept(string key) => AllUnits.Single(d => d.Key == key);

    public Guid PlanId { get; private set; }

    public async Task LoadAsync(DemoSettings settings)
    {
        await PeopleAsync();
        await OrganisationAsync();
        await WorkspacesAsync();
        await StrategyAsync();
        await PlanningPeriodsAsync();
        await ProjectsAsync();
        await StandaloneActionsAsync();
        await DependenciesAsync();
        await MeetingsAsync();
        await EmailItemsAsync();
        await CommitteeRowsAsync(settings);
        await StatusUpdateRequestsAsync();
        await KpiActualsAsync();
    }

    private static string NewPassword()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", lower = "abcdefghijkmnopqrstuvwxyz", digits = "23456789";
        var all = upper + lower + digits;
        var chars = new char[14];
        chars[0] = upper[RandomNumberGenerator.GetInt32(upper.Length)];
        chars[1] = lower[RandomNumberGenerator.GetInt32(lower.Length)];
        chars[2] = digits[RandomNumberGenerator.GetInt32(digits.Length)];
        for (var i = 3; i < chars.Length; i++) chars[i] = all[RandomNumberGenerator.GetInt32(all.Length)];
        RandomNumberGenerator.Shuffle(chars.AsSpan());
        return new string(chars);
    }

    private static string PasswordFrom(string variable) =>
        Environment.GetEnvironmentVariable(variable) is { Length: > 0 } given ? given : NewPassword();

    private async Task PeopleAsync()
    {
        _log("People: 22 demo accounts");
        AdminPassword = PasswordFrom("KUMMAND_DEMO_ADMIN_PASSWORD");
        VpPassword = PasswordFrom("KUMMAND_DEMO_VP_PASSWORD");

        // The first administrator: the same service the register route calls (nobody exists yet to call it).
        using (var scope = _factory.Services.CreateScope())
        {
            var created = await scope.ServiceProvider.GetRequiredService<IUserManagementService>()
                .RegisterExternalUserAsync(new RegisterExternalUserRequestDto
                {
                    Email = Admin.Email, FullName = Admin.FullName, Password = AdminPassword, RoleName = AppRoles.Admin,
                });
            Admin.Id = created.UserId;
        }

        foreach (var user in Everyone.Where(u => u != Admin))
        {
            var created = await _api.PostAsync(Admin, "api/users/register-external", new
            {
                email = user.Email,
                fullName = user.FullName,
                password = user == Vp ? VpPassword : NewPassword(),   // the others' passwords are thrown away
                roleName = user.Role,
            });
            user.Id = created.Str("userId");
        }
    }

    private async Task OrganisationAsync()
    {
        _log("Organisation: org units, heads, office and departments");
        RootUnitId = (await _api.PostAsync(Admin, "api/orgunits", new
        {
            name = "DEMO — University", code = "DEMO-U", description = "Demo organisation (demo data only).",
        })).Id();
        Office.UnitId = (await _api.PostAsync(Admin, "api/orgunits", new
        {
            name = Office.Name, code = Office.Code, parentId = RootUnitId,
            description = "The vice president's office (demo).",
        })).Id();
        foreach (var dept in Depts)
            dept.UnitId = (await _api.PostAsync(Admin, "api/orgunits", new
            {
                name = dept.Name, code = dept.Code, parentId = Office.UnitId, description = $"{dept.Name} (demo).",
            })).Id();

        // Who sits where.
        Office.Head = Vp;
        for (var i = 0; i < 4; i++) Depts[i].Head = Heads[i];
        Dept("FE").Pms.AddRange([Pms[0], Pms[1]]);
        Dept("SC").Pms.Add(Pms[2]);
        Dept("PC").Pms.Add(Pms[3]);
        Dept("HSE").Pms.Add(Pms[4]);
        Office.Pms.Add(Pms[5]);
        Dept("FE").Members.AddRange([Members[0], Members[1]]);
        Dept("SC").Members.AddRange([Members[2], Members[3]]);
        Dept("PC").Members.Add(Members[4]);
        Dept("HSE").Members.AddRange([Members[5], Members[6]]);
        Office.Members.AddRange([Members[7], Assistant]);

        foreach (var unit in AllUnits)
        {
            foreach (var user in unit.Pms.Concat(unit.Members).Append(unit.Head))
                await _api.PutAsync(Admin, $"api/users/{user.Id}/assign-org-unit", new { orgUnitId = unit.UnitId });
            await _api.PutAsync(Admin, $"api/orgunits/{unit.UnitId}/head", new { userId = unit.Head.Id });
        }
        await _api.PutAsync(Admin, $"api/users/{StrategyLead.Id}/assign-org-unit", new { orgUnitId = Office.UnitId });

        // The strategy lead edits the office's strategy (needs an org unit at level 2 or deeper first).
        await _api.PostAsync(Admin, $"api/roles/{Uri.EscapeDataString(AppRoles.StrategyEditor)}/users/assign", new
        {
            roleName = AppRoles.StrategyEditor, userIds = new[] { StrategyLead.Id },
        });

        // Q3: Staff performance for the VP; the heads review KPI actuals (KpiActuals.View is the review route's policy).
        await OverrideAsync(Vp, PermissionCatalogSeeder.AreaManagementDashboard, "Management Dashboard",
            "DEMO-1: the demo VP sees Staff performance.");
        foreach (var head in Heads)
            await OverrideAsync(head, PermissionCatalogSeeder.AreaKpiActuals, "KPI Actuals",
                "DEMO-1: department heads review their KPI actuals.");
        _api.ForgetTokens();
    }

    private Task OverrideAsync(DemoUser user, Guid areaId, string areaName, string reason) =>
        _api.PostAsync(Admin, "api/user-permissions/overrides", new
        {
            userId = user.Id, userDisplayName = user.FullName, areaId, actionId = PermissionCatalogSeeder.ActionView,
            orgUnitScope = 0, isGranted = true, reason,
        });

    private async Task WorkspacesAsync()
    {
        _log("Workspaces: five, with members, project managers, approvers, classifications");
        var classificationNames = new Dictionary<string, string[]>
        {
            ["OFF"] = ["Office initiative", "Cross-department"],
            ["FE"] = ["Capital works", "Maintenance"],
            ["SC"] = ["Digital infrastructure", "Smart services"],
            ["PC"] = ["Systems", "Sourcing"],
            ["HSE"] = ["Compliance", "Wellbeing"],
        };
        foreach (var unit in AllUnits)
        {
            var created = await _api.PostAsync(Admin, "api/workspaces", new
            {
                title = unit.Name,
                organizationUnit = unit.Name,
                orgUnitId = unit.UnitId,
                isPrivate = false,
                admins = new[] { new { userId = unit.Head.Id, userName = unit.Head.FullName, email = unit.Head.Email } },
            });
            unit.WorkspaceId = created.Id();
        }

        foreach (var unit in AllUnits)
        {
            // Everyone of the office works across the departments: every demo person is a member of every
            // workspace but the one they administer (the Admin needs no membership).
            foreach (var user in Everyone.Where(u => u != Admin && u != unit.Head))
                await _api.PostAsync(Admin, $"api/workspaces/{unit.WorkspaceId}/members", new { userId = user.Id, userName = user.FullName });
            foreach (var pm in unit.Pms)
                await _api.PostAsync(Admin, $"api/workspaces/{unit.WorkspaceId}/project-managers", new { userId = pm.Id, userName = pm.FullName });
            var approvers = unit == Office ? new[] { Heads[0] } : new[] { unit.Head };
            foreach (var approver in approvers)
                await _api.PostAsync(Admin, $"api/workspaces/{unit.WorkspaceId}/strategic-project-approvers",
                    new { userId = approver.Id, userName = approver.FullName });
            foreach (var name in classificationNames[unit.Key])
                unit.Classifications.Add((await _api.PostAsync(Admin,
                    $"api/workspaces/{unit.WorkspaceId}/project-classifications", new { name })).Id());
        }

        // Smart Campus runs tighter health thresholds than the system defaults.
        await _api.PutAsync(Admin, $"api/workspaces/{Dept("SC").WorkspaceId}/health-thresholds",
            new { amberFromWorkingDays = 3, redAboveWorkingDays = 15 });
        // The executive assistant's actions count as the office's actions (with the VP's).
        await _api.PostAsync(Admin, $"api/workspaces/{Office.WorkspaceId}/office-staff", new { userId = Assistant.Id });
    }
}
