using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ActionTracker.Tests.Integration.WorkspaceHierarchy;

/// <summary>
/// WO-2026-16 SW-1 — with no parent link in the database, every workspace and project route answers
/// what the code before SW-1 answered. <c>answers-before-sw1.json</c> was recorded by this class from that
/// code (every route under <c>api/workspaces</c> and <c>api/projects</c>, found by reflection: the reads as five
/// people on a public and a private workspace, then the writes, then the main reads again); the test
/// repeats the recorded calls in their order and compares status and body. Taken out of a new answer
/// before comparing: only the six SW-1 fields, whose values for "no link" are checked instead.
/// Values that differ on every run (generated ids, times near now, trace ids, stack traces, the year in a project
/// code) are replaced in both.
/// <para>A later package that changes one of these answers on purpose changes its lines in the file:
/// run this test with <c>SW1_RECORD=&lt;path&gt;</c> to write the present answers there, and compare the
/// two files before replacing any line.</para>
/// </summary>
public class WorkspaceAnswersUnchangedTests : IClassFixture<ActionTrackerWebApplicationFactory>
{
    private const string Password = "Sw1-Test-2026!";
    private const string FixedPrefix = "5a100000-0000-4000-8000-";

    private static Guid Fixed(int n) => Guid.Parse(FixedPrefix + n.ToString("D12"));

    private static readonly Guid Pub = Fixed(1), Priv = Fixed(2), Closed = Fixed(3), Unit = Fixed(10), SubUnit = Fixed(11),
        PubProject = Fixed(20), PubStrategic = Fixed(21), PrivProject = Fixed(22), Ms = Fixed(30), Risk = Fixed(31),
        Item = Fixed(40), PrivItem = Fixed(41), Classification = Fixed(50), Missing = Fixed(99);

    private static readonly (string Name, Guid Id, string Role)[] People =
    {
        ("admin", Fixed(101), AppRoles.Admin), ("pmoHead", Fixed(102), AppRoles.PmoHead),
        ("wsAdmin", Fixed(103), AppRoles.WorkspaceAdmin), ("member", Fixed(104), AppRoles.ProjectManager),
        ("outsider", Fixed(105), AppRoles.WorkspaceAdmin),
    };

    private static readonly string[] Sw1Fields =
        { "parentWorkspaceId", "parentWorkspaceTitle", "subWorkspaceCount", "canAddSubWorkspace", "canChangeParent", "orgUnitOutsideParent",
          "accessVia",   // WO-2026-16 SW-2
          "inWorkspaceList" };   // WO-2026-16 SW-2b

    public sealed record Call(string Who, string Method, string Url, JsonNode? Body, int Status, string Answer);

    private static readonly JsonSerializerOptions FileJson =
        new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly ActionTrackerWebApplicationFactory _factory;
    private readonly HttpClient _client;
    private readonly Dictionary<string, string> _tokens = new();

