using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Tests.Unit.Dashboards;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ActionTracker.Tests.Integration.WorkspaceHierarchy;

/// <summary>
/// WO-2026-16 SW-2 — with no parent link in the database, everything that is scoped by "admin or member of the
/// workspace" answers what the code before SW-2 answered: the lists, the dashboards, the add-in's and the committee
/// inbox's places, the workspace reads and the refused writes. Asked as every role combination of production's active
/// users (<see cref="SystemDashboardEquivalenceTests.ProductionCombinations"/>), the Workspace Admin role alone and a VP, each
/// as an admin, a member and an outsider of the workspaces. <c>answers-before-sw2.json</c> holds the status and the
/// SHA-256 of each answer of commit c494059, recorded by this class; SW-2b recorded again the 112 it changed on purpose — reads of a
/// workspace by somebody without it in their list, now 404.
/// <para>The one SW-2 field (<c>accessVia</c>) is taken out before comparing, and must be "direct" or absent here.
/// Dashboard figures depend on the day they are asked, so they are not in the file: record and replay on the same day
/// with <c>SW2_RECORD</c> / <c>SW2_REPLAY</c> = a path (whole answers, dashboards included).</para>
/// </summary>
public class AccessWithoutLinksUnchangedTests : IClassFixture<ActionTrackerWebApplicationFactory>
{
    private const string Password = "Sw2-Test-2026!";
    private const string FixedPrefix = "5a200000-0000-4000-8000-";
    private static Guid Fixed(int n) => Guid.Parse(FixedPrefix + n.ToString("D12"));

    private static readonly Guid Pub = Fixed(1), Priv = Fixed(2), Other = Fixed(3), Unit = Fixed(10), SubUnit = Fixed(11),
        PubProject = Fixed(20), PrivProject = Fixed(21), OtherProject = Fixed(22), Ms = Fixed(30), Item = Fixed(40), Standalone = Fixed(41),
        PrivItem = Fixed(42), OtherItem = Fixed(43), Colleague = Fixed(90), Missing = Fixed(99);

    public sealed record Call(string Who, string Method, string Url, JsonNode? Body, int Status, string Hash, string? Answer = null);

    private sealed record Person(string Name, Guid Id, string[] Roles, string Link);

    private static readonly Person[] People =
        SystemDashboardEquivalenceTests.ProductionCombinations.Select(row => (string[])row[1])
            .Append([AppRoles.WorkspaceAdmin]).Append([AppRoles.VP, AppRoles.TeamMember])
            .SelectMany(roles => new[] { "admin", "member", "outsider" }.Select(link => (roles, link)))
            .Select((p, i) => new Person($"{string.Join(" + ", p.roles)} / {p.link}", Fixed(100 + i), p.roles, p.link)).ToArray();

    private static readonly JsonSerializerOptions FileJson =
        new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    private readonly ActionTrackerWebApplicationFactory _factory;
    private readonly HttpClient _client;
    private readonly Dictionary<string, string> _tokens = new();
    private readonly Dictionary<string, Guid> _dashboards = new();
    private int _directSeen;