    public WorkspaceAnswersUnchangedTests(ActionTrackerWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private static string RecordedPath([CallerFilePath] string here = "") =>
        Path.Combine(Path.GetDirectoryName(here)!, "answers-before-sw1.json");

    [Fact]
    public async Task Without_a_parent_link_every_workspace_and_project_route_answers_as_before_SW1()
    {
        await SeedAsync();
        if (Environment.GetEnvironmentVariable("SW1_RECORD") is { Length: > 0 } target)
        {
            var recorded = new List<Call>();
            foreach (var (who, method, url, body) in CallsToRecord())
            {
                var (status, answer, _) = await SendAsync(who, method, url, body);
                recorded.Add(new Call(who, method, url, body, status, answer));
            }
            await File.WriteAllTextAsync(target, JsonSerializer.Serialize(recorded, FileJson));
            return;
        }

        var before = JsonSerializer.Deserialize<List<Call>>(await File.ReadAllTextAsync(RecordedPath()))!;
        before.Count.Should().BeGreaterThan(300, "the recorded file covers every workspace and project route");
        var different = new List<string>();
        var newFieldsSeen = 0;
        foreach (var c in before)
        {
            var (status, answer, newFields) = await SendAsync(c.Who, c.Method, c.Url, c.Body);
            newFieldsSeen += newFields;
            if (status != c.Status || answer != c.Answer)
                different.Add($"{c.Who} {c.Method} {c.Url}: {c.Status} → {status}\n  before {c.Answer}\n  now    {answer}");
        }
        different.Should().BeEmpty();
        newFieldsSeen.Should().BeGreaterThan(0, "otherwise the comparison ran on answers without the SW-1 fields");
    }

    // ── The calls ────────────────────────────────────────────────────────────

    private IEnumerable<(string Who, string Method, string Url, JsonNode? Body)> CallsToRecord()
    {
        var routes = _factory.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(a => a.AttributeRouteInfo?.Template is { } t
                && (t.StartsWith("api/workspaces", StringComparison.OrdinalIgnoreCase)
                    || t.StartsWith("api/projects", StringComparison.OrdinalIgnoreCase)))
            .SelectMany(a => (a.ActionConstraints?.OfType<HttpMethodActionConstraint>().SelectMany(c => c.HttpMethods) ?? new[] { "GET" })
                .Select(m => (Method: m, Template: a.AttributeRouteInfo!.Template!, a.ControllerName)))
            .Distinct().OrderBy(r => r.Template, StringComparer.Ordinal).ThenBy(r => r.Method, StringComparer.Ordinal).ToList();

        foreach (var r in routes.Where(r => r.Method == "GET"))
        foreach (var url in Urls(r.Template, r.ControllerName))
        foreach (var p in People)
            yield return (p.Name, "GET", url, null);

        // Every other route with an empty body: who is let in, and what each says.
        foreach (var r in routes.Where(r => r.Method != "GET" && r.Method != "DELETE"))
        foreach (var url in Urls(r.Template, r.ControllerName))
        foreach (var who in new[] { "outsider", "member", "admin" })
            yield return (who, r.Method, url, new JsonObject());

        foreach (var c in Writes()) yield return c;

        foreach (var r in routes.Where(r => r.Method == "DELETE" && !r.Template.EndsWith("{id:guid}", StringComparison.Ordinal)))
        foreach (var url in Urls(r.Template, r.ControllerName))
        foreach (var who in new[] { "outsider", "member", "admin" })
            yield return (who, "DELETE", url, null);

        foreach (var url in new[]
                 {
                     "/api/Workspaces", "/api/Workspaces/summary", $"/api/Workspaces/{Pub}", $"/api/Workspaces/{Priv}", $"/api/Workspaces/{Closed}",
                     "/api/projects", $"/api/projects/{PubProject}", $"/api/projects/{PrivProject}",
                 })
        foreach (var p in People)
            yield return (p.Name, "GET", url, null);
    }

    private static IEnumerable<(string, string, string, JsonNode?)> Writes()
    {
        static JsonObject Ws(Guid id, string title, bool active, bool? isPrivate, Guid? unit = null)
        {
            var o = new JsonObject
            {
                ["id"] = id.ToString(), ["title"] = title, ["organizationUnit"] = "Digital Services", ["isActive"] = active,
                ["orgUnitId"] = (unit ?? Unit).ToString(),
                ["admins"] = new JsonArray(new JsonObject { ["userId"] = Fixed(103).ToString(), ["userName"] = "wsAdmin" }),
            };
            if (isPrivate is { } p) o["isPrivate"] = p;
            return o;
        }
        static JsonObject Project(string name, string status) => new()
        {
            ["name"] = name, ["workspaceId"] = Pub.ToString(), ["projectType"] = "operational", ["status"] = status, ["priority"] = "medium",
            ["projectManagerUserId"] = Fixed(104).ToString(), ["sponsorUserIds"] = new JsonArray(Fixed(103).ToString()),
            ["plannedStartDate"] = "2030-06-03", ["plannedEndDate"] = "2030-06-28",
        };

        foreach (var who in new[] { "outsider", "member", "wsAdmin", "pmoHead", "admin" })
        {
            yield return (who, "POST", "/api/Workspaces", Ws(Missing, "New by " + who, true, false));
            yield return (who, "POST", "/api/Workspaces", Ws(Missing, "New private by " + who, true, true));
            yield return (who, "PUT", $"/api/Workspaces/{Pub}", Ws(Pub, "Public renamed", true, null, SubUnit));
            yield return (who, "PUT", $"/api/Workspaces/{Pub}", Ws(Pub, "Public private", true, true));
            yield return (who, "PUT", $"/api/Workspaces/{Pub}", Ws(Pub, "Public", true, false));
            yield return (who, "PUT", $"/api/Workspaces/{Closed}", Ws(Closed, "Closed opened", true, null));
            yield return (who, "PUT", $"/api/Workspaces/{Closed}", Ws(Closed, "Closed", false, null));
            yield return (who, "PATCH", $"/api/Workspaces/{Closed}/restore", null);
            yield return (who, "DELETE", $"/api/Workspaces/{Closed}", null);
            yield return (who, "PUT", $"/api/Workspaces/{Missing}", Ws(Missing, "None", true, null));
            yield return (who, "DELETE", $"/api/Workspaces/{Missing}", null);
            yield return (who, "POST", "/api/projects", Project("New project by " + who, "draft"));
            yield return (who, "PUT", $"/api/projects/{PubProject}", Project("Public project", "draft"));
        }
        yield return ("member", "DELETE", $"/api/projects/{PubProject}", null);
        yield return ("admin", "PATCH", $"/api/projects/{PubProject}/restore", null);
    }

    private static IEnumerable<string> Urls(string template, string controller)
    {
        var isWorkspace = controller == "Workspaces" || template.Contains("{workspaceId", StringComparison.OrdinalIgnoreCase);
        if (!template.Contains('{')) return new[] { Url(template, Guid.Empty) };
        return (isWorkspace ? new[] { Pub, Priv } : new[] { PubProject, PrivProject }).Select(id => Url(template, id));

        static string Url(string template, Guid main)
        {
            var url = Regex.Replace("/" + template, @"\{(id|workspaceId|projectId)(:[^}]*)?\}", main.ToString(), RegexOptions.IgnoreCase);
            url = Regex.Replace(url, @"\{riskId(:[^}]*)?\}", Risk.ToString());
            url = Regex.Replace(url, @"\{classificationId(:[^}]*)?\}", Classification.ToString());
            url = Regex.Replace(url, @"\{role\}", "viewer");
            url = Regex.Replace(url, @"\{(userId|adminUserId)\}", Fixed(103).ToString());
            url = Regex.Replace(url, @"\{[^}]+\}", Missing.ToString());
            return url.EndsWith("/calendar", StringComparison.Ordinal) ? url + "?from=2030-06-01&to=2030-06-30" : url;
        }
    }

    // ── One call, and what is comparable of its answer ───────────────────────

    private async Task<(int Status, string Answer, int NewFields)> SendAsync(string who, string method, string url, JsonNode? body)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _tokens[who]);
        if (body is not null) request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        var response = await _client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        var newFields = 0;
        if (text.StartsWith('{') || text.StartsWith('['))
        {
            var node = JsonNode.Parse(text)!;
            if (url.StartsWith("/api/workspaces/summary", StringComparison.OrdinalIgnoreCase)) TakeTopLevelFlag(node);   // only there (SW-2b)
            Clean(node, ref newFields);
            text = node.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        }
        return ((int)response.StatusCode, Stable(text), newFields);
    }

    /// <summary>WO-2026-16 SW-2b: the summary's flag — only ever true, and in no other answer (a dashboard would fail here).</summary>
    private static void TakeTopLevelFlag(JsonNode answer)
    {
        if (answer["data"] is not JsonObject data || !data.ContainsKey("canCreateTopLevelWorkspace")) return;
        data["canCreateTopLevelWorkspace"]!.GetValue<bool>().Should().BeTrue("it is left out otherwise");
        data.Remove("canCreateTopLevelWorkspace");
    }

    private static void Clean(JsonNode? node, ref int newFields)
    {
        if (node is JsonArray array)
            foreach (var n in array) Clean(n, ref newFields);
        if (node is not JsonObject o) return;
        o.Remove("stackTrace");
        o.Remove("traceId");
        foreach (var field in Sw1Fields)
        {
            if (!o.ContainsKey(field)) continue;
            newFields++;
            switch (field)
            {
                case "subWorkspaceCount": o[field]!.GetValue<int>().Should().Be(0, "no link exists"); break;
                case "orgUnitOutsideParent": o[field]!.GetValue<bool>().Should().BeFalse("no link exists"); break;
                case "accessVia": o[field]!.GetValue<string>().Should().Be("direct", "no link exists"); break;
                case "inWorkspaceList": o[field]!.GetValue<bool>().Should().BeFalse("it is left out for everyone who has the workspace in their list"); break;
                case "parentWorkspaceId" or "parentWorkspaceTitle": Assert.Fail($"{field} is left out when there is no parent"); break;
            }
            o.Remove(field);
        }
        foreach (var (_, child) in o) Clean(child, ref newFields);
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
        text = Regex.Replace(text, @"\d{4}-\d\d-\d\d(T[0-9:.]+Z?)?", m =>
            DateTime.TryParse(m.Value, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var d)
            && Math.Abs((d - DateTime.UtcNow).TotalDays) < 400 ? "<near now>" : m.Value);
        return Regex.Replace(text, @"(PRJ|MS)-20\d\d-", "$1-<year>-");
    }

    // ── The data ─────────────────────────────────────────────────────────────

    private async Task SeedAsync()
    {
        foreach (var (name, id, role) in People)
        {
            var email = $"sw1.{name}@integration.test";
            using (var scope = _factory.Services.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                (await users.CreateAsync(new ApplicationUser
                {
                    Id = id.ToString(), UserName = email, Email = email, FirstName = name, LastName = "SW-1", LoginProvider = "Local",
                    IsActive = true, EmailConfirmed = true, CreatedAt = DateTime.UtcNow, CreatedBy = "sw1",
                }, Password)).Succeeded.Should().BeTrue();
                (await users.AddToRoleAsync((await users.FindByEmailAsync(email))!, role)).Succeeded.Should().BeTrue();
            }
            var login = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
            login.EnsureSuccessStatusCode();
            _tokens[name] = JsonNode.Parse(await login.Content.ReadAsStringAsync())!["data"]!["accessToken"]!.GetValue<string>();
        }

        using var seed = _factory.Services.CreateScope();
        var db = seed.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        string wsAdmin = Fixed(103).ToString(), member = Fixed(104).ToString();
        db.OrgUnits.Add(new OrgUnit { Id = Unit, Name = "Digital Services", Code = "DS", Level = 2, CreatedAt = now });
        db.OrgUnits.Add(new OrgUnit { Id = SubUnit, Name = "Applications", Code = "APP", Level = 3, ParentId = Unit, CreatedAt = now });
        Workspace Space(Guid id, string title, int seconds, bool isPrivate = false, bool active = true)
        {
            var w = new Workspace
            {
                Id = id, Title = title, OrganizationUnit = "Digital Services", OrgUnitId = Unit, IsPrivate = isPrivate, IsActive = active,
                CreatedAt = now.AddSeconds(-seconds),
            };
            w.Admins.Add(new WorkspaceAdmin { WorkspaceId = id, AdminUserId = wsAdmin, AdminUserName = "wsAdmin" });
            w.Members.Add(new WorkspaceMember { WorkspaceId = id, UserId = member, UserName = "member", AddedAt = now });
            w.ProjectManagers.Add(new WorkspaceProjectManager { WorkspaceId = id, UserId = member, UserName = "member", AddedAt = now });
            return w;
        }
        db.Workspaces.AddRange(Space(Pub, "Public", 30), Space(Priv, "Private", 20, isPrivate: true), Space(Closed, "Closed", 10, active: false));
        db.WorkspaceStrategicProjectApprovers.Add(new WorkspaceStrategicProjectApprover { WorkspaceId = Pub, UserId = wsAdmin, UserName = "wsAdmin", Order = 1, AddedAt = now });
        db.WorkspaceOfficeStaff.Add(new WorkspaceOfficeStaff { WorkspaceId = Pub, UserId = wsAdmin, AddedAt = now });
        db.WorkspaceProjectClassifications.Add(new WorkspaceProjectClassification
            { Id = Classification, WorkspaceId = Pub, Name = "Capital", NormalizedName = "CAPITAL", SortOrder = 1, IsActive = true });

        Project NewProject(Guid id, Guid ws, string code, ProjectType type, ProjectStatus status, int seconds) => new()
        {
            Id = id, ProjectCode = code, Name = code + " project", WorkspaceId = ws, ProjectType = type, Status = status,
            Priority = ActionPriority.Medium, ProjectManagerUserId = member, PlannedStartDate = new DateTime(2030, 6, 3),
            PlannedEndDate = new DateTime(2030, 6, 28), CreatedAt = now.AddSeconds(-seconds), InternalClassificationId = ws == Pub ? Classification : null,
        };
        db.Projects.AddRange(
            NewProject(PubProject, Pub, "SW1-A", ProjectType.Operational, ProjectStatus.Draft, 30),
            NewProject(PubStrategic, Pub, "SW1-B", ProjectType.Strategic, ProjectStatus.Active, 20),
            NewProject(PrivProject, Priv, "SW1-C", ProjectType.Operational, ProjectStatus.Draft, 10));
        db.ProjectSponsors.Add(new ProjectSponsor { ProjectId = PubProject, UserId = wsAdmin });
        db.Milestones.Add(new Milestone
        {
            Id = Ms, MilestoneCode = "SW1-MS", Name = "Milestone", ProjectId = PubProject, SequenceOrder = 1, Phase = ProjectPhase.Initiation,
            PlannedStartDate = new DateTime(2030, 6, 3), PlannedDueDate = new DateTime(2030, 6, 28), CreatedAt = now,
        });
        db.ProjectRisks.Add(new ProjectRisk
        {
            Id = Risk, RiskCode = "RISK-1", ProjectId = PubProject, Title = "Risk", Description = "Risk", Category = "General",
            ProbabilityScore = 2, ImpactScore = 2, RiskScore = 4, RiskRating = RiskRating.Low, CreatedAt = now,
        });
        foreach (var (id, ws, project, ms) in new[] { (Item, Pub, PubProject, (Guid?)Ms), (PrivItem, Priv, PrivProject, null) })
        {
            var item = new ActionItem
            {
                Id = id, ActionId = "SW1-" + (id == Item ? "1" : "2"), Title = "Item", Description = "", WorkspaceId = ws, ProjectId = project,
                MilestoneId = ms, IsStandalone = false, Priority = ActionPriority.Medium, Status = ActionStatus.ToDo,
                StartDate = new DateTime(2030, 6, 3), DueDate = new DateTime(2030, 6, 28), CreatedAt = now, UpdatedAt = now,
            };
            item.Assignees.Add(new ActionItemAssignee { ActionItemId = id, UserId = member });
            db.ActionItems.Add(item);
        }
        await db.SaveChangesAsync();
    }
}