    public AccessWithoutLinksUnchangedTests(ActionTrackerWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private static string RecordedPath([CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "answers-before-sw2.json");

    [Fact]
    public async Task Without_a_parent_link_every_production_role_combination_gets_the_answers_of_before_SW2()
    {
        await SeedAsync();
        if (Environment.GetEnvironmentVariable("SW2_RECORD") is { Length: > 0 } target)
        {
            var all = new List<Call>();
            foreach (var (who, method, url, body) in Calls(dashboards: true))
            {
                var (status, answer) = await SendAsync(who, method, url, body);
                all.Add(new Call(who, method, url, body, status, Hash(answer), answer));
            }
            await File.WriteAllTextAsync(target, Lines(all));
            await File.WriteAllTextAsync(target + ".hashes", Lines(all.Where(c => !IsDated(c.Url)).Select(c => c with { Answer = null })));
            return;
        }

        var replay = Environment.GetEnvironmentVariable("SW2_REPLAY");
        var before = JsonSerializer.Deserialize<List<Call>>(await File.ReadAllTextAsync(
            string.IsNullOrEmpty(replay) ? RecordedPath() : replay), FileJson)!;
        before.Count.Should().BeGreaterThan(900);
        before.Select(c => c.Who).Distinct().Should().BeEquivalentTo(People.Select(p => p.Name));
        var different = new List<string>();
        foreach (var c in before)
        {
            var (status, answer) = await SendAsync(c.Who, c.Method, c.Url, c.Body);
            if (status != c.Status || Hash(answer) != c.Hash)
                different.Add($"{c.Who} {c.Method} {c.Url}: {c.Status} → {status}\n  before {c.Answer ?? c.Hash}\n  now    {answer}");
        }
        different.Should().BeEmpty();
        _directSeen.Should().BeGreaterThan(0, "otherwise the comparison ran on answers without the SW-2 field");
    }

    private static string Lines(IEnumerable<Call> calls) =>
        "[\n" + string.Join(",\n", calls.Select(c => JsonSerializer.Serialize(c, FileJson))) + "\n]\n";

    /// <summary>Answers whose figures follow the calendar (weeks, quarters, ages).</summary>
    private static bool IsDated(string url) => url.StartsWith("/api/dashboards/{", StringComparison.Ordinal);

    private static string Hash(string answer) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(answer)))[..32];

    // ── The calls ────────────────────────────────────────────────────────────

    private IEnumerable<(string Who, string Method, string Url, JsonNode? Body)> Calls(bool dashboards)
    {
        var reads = new List<string>
        {
            "/api/workspaces", "/api/workspaces/summary", "/api/projects?pageSize=50", "/api/projects?mine=true", "/api/projects/org-unit-options",
            "/api/action-items?pageSize=50", "/api/action-items/my-stats", "/api/action-items/my-actions/tags", "/api/action-items/assigned-via-sub-items",
            "/api/decisions/mine", "/api/dashboards/mine",
            "/api/outlook-addin/context", "/api/outlook-addin/targets/workspaces?for=actionItem", "/api/outlook-addin/targets/workspaces?for=project",
            "/api/outlook-addin/targets/projects", "/api/committee-inbox", "/api/committee-inbox/count",
            "/api/committee-inbox/targets/workspaces", "/api/committee-inbox/targets/projects",
        };
        foreach (var w in new[] { Pub, Priv, Other })
        {
            foreach (var part in new[] { "", "/stats", "/members", "/assignable-users", "/project-managers", "/strategic-project-approvers", "/strategies",
                         "/calendar?from=2030-06-01&to=2030-06-30", "/sub-workspaces", "/tags", "/project-classifications", "/health-thresholds", "/office-staff" })
                reads.Add($"/api/workspaces/{w}{part}");
            reads.Add($"/api/action-items?pageSize=50&workspaceId={w}");
            reads.Add($"/api/action-items?pageSize=50&createdByOfficeOf={w}");
            reads.Add($"/api/committee-inbox/targets/assignees?workspaceId={w}");
        }
        foreach (var p in new[] { PubProject, PrivProject, OtherProject })
        {
            foreach (var part in new[] { "", "/people", "/assignable-users", "/decisions", "/dependencies", "/status-updates", "/meetings" })
                reads.Add($"/api/projects/{p}{part}");
            reads.Add($"/api/committee-inbox/targets/assignees?projectId={p}");
        }
        foreach (var i in new[] { Item, Standalone, PrivItem, OtherItem }) reads.Add($"/api/action-items/{i}");
        if (dashboards)
            foreach (var key in _dashboards.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                reads.Add($"/api/dashboards/{{{key}}}");
                reads.Add($"/api/dashboards/{{{key}}}/data");
                reads.Add($"/api/dashboards/{{{key}}}/data?workspaceId={Pub}");
                reads.Add($"/api/dashboards/{{{key}}}/data?workspaceId={Other}");
            }

        foreach (var p in People)
        {
            foreach (var url in reads) yield return (p.Name, "GET", url, null);
            foreach (var w in new[] { Pub, Priv, Other })
                yield return (p.Name, "POST", "/api/outlook-addin/targets/assignees",
                    new JsonObject { ["workspaceId"] = w.ToString(), ["emails"] = new JsonArray("sw2.colleague@integration.test", "nobody@example.org") });
            foreach (var pr in new[] { PubProject, OtherProject })
                yield return (p.Name, "POST", "/api/outlook-addin/targets/assignees",
                    new JsonObject { ["projectId"] = pr.ToString(), ["emails"] = new JsonArray("sw2.colleague@integration.test") });
        }
        // Writes that change nothing for anybody: who is let in, and what each refusal says.
        foreach (var p in People)
        foreach (var w in new[] { Pub, Priv, Other })
        {
            yield return (p.Name, "PUT", $"/api/workspaces/{w}", new JsonObject());
            yield return (p.Name, "PUT", $"/api/workspaces/{w}/parent", new JsonObject());
            yield return (p.Name, "PUT", $"/api/workspaces/{w}/calendar", new JsonObject { ["workCalendarId"] = Missing.ToString() });
            yield return (p.Name, "DELETE", $"/api/workspaces/{w}/members/{Missing}", null);
            yield return (p.Name, "DELETE", $"/api/workspaces/{w}/office-staff/{Missing}", null);
            yield return (p.Name, "POST", "/api/action-items", ItemBody(w, null, "2030-06-08"));   // a Saturday: allowed in, then refused
        }
        foreach (var p in People)
        foreach (var (w, pr) in new[] { (Pub, PubProject), (Other, OtherProject) })
        {
            yield return (p.Name, "POST", "/api/action-items", ItemBody(w, pr, "2030-06-08"));
            yield return (p.Name, "DELETE", $"/api/projects/{pr}/people/viewer/{Missing}", null);
        }
    }

    private static JsonObject ItemBody(Guid workspace, Guid? project, string due)
    {
        var o = new JsonObject
        {
            ["title"] = "SW-2 item", ["description"] = "d", ["workspaceId"] = workspace.ToString(), ["priority"] = "medium", ["status"] = "toDo",
            ["dueDate"] = due, ["assigneeIds"] = new JsonArray(Colleague.ToString()),
        };
        if (project is { } p) o["projectId"] = p.ToString();
        return o;
    }

    // ── One call, and what is comparable of its answer ───────────────────────

    private async Task<(int Status, string Answer)> SendAsync(string who, string method, string url, JsonNode? body)
    {
        var asked = Regex.Replace(url, @"\{([a-z-]+)\}", m => _dashboards[m.Groups[1].Value].ToString());
        var request = new HttpRequestMessage(new HttpMethod(method), asked);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _tokens[who]);
        if (body is not null) request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        var response = await _client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (text.StartsWith('{') || text.StartsWith('['))
        {
            var node = JsonNode.Parse(text)!;
            if (url.StartsWith("/api/workspaces/summary", StringComparison.OrdinalIgnoreCase)) TakeTopLevelFlag(node);   // only there (SW-2b)
            Clean(node);
            text = node.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        }
        return ((int)response.StatusCode, Stable(text));
    }

    /// <summary>WO-2026-16 SW-2b: the summary's flag — only ever true, and in no other answer (a dashboard would fail here).</summary>
    private static void TakeTopLevelFlag(JsonNode answer)
    {
        if (answer["data"] is not JsonObject data || !data.ContainsKey("canCreateTopLevelWorkspace")) return;
        data["canCreateTopLevelWorkspace"]!.GetValue<bool>().Should().BeTrue("it is left out otherwise");
        data.Remove("canCreateTopLevelWorkspace");
    }

    private void Clean(JsonNode? node)
    {
        if (node is JsonArray array)
            foreach (var n in array) Clean(n);
        if (node is not JsonObject o) return;
        foreach (var key in new[] { "stackTrace", "traceId", "detail" }) o.Remove(key);
        if (o.ContainsKey("accessVia"))
        {
            o["accessVia"]!.GetValue<string>().Should().Be("direct", "no link exists");
            _directSeen++;
            o.Remove("accessVia");
        }
        // WO-2026-16 SW-2b: sent only as false (outside the workspace list).
        if (o.ContainsKey("inWorkspaceList"))
        {
            o["inWorkspaceList"]!.GetValue<bool>().Should().BeFalse();
            o.Remove("inWorkspaceList");
        }
        foreach (var (_, child) in o) Clean(child);
    }

    private static string Stable(string text)
    {
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        text = Regex.Replace(text, "[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}", m =>
        {
            if (m.Value.StartsWith(FixedPrefix, StringComparison.OrdinalIgnoreCase)) return m.Value;
            if (!ids.TryGetValue(m.Value, out var name)) ids[m.Value] = name = $"<id {ids.Count + 1}>";
            return name;
        });
        return Regex.Replace(text, @"\d{4}-\d\d-\d\d(T[0-9:.]+Z?)?", m =>
            DateTime.TryParse(m.Value, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var d)
            && Math.Abs((d - DateTime.UtcNow).TotalDays) < 400 ? "<near now>" : m.Value);
    }

    // ── The data ─────────────────────────────────────────────────────────────

    private async Task SeedAsync()
    {
        async Task AddUserAsync(string name, Guid id, string email, params string[] roles)
        {
            using var scope = _factory.Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var roleStore = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            foreach (var role in roles.Where(r => !roleStore.RoleExistsAsync(r).GetAwaiter().GetResult()))
                (await roleStore.CreateAsync(new IdentityRole(role))).Succeeded.Should().BeTrue();   // "SVP" exists in production only
            (await users.CreateAsync(new ApplicationUser
            {
                Id = id.ToString(), UserName = email, Email = email, FirstName = name, LastName = "SW-2", LoginProvider = "Local",
                IsActive = true, EmailConfirmed = true, CreatedAt = DateTime.UtcNow, CreatedBy = "sw2",
            }, Password)).Succeeded.Should().BeTrue();
            if (roles.Length > 0)
                (await users.AddToRolesAsync((await users.FindByEmailAsync(email))!, roles)).Succeeded.Should().BeTrue();
        }

        await AddUserAsync("colleague", Colleague, "sw2.colleague@integration.test", AppRoles.TeamMember);
        foreach (var p in People)
        {
            var email = $"sw2.{p.Id.ToString("N")[^4..]}@integration.test";
            await AddUserAsync(p.Name, p.Id, email, p.Roles);
            var login = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
            login.EnsureSuccessStatusCode();
            _tokens[p.Name] = JsonNode.Parse(await login.Content.ReadAsStringAsync())!["data"]!["accessToken"]!.GetValue<string>();
        }

        using var seed = _factory.Services.CreateScope();
        var db = seed.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        var colleague = Colleague.ToString();
        db.OrgUnits.Add(new OrgUnit { Id = Unit, Name = "Division", Code = "DIV", Level = 2, CreatedAt = now });
        db.OrgUnits.Add(new OrgUnit { Id = SubUnit, Name = "Department", Code = "DEP", Level = 3, ParentId = Unit, CreatedAt = now });

        // Pub (the unit) and Priv: the admins and members. Other (a unit below, as a department would be): the colleague's only.
        Workspace Space(Guid id, string title, Guid unit, int seconds, bool isPrivate, bool linked)
        {
            var w = new Workspace
                { Id = id, Title = title, OrganizationUnit = "Division", OrgUnitId = unit, IsPrivate = isPrivate, IsActive = true, CreatedAt = now.AddSeconds(-seconds) };
            w.Admins.Add(new WorkspaceAdmin { WorkspaceId = id, AdminUserId = colleague, AdminUserName = "colleague" });
            w.ProjectManagers.Add(new WorkspaceProjectManager { WorkspaceId = id, UserId = colleague, UserName = "colleague", AddedAt = now });
            foreach (var p in People.Where(_ => linked))
                if (p.Link == "admin") w.Admins.Add(new WorkspaceAdmin { WorkspaceId = id, AdminUserId = p.Id.ToString(), AdminUserName = p.Name });
                else if (p.Link == "member") w.Members.Add(new WorkspaceMember { WorkspaceId = id, UserId = p.Id.ToString(), UserName = p.Name, AddedAt = now });
            return w;
        }
        db.Workspaces.AddRange(Space(Pub, "Public", Unit, 30, false, true), Space(Priv, "Private", Unit, 20, true, true), Space(Other, "Other", SubUnit, 10, false, false));
        db.WorkspaceOfficeStaff.Add(new WorkspaceOfficeStaff { WorkspaceId = Pub, UserId = colleague, AddedAt = now });

        Project NewProject(Guid id, Guid ws, Guid unit, string code, ProjectStatus status, int seconds) => new()
        {
            Id = id, ProjectCode = code, Name = code + " project", WorkspaceId = ws, ProjectType = ProjectType.Operational, Status = status,
            OwnerOrgUnitId = unit, Priority = ActionPriority.Medium, ProjectManagerUserId = colleague, PlannedStartDate = new DateTime(2030, 6, 3),
            PlannedEndDate = new DateTime(2030, 6, 28), BaselinePlannedStartDate = new DateTime(2030, 6, 3), BaselinePlannedEndDate = new DateTime(2030, 6, 28),
            IsBaselined = true, CreatedAt = now.AddSeconds(-seconds),
        };
        db.Projects.AddRange(
            NewProject(PubProject, Pub, SubUnit, "SW2-A", ProjectStatus.Active, 30), NewProject(PrivProject, Priv, SubUnit, "SW2-B", ProjectStatus.Active, 20),
            NewProject(OtherProject, Other, SubUnit, "SW2-C", ProjectStatus.Active, 10));
        db.Milestones.Add(new Milestone
        {
            Id = Ms, MilestoneCode = "SW2-MS", Name = "Milestone", ProjectId = PubProject, SequenceOrder = 1, Phase = ProjectPhase.Initiation, IsGate = true,
            PlannedStartDate = new DateTime(2030, 6, 3), PlannedDueDate = new DateTime(2030, 6, 28), CreatedAt = now,
        });
        var n = 0;
        foreach (var (id, ws, project, ms) in new[]
                 {
                     (Item, Pub, (Guid?)PubProject, (Guid?)Ms), (Standalone, Pub, null, null), (PrivItem, Priv, PrivProject, null), (OtherItem, Other, OtherProject, null),
                 })
        {
            n++;
            var item = new ActionItem
            {
                Id = id, ActionId = "SW2-" + n, Title = "Item " + n, Description = "", WorkspaceId = ws, ProjectId = project, MilestoneId = ms,
                IsStandalone = project is null, Priority = ActionPriority.Medium, Status = ActionStatus.ToDo, CreatedByUserId = colleague,
                StartDate = new DateTime(2030, 6, 3), DueDate = new DateTime(2030, 6, 28), CreatedAt = now.AddSeconds(-n), UpdatedAt = now,
            };
            item.Assignees.Add(new ActionItemAssignee { ActionItemId = id, UserId = colleague });
            db.ActionItems.Add(item);
        }
        await db.SaveChangesAsync();
        foreach (var d in await db.Dashboards.AsNoTracking().Where(d => d.SystemKey != null).Select(d => new { d.Id, d.SystemKey }).ToListAsync())
            _dashboards[d.SystemKey!] = d.Id;
    }
}
