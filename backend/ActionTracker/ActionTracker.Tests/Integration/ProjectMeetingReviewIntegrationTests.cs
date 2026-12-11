using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ActionTracker.Application.Common;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Services;
using ActionTracker.Application.Features.DocumentAi.Interfaces;
using ActionTracker.Application.Features.ProjectMeetings;
using ActionTracker.Application.Features.ProjectMeetings.DTOs;
using ActionTracker.Application.Features.ProjectMeetings.Interfaces;
using ActionTracker.Application.Features.ProjectMeetings.Services;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Permissions;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.ProjectMeetings;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-14 MM-3 through the real pipeline (EF InMemory; the claim's row lock and the rollback of a
/// refused create on SQL Server are <c>ProjectMeetingReviewLocalDbTests</c>). Meetings and their proposed
/// actions are put in place directly — no import, nothing queued, nothing sent to the ConverterAPI, and the
/// feature switched off throughout. A public workspace W1 (Lead, Additional, Bystander, Team, Other, Twin1,
/// Twin2 members), its project P (Draft, led by Lead, Additional an additional PM without
/// <c>ActionItems.Create</c>) with milestones M1 (the project's window) and M2 (10–14 June), a Completed
/// project PC, a private W2 with project PP led by PrivLead; an Admin in no workspace, a PM-role user
/// outside W1, a Viewer.
/// </summary>
[Collection(DocumentAiLogCaptureCollection.Name)]
public class ProjectMeetingReviewIntegrationTests : ProjectPeopleIntegrationTestBase, IClassFixture<ProjectMeetingFactory>
{
    private readonly ProjectMeetingFactory _factory;

    public ProjectMeetingReviewIntegrationTests(ProjectMeetingFactory factory) : base(factory)
    {
        _factory = factory;
        factory.DocumentAi.Enabled = false;                   // the review and the convert need no ConverterAPI
    }

    private static readonly DateTime Saturday = new(2030, 6, 8);
    private static readonly DateOnly MeetingDay = new(2025, 11, 24);
    private static DateOnly D(DateTime d) => DateOnly.FromDateTime(d);

    private sealed class Mw
    {
        public string N = "";
        public Guid W1, W2, P, PC, PP, M1, M2, M2Other;
        public Session Lead = null!, Additional = null!, Bystander = null!, Team = null!, Other = null!, Twin1 = null!, Twin2 = null!;
        public Session Outsider = null!, OutsiderPm = null!, PrivLead = null!, Admin = null!, Viewer = null!;
    }

    private async Task NameAsync(Session s, string first, string last)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.SingleAsync(u => u.Id == s.UserId);
        (user.FirstName, user.LastName, user.DisplayName) = (first, last, $"{first} {last}");
        await db.SaveChangesAsync();
    }

    private async Task<Mw> BuildAsync()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var w = new Mw
        {
            N = n,
            Lead       = await SignInAsync($"mm3.lead.{n}", AppRoles.ProjectManager),
            Additional = await SignInAsync($"mm3.add.{n}", AppRoles.ProjectManager),
            Bystander  = await SignInAsync($"mm3.by.{n}", AppRoles.ProjectManager),
            Team       = await SignInAsync($"mm3.team.{n}", AppRoles.TeamMember),
            Other      = await SignInAsync($"mm3.other.{n}", AppRoles.TeamMember),
            Twin1      = await SignInAsync($"mm3.twin1.{n}", AppRoles.TeamMember),
            Twin2      = await SignInAsync($"mm3.twin2.{n}", AppRoles.TeamMember),
            Outsider   = await SignInAsync($"mm3.out.{n}", AppRoles.TeamMember),
            OutsiderPm = await SignInAsync($"mm3.outpm.{n}", AppRoles.ProjectManager),
            PrivLead   = await SignInAsync($"mm3.priv.{n}", AppRoles.ProjectManager),
            Admin      = await SignInAsync($"mm3.admin.{n}", AppRoles.Admin),
            Viewer     = await SignInAsync($"mm3.viewer.{n}", AppRoles.Viewer),
        };
        await NameAsync(w.Lead, "Ahmed", $"Lead{n}");
        await NameAsync(w.Other, "Khalid", $"Rashid{n}");
        await NameAsync(w.Twin1, "Mariam", $"Ali{n}");
        await NameAsync(w.Twin2, "Mariam", $"Ali{n}");
        await NameAsync(w.Outsider, "Salem", $"Outsider{n}");

        w.W1 = await AddWorkspaceAsync("MM-3 W1", [], [w.Lead.UserId, w.Additional.UserId, w.Bystander.UserId, w.Team.UserId,
            w.Other.UserId, w.Twin1.UserId, w.Twin2.UserId, w.Viewer.UserId]);
        w.W2 = await AddWorkspaceAsync("MM-3 W2", [], [w.PrivLead.UserId], isPrivate: true);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var p = NewProject(w.W1, $"MM-3 P {n}", w.Lead.UserId);
        var pc = NewProject(w.W1, $"MM-3 PC {n}", w.Lead.UserId);
        pc.Status = ProjectStatus.Completed;
        var pp = NewProject(w.W2, $"MM-3 PP {n}", w.PrivLead.UserId);
        db.Projects.AddRange(p, pc, pp);
        db.ProjectMembers.Add(Member(p.Id, w.Additional.UserId, ProjectMemberRole.ProjectManager));
        (w.P, w.PC, w.PP) = (p.Id, pc.Id, pp.Id);

        var m1 = NewMilestone(p.Id, "M1");
        var m2 = NewMilestone(p.Id, "M2");
        (m2.PlannedStartDate, m2.PlannedDueDate, m2.SequenceOrder) = (new DateTime(2030, 6, 10), new DateTime(2030, 6, 14), 2);
        var other = NewMilestone(pc.Id, "Of PC");
        db.Milestones.AddRange(m1, m2, other);
        (w.M1, w.M2, w.M2Other) = (m1.Id, m2.Id, other.Id);

        // Additional manages P but lacks ActionItems.Create.
        db.UserPermissionOverrides.Add(new UserPermissionOverride
        {
            Id = Guid.NewGuid(), UserId = w.Additional.UserId, UserDisplayName = w.Additional.UserId,
            AreaId = PermissionCatalogSeeder.AreaActionItems, AreaName = "ActionItems",
            ActionId = PermissionCatalogSeeder.ActionCreate, ActionName = "Create", IsGranted = false, IsActive = true,
            CreatedBy = "integration-test",
        });
        await db.SaveChangesAsync();
        return w;
    }

    // ── Meetings put in place directly ───────────────────────────────────────

    private static ProjectMeetingAction Row(
        int sort, string text, string? owner = null, DateOnly? end = null, int status = 1, DateOnly? start = null,
        IEnumerable<string>? assignees = null, Guid? milestone = null, ActionPriority priority = ActionPriority.Medium) => new()
    {
        Id = Guid.NewGuid(), SortOrder = sort, ExtractedNumber = sort.ToString(), ExtractedDescription = text,
        ExtractedOwner = owner, ExtractedDueDate = end, ExtractedStatus = status,
        Title = text, Description = text, PlannedStart = start, PlannedEnd = end, Priority = priority, MilestoneId = milestone,
        AssigneeIdsJson = JsonSerializer.Serialize((assignees ?? Array.Empty<string>()).ToList()),
    };

    private async Task<Guid> MeetingAsync(
        Guid projectId, string uploader, IEnumerable<ProjectMeetingAction> rows, string title = "Steering committee",
        string? number = "7/2026", DateOnly? date = null, bool noDate = false,
        ProjectMeetingStatus status = ProjectMeetingStatus.ReadyForReview, IEnumerable<CheckedAttendee>? attendees = null)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var meeting = new ProjectMeeting
        {
            Id = Guid.NewGuid(), ProjectId = projectId, Title = title, MeetingNumber = number,
            MeetingDate = noDate ? null : date ?? MeetingDay, Status = status, FileSha256 = Guid.NewGuid().ToString("N"),
            PromptVersion = "committee-sample-2026-12", UploadedByUserId = uploader, ReadyAt = DateTime.UtcNow,
            ExtractionJson = new CheckedMinutes { Attendees = (attendees ?? Array.Empty<CheckedAttendee>()).ToList() }.ToJson(),
        };
        foreach (var row in rows)
        {
            row.MeetingId = meeting.Id;
            meeting.Actions.Add(row);
        }
        db.ProjectMeetings.Add(meeting);
        await db.SaveChangesAsync();
        return meeting.Id;
    }

    private static CheckedAttendee Attendee(string name, string? number) => new(number, name, null, null, null, null, false, true);

    private static string Url(Guid p, Guid m) => $"/api/projects/{p}/meetings/{m}";

    private async Task<MeetingReviewDto> ReviewAsync(Session s, Guid p, Guid m)
    {
        var r = await SendAsync(HttpMethod.Get, Url(p, m) + "/review", s);
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return await ReadAsync<MeetingReviewDto>(r);
    }

    private Task<HttpResponseMessage> ConvertAsync(Session s, Guid p, Guid m, params Guid[] rows) =>
        SendAsync(HttpMethod.Post, Url(p, m) + "/convert", s, new { actionIds = rows });

    private async Task<MeetingConvertResultDto> ConvertedAsync(Session s, Guid p, Guid m, params Guid[] rows)
    {
        var r = await ConvertAsync(s, p, m, rows);
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return await ReadAsync<MeetingConvertResultDto>(r);
    }

    private Task<HttpResponseMessage> PutRowAsync(Session s, Guid p, Guid m, Guid row, object body) =>
        SendAsync(HttpMethod.Put, Url(p, m) + $"/actions/{row}", s, body);

    private static object RowBody(string title, IEnumerable<string> assignees, DateTime? start, DateTime? end, Guid? milestone = null,
        string priority = "high", string? description = null) => new
    {
        title, description = description ?? $"{title} — details", assigneeIds = assignees.ToArray(),
        plannedStart = start is { } s ? D(s) : (DateOnly?)null, plannedEnd = end is { } e ? D(e) : (DateOnly?)null,
        priority, milestoneId = milestone,
    };

    private async Task<ProjectMeetingAction> StoredRowAsync(Guid id)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.ProjectMeetingActions.IgnoreQueryFilters().AsNoTracking().SingleAsync(a => a.Id == id);
    }

    private async Task<ProjectMeeting> StoredMeetingAsync(Guid id)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.ProjectMeetings.IgnoreQueryFilters().AsNoTracking().SingleAsync(a => a.Id == id);
    }

    private async Task<int> ItemsTitledAsync(string title)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.ActionItems.IgnoreQueryFilters().CountAsync(a => a.Title == title);
    }

    /// <summary>The text a client shows for an answer: <c>message</c>, else <c>detail</c>.</summary>
    private static async Task<string?> ReasonAsync(HttpResponseMessage r)
    {
        var body = JsonNode.Parse(await r.Content.ReadAsStringAsync())!;
        return (string?)body["message"] ?? (string?)body["detail"];
    }

    /// <summary>The web form's body with the same values; a value not given is left out (as the form does), not sent as null.</summary>
    private static Dictionary<string, object?> WebBody(Mw w, string title, IEnumerable<string> assignees, DateTime? start, DateTime? end,
        Guid? milestone, string status = "toDo", string priority = "high", string? description = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["workspaceId"] = w.W1, ["projectId"] = w.P, ["milestoneId"] = milestone, ["title"] = title,
            ["description"] = description ?? $"{title} — details", ["assigneeIds"] = assignees.ToArray(),
            ["startDate"] = start, ["dueDate"] = end, ["priority"] = priority, ["status"] = status,
        };
        foreach (var key in body.Where(kv => kv.Value is null).Select(kv => kv.Key).ToList()) body.Remove(key);
        return body;
    }

    private RecordingEmailSender Mail => (RecordingEmailSender)Factory.Services.GetRequiredService<IEmailSender>();

    // ── The review ───────────────────────────────────────────────────────────

    [Fact]
    public async Task The_review_lists_each_row_with_owner_suggestions_flags_milestones_and_the_pool()
    {
        var w = await BuildAsync();
        var rows = new[]
        {
            Row(1, $"Prepare the budget {w.N}", owner: $"Dr. Khalid Rashid{w.N}", end: D(End)),
            Row(2, $"Shared name {w.N}", owner: $"Ms. Mariam Ali{w.N}", end: D(End)),
            Row(3, $"Department {w.N}", owner: "IT Department", end: D(End)),
            Row(4, $"Outside the pool {w.N}", owner: $"Salem Outsider{w.N}"),
            Row(5, $"Completed there {w.N}", owner: $"Khalid Rashid{w.N}, Ahmed Lead{w.N}", end: D(End), status: 3),
            Row(6, $"On a Saturday {w.N}", end: D(Saturday), assignees: new[] { w.Other.UserId }),
            Row(7, $"Outside M2 {w.N}", end: D(End), start: D(Start), assignees: new[] { w.Other.UserId }, milestone: w.M2),
        };
        var m = await MeetingAsync(w.P, w.Lead.UserId, rows);

        var review = await ReviewAsync(w.Lead, w.P, m);
        (review.MeetingId, review.ProjectId, review.Status, review.Title, review.MeetingNumber, review.MeetingDate)
            .Should().Be((m, w.P, ProjectMeetingStatus.ReadyForReview, "Steering committee", "7/2026", MeetingDay));
        review.SourceReference.Should().Be("MoM 7/2026");
        review.SourceDateProblem.Should().BeNull();
        (review.CanEdit, review.CanConvert, review.CanComplete, review.CanReopen).Should().Be((true, true, true, false));
        review.ClosedReason.Should().BeNull();
        (review.ProposedCount, review.CreatedCount, review.SkippedCount).Should().Be((7, 0, 0));
        review.Milestones.Select(x => (x.Id, x.PlannedStart, x.PlannedDue, x.IsGeneral)).Should().Equal(
            (w.M1, D(Start), D(End), false), (w.M2, new DateOnly(2030, 6, 10), new DateOnly(2030, 6, 14), false));
        review.AssignableUsers.Select(u => u.UserId).Should().Contain(new[] { w.Lead.UserId, w.Other.UserId, w.Twin1.UserId, w.Twin2.UserId })
            .And.NotContain(w.Outsider.UserId);
        review.Actions.Select(a => a.Id).Should().Equal(rows.Select(r => r.Id));

        var a = review.Actions;
        a[0].OwnerSuggestions.Should().ContainSingle().Which.Kind.Should().Be("match");
        a[0].SuggestedAssigneeIds.Should().Equal(w.Other.UserId);
        a[0].AssigneeIds.Should().BeEmpty("a suggestion is not an assignment");
        a[0].Flags.NeedsAssignee.Should().BeTrue();
        a[0].Flags.Blocked.Should().BeTrue();
        a[0].StartsTicked.Should().BeFalse();

        a[1].OwnerSuggestions.Single().Kind.Should().Be("candidates");
        a[1].OwnerSuggestions.Single().Users.Select(u => u.UserId).Should().BeEquivalentTo(new[] { w.Twin1.UserId, w.Twin2.UserId });
        a[1].SuggestedAssigneeIds.Should().BeEmpty("two people share the name");

        a[2].OwnerSuggestions.Single().Kind.Should().Be("department");
        a[2].SuggestedAssigneeIds.Should().BeEmpty();

        a[3].OwnerSuggestions.Single().Kind.Should().Be("none", "the owner is a user of the application but not in the pool");
        a[3].Flags.NeedsDate.Should().BeTrue();

        a[4].OwnerSuggestions.Select(s => s.Kind).Should().Equal("match", "match");
        a[4].SuggestedAssigneeIds.Should().Equal(w.Other.UserId, w.Lead.UserId);
        a[4].Flags.CompletedInMinutes.Should().BeTrue();
        a[4].StartsTicked.Should().BeFalse();

        a[5].Flags.NonWorkingDate.Should().NotBeNull();
        a[5].Flags.Blocked.Should().BeTrue();
        a[6].Flags.OutsideMilestone.Should().NotBeNull();
        a[6].Flags.NonWorkingDate.Should().BeNull();

        // Everything a suggestion names is in the pool.
        var pool = review.AssignableUsers.Select(u => u.UserId).ToHashSet();
        review.Actions.SelectMany(x => x.OwnerSuggestions).SelectMany(s => s.Users).Should().OnlyContain(u => pool.Contains(u.UserId));
        review.Actions.SelectMany(x => x.SuggestedAssigneeIds).Should().OnlyContain(id => pool.Contains(id));
    }

    [Fact]
    public async Task The_date_flags_are_the_existing_rules_own_messages()
    {
        var w = await BuildAsync();
        var title = $"MM-3 flags {w.N}";
        var saturday = Row(1, title, end: D(Saturday), assignees: new[] { w.Other.UserId });
        var outside = Row(2, title, end: D(End), start: D(Start), assignees: new[] { w.Other.UserId }, milestone: w.M2);
        var review = await ReviewAsync(w.Lead, w.P, await MeetingAsync(w.P, w.Lead.UserId, new[] { saturday, outside }));

        var webSaturday = await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead,
            WebBody(w, title, new[] { w.Other.UserId }, null, Saturday, null));
        webSaturday.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        review.Actions[0].Flags.NonWorkingDate.Should().Be(await ReasonAsync(webSaturday));

        var webOutside = await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead,
            WebBody(w, title, new[] { w.Other.UserId }, Start, End, w.M2));
        webOutside.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        review.Actions[1].Flags.OutsideMilestone.Should().Be(await ReasonAsync(webOutside));
        (await ItemsTitledAsync(title)).Should().Be(0);
    }

    [Fact]
    public async Task Attendees_of_the_same_minutes_settle_a_part_of_a_name_by_employee_number()
    {
        var w = await BuildAsync();
        using (var scope = Factory.Services.CreateScope())
        {
            // The account's names are enough without the HR copy; the HR copy is empty on InMemory.
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.KuEmployeeInfo.CountAsync()).Should().Be(0);
        }
        var rows = new[] { Row(1, $"Settled {w.N}", owner: "Dr. Khalid", end: D(End)) };
        var m = await MeetingAsync(w.P, w.Lead.UserId, rows, attendees: new[] { Attendee($"Khalid Rashid{w.N}", null) });

        var suggestion = (await ReviewAsync(w.Lead, w.P, m)).Actions.Single().OwnerSuggestions.Single();
        (suggestion.Kind, suggestion.MatchedBy).Should().Be(("match", MeetingOwnerMatcher.ByAttendee));
        suggestion.Users.Single().UserId.Should().Be(w.Other.UserId);
    }

    // ── Convert = the web form ───────────────────────────────────────────────

    [Fact]
    public async Task An_item_created_here_differs_from_a_web_form_item_only_in_its_source_fields_and_its_row_link()
    {
        var w = await BuildAsync();
        var title = $"MM-3 same as web {w.N}";
        var row = Row(1, title, status: 2);
        var m = await MeetingAsync(w.P, w.Lead.UserId, new[] { row });
        var assignees = new[] { w.Lead.UserId, w.Other.UserId };
        (await PutRowAsync(w.Lead, w.P, m, row.Id, RowBody(title, assignees, Start, End, w.M1))).StatusCode.Should().Be(HttpStatusCode.OK);

        var result = await ConvertedAsync(w.Lead, w.P, m, row.Id);
        var outcome = result.Results.Single();
        (outcome.Outcome, outcome.AlreadyCreated, result.Created, result.Refused).Should().Be(("created", false, 1, 0));
        var item = await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Get, $"/api/action-items/{outcome.ActionItemId}", w.Lead));
        outcome.ActionItemCode.Should().Be(item.ActionId);

        // The web form with the same values, as the same person.
        var web = await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead,
            WebBody(w, title, assignees, Start, End, w.M1, status: "inProgress"));
        web.StatusCode.Should().Be(HttpStatusCode.Created);
        var webItem = await ReadAsync<ActionItemResponseDto>(
            await SendAsync(HttpMethod.Get, $"/api/action-items/{(await ReadAsync<ActionItemResponseDto>(web)).Id}", w.Lead));

        item.Should().BeEquivalentTo(webItem, o => o
            .Excluding(x => x.Id).Excluding(x => x.ActionId).Excluding(x => x.CreatedAt).Excluding(x => x.UpdatedAt)
            .Excluding(x => x.Source).Excluding(x => x.SourceCode).Excluding(x => x.SourceLabel)
            .Excluding(x => x.SourceReference).Excluding(x => x.SourceDate));
        (item.Source, item.SourceReference, item.SourceDate).Should().Be((ActionSource.Meeting, "MoM 7/2026", MeetingReviewRules.Day(MeetingDay)));
        webItem.Source.Should().Be(ActionSource.Manual);
        item.Status.Should().Be(ActionStatus.InProgress, "Q10: In Progress in the minutes");

        // The stored rows: the same creator, workspace, project, milestone, assignees and dates.
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var both = await db.ActionItems.IgnoreQueryFilters().AsNoTracking().Include(i => i.Assignees)
                .Where(i => i.Id == item.Id || i.Id == webItem.Id).ToListAsync();
            var (mine, theirs) = (both.Single(i => i.Id == item.Id), both.Single(i => i.Id == webItem.Id));
            mine.Should().BeEquivalentTo(theirs, o => o
                .Including(x => x.CreatedByUserId).Including(x => x.WorkspaceId).Including(x => x.ProjectId)
                .Including(x => x.MilestoneId).Including(x => x.IsStandalone).Including(x => x.StartDate).Including(x => x.DueDate)
                .Including(x => x.BaselineStartDate).Including(x => x.BaselineDueDate).Including(x => x.ActualStartDate)
                .Including(x => x.Priority).Including(x => x.Status).Including(x => x.Description).Including(x => x.IsDeleted));
            mine.Assignees.Select(x => x.UserId).Should().BeEquivalentTo(theirs.Assignees.Select(x => x.UserId));
        }

        // The same e-mails and in-app notifications, to the same people.
        var mailMine = await Mail.WaitForAsync(e => e.RelatedEntityId == item.Id, count: 2);
        var mailWeb = await Mail.WaitForAsync(e => e.RelatedEntityId == webItem.Id, count: 2);
        mailMine.Select(e => (e.TemplateKey, string.Join(";", e.Recipients.Order()), e.TriggeredByUserId)).Should()
            .BeEquivalentTo(mailWeb.Select(e => (e.TemplateKey, string.Join(";", e.Recipients.Order()), e.TriggeredByUserId)));
        mailMine.Select(e => e.TemplateKey).Should().BeEquivalentTo(new[] { "ActionItem.Created", "ActionItem.Assigned" });
        var notified = await NotificationsAsync(item.Id, webItem.Id);
        notified[item.Id].Should().BeEquivalentTo(notified[webItem.Id]);
        notified[item.Id].Should().ContainSingle().Which.Should().Be((w.Other.UserId, "New Action Item Assigned", "Assigned", w.Lead.UserId));

        // The row link.
        var stored = await StoredRowAsync(row.Id);
        (stored.State, stored.CreatedActionItemId, stored.LastError).Should().Be((ProjectMeetingActionState.Created, item.Id, (string?)null));
        stored.CreatedItemAt.Should().NotBeNull();
        (await StoredMeetingAsync(m)).Status.Should().Be(ProjectMeetingStatus.Completed, "no row is left proposed");
        result.Review.Status.Should().Be(ProjectMeetingStatus.Completed);
        result.Review.Actions.Single().CreatedActionItemCode.Should().Be(item.ActionId);
    }

    private async Task<Dictionary<Guid, List<(string, string, string, string?)>>> NotificationsAsync(params Guid[] items)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var rows = await db.AppNotifications.AsNoTracking().Where(n => n.RelatedEntityId != null && items.Contains(n.RelatedEntityId.Value)).ToListAsync();
            var byItem = items.ToDictionary(i => i, i => rows.Where(r => r.RelatedEntityId == i)
                .Select(r => (r.UserId, r.Title, r.ActionType, r.CreatedByUserId)).ToList());
            if (byItem.Values.All(v => v.Count > 0) || DateTime.UtcNow > until) return byItem;
            await Task.Delay(50);
        }
    }

    [Fact]
    public async Task No_milestone_chosen_places_the_item_in_the_General_milestone_as_the_web_form_does()
    {
        var w = await BuildAsync();
        var title = $"MM-3 general {w.N}";
        var row = Row(1, title, end: D(End), assignees: new[] { w.Other.UserId });
        var m = await MeetingAsync(w.P, w.Lead.UserId, new[] { row });

        var outcome = (await ConvertedAsync(w.Lead, w.P, m, row.Id)).Results.Single();
        outcome.Outcome.Should().Be("created");
        var web = await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead,
            WebBody(w, title, new[] { w.Other.UserId }, null, End, null, priority: "medium")));
        var item = await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Get, $"/api/action-items/{outcome.ActionItemId}", w.Lead));
        item.MilestoneId.Should().NotBeNull().And.Be(web.MilestoneId, "both go to the project's one General milestone");
    }

    // ── Once per row ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Converting_twice_or_five_times_at_once_creates_one_item_per_row()
    {
        var w = await BuildAsync();
        var once = Row(1, $"MM-3 twice {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        var racing = Row(2, $"MM-3 at once {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        var spare = Row(3, $"MM-3 spare {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        var m = await MeetingAsync(w.P, w.Lead.UserId, new[] { once, racing, spare });

        var first = (await ConvertedAsync(w.Lead, w.P, m, once.Id)).Results.Single();
        var second = (await ConvertedAsync(w.Lead, w.P, m, once.Id, once.Id)).Results.Single();
        (second.Outcome, second.AlreadyCreated, second.ActionItemId, second.ActionItemCode)
            .Should().Be(("created", true, first.ActionItemId, first.ActionItemCode));
        (await ItemsTitledAsync(once.Title)).Should().Be(1);

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => ConvertAsync(w.Lead, w.P, m, racing.Id)));
        answers.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
        var rows = (await Task.WhenAll(answers.Select(ReadAsync<MeetingConvertResultDto>))).Select(r => r.Results.Single()).ToList();
        rows.Should().OnlyContain(r => r.Outcome == "created");
        rows.Count(r => !r.AlreadyCreated).Should().Be(1);
        (await ItemsTitledAsync(racing.Title)).Should().Be(1);
        (await StoredRowAsync(racing.Id)).CreatedActionItemId.Should().NotBeNull();
    }

    // ── Refusals: the web route's status and message, case by case ───────────

    [Fact]
    public async Task Each_refusal_carries_the_web_route_s_status_and_message_and_leaves_the_row_proposed_with_it()
    {
        var w = await BuildAsync();
        var t = $"MM-3 refused {w.N}";
        var other = new[] { w.Other.UserId };
        var saturday = Row(1, t, end: D(Saturday), assignees: other);
        var outside = Row(2, t, start: D(Start), end: D(End), assignees: other, milestone: w.M2);
        var noEnd = Row(3, t, assignees: other);
        var nobody = Row(4, t, end: D(End));
        var goneMilestone = Row(5, t, end: D(End), assignees: other, milestone: w.M1);
        var good = Row(6, $"MM-3 fine {w.N}", end: D(End), assignees: other);
        var m = await MeetingAsync(w.P, w.Lead.UserId, new[] { saturday, outside, noEnd, nobody, goneMilestone, good });

        // The milestone chosen is removed after the choice.
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var ms = await db.Milestones.SingleAsync(x => x.Id == w.M1);
            ms.IsDeleted = true;
            await db.SaveChangesAsync();
        }

        var result = await ConvertedAsync(w.Lead, w.P, m, saturday.Id, outside.Id, noEnd.Id, nobody.Id, goneMilestone.Id, good.Id);
        result.Results.Select(r => r.ActionId).Should().Equal(saturday.Id, outside.Id, noEnd.Id, nobody.Id, goneMilestone.Id, good.Id);
        (result.Created, result.Refused).Should().Be((1, 5), "one row's refusal does not stop the others");
        result.Results[5].Outcome.Should().Be("created");

        var web = new[]
        {
            WebBody(w, t, other, null, Saturday, null),
            WebBody(w, t, other, Start, End, w.M2),
            WebBody(w, t, other, null, null, null),
            WebBody(w, t, Array.Empty<string>(), null, End, null),
            WebBody(w, t, other, null, End, w.M1),
        };
        for (var i = 0; i < web.Length; i++)
        {
            var answer = await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead, web[i]);
            var row = result.Results[i];
            row.Outcome.Should().Be("refused");
            row.Status.Should().Be((int)answer.StatusCode, $"case {i}");
            var body = JsonNode.Parse(await answer.Content.ReadAsStringAsync())!;
            if (body["errors"] is JsonObject errors)
            {
                row.Message.Should().Be((string?)body["title"]);
                row.Errors.Should().NotBeNull();
                row.Errors!.ToDictionary(kv => kv.Key, kv => string.Join("|", kv.Value)).Should().BeEquivalentTo(
                    errors.ToDictionary(kv => kv.Key, kv => string.Join("|", kv.Value!.AsArray().Select(x => (string?)x))), $"case {i}");
            }
            else
            {
                row.Message.Should().NotBeNullOrEmpty().And.Be(await ReasonAsync(answer), $"case {i}");
            }

            var stored = await StoredRowAsync(row.ActionId);
            (stored.State, stored.CreatedActionItemId, stored.CreatedItemAt).Should().Be((ProjectMeetingActionState.Proposed, (Guid?)null, (DateTime?)null));
            stored.LastError.Should().Be(row.Message);
        }
        result.Results[2].Errors!.Keys.Should().Contain("DueDate");
        result.Results[3].Errors!.Keys.Should().Contain("AssigneeIds");
        (await ItemsTitledAsync(t)).Should().Be(0);
        result.Review.Status.Should().Be(ProjectMeetingStatus.ReadyForReview, "rows are still proposed");
        result.Review.Actions.First(a => a.Id == saturday.Id).LastError.Should().Be(result.Results[0].Message);
    }

    [Fact]
    public async Task A_person_who_left_the_pool_since_is_refused_with_the_pool_rule()
    {
        var w = await BuildAsync();
        var title = $"MM-3 left {w.N}";
        var row = Row(1, title, end: D(End), assignees: new[] { w.Outsider.UserId });
        var m = await MeetingAsync(w.P, w.Lead.UserId, new[] { row });

        var refused = (await ConvertedAsync(w.Lead, w.P, m, row.Id)).Results.Single();
        (refused.Outcome, refused.Status, refused.Message).Should().Be(("refused", 400, MeetingReviewRules.AssigneeNotInPoolMessage));
        (await StoredRowAsync(row.Id)).LastError.Should().Be(MeetingReviewRules.AssigneeNotInPoolMessage);
        (await ItemsTitledAsync(title)).Should().Be(0);

        var put = await PutRowAsync(w.Lead, w.P, m, row.Id, RowBody(title, new[] { w.Outsider.UserId }, null, End));
        put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(put)).Should().Be(MeetingReviewRules.AssigneeNotInPoolMessage);
    }

    [Fact]
    public async Task A_missing_or_future_meeting_date_or_a_closed_project_refuses_the_whole_request()
    {
        var w = await BuildAsync();
        var row = Row(1, $"MM-3 whole {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        var noDate = await MeetingAsync(w.P, w.Lead.UserId, new[] { row }, noDate: true);
        var missing = await ConvertAsync(w.Lead, w.P, noDate, row.Id);
        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(missing)).Should().Be(MeetingReviewRules.MeetingDateMissingMessage);
        (await ReviewAsync(w.Lead, w.P, noDate)).SourceDateProblem.Should().Be(MeetingReviewRules.MeetingDateMissingMessage);

        var later = new DateOnly(2099, 1, 1);
        var row2 = Row(1, $"MM-3 future {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        var future = await MeetingAsync(w.P, w.Lead.UserId, new[] { row2 }, date: later);
        var futureAnswer = await ConvertAsync(w.Lead, w.P, future, row2.Id);
        futureAnswer.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(futureAnswer)).Should().Be(MeetingReviewRules.MeetingDateFutureMessage(later));

        var row3 = Row(1, $"MM-3 closed {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        var closed = await MeetingAsync(w.PC, w.Lead.UserId, new[] { row3 });
        var closedAnswer = await ConvertAsync(w.Lead, w.PC, closed, row3.Id);
        var webClosed = await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead, new
        {
            workspaceId = w.W1, projectId = w.PC, title = "x", assigneeIds = new[] { w.Other.UserId }, dueDate = End, priority = "high",
        });
        closedAnswer.StatusCode.Should().Be(HttpStatusCode.Conflict).And.Be(webClosed.StatusCode);
        (await MessageAsync(closedAnswer)).Should().NotBeNullOrEmpty().And.Be(await ReasonAsync(webClosed));

        var empty = await ConvertAsync(w.Lead, w.P, noDate);
        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        foreach (var id in new[] { row.Id, row2.Id, row3.Id })
            (await StoredRowAsync(id)).State.Should().Be(ProjectMeetingActionState.Proposed);
    }

    // ── The reviewer's corrections; skip, complete, re-open ──────────────────

    [Fact]
    public async Task The_reviewer_corrects_the_meeting_and_the_rows_written_from_it_follow()
    {
        var w = await BuildAsync();
        var untouched = Row(1, "First");
        untouched.Description = ProjectMeetingRules.ActionDescription("First", null, "Steering committee", MeetingDay, null, null);
        var changed = Row(2, "Second");
        changed.Description = "Written by the reviewer.";
        var m = await MeetingAsync(w.P, w.Lead.UserId, new[] { untouched, changed });

        var put = await SendAsync(HttpMethod.Put, Url(w.P, m), w.Lead, new { title = "  Board   meeting ", meetingNumber = "12", meetingDate = new DateOnly(2025, 12, 1) });
        put.StatusCode.Should().Be(HttpStatusCode.OK);
        var review = await ReadAsync<MeetingReviewDto>(put);
        (review.Title, review.MeetingNumber, review.MeetingDate, review.SourceReference)
            .Should().Be(("Board meeting", "12", new DateOnly(2025, 12, 1), "MoM 12"));
        review.Actions[0].Description.Should().Be(ProjectMeetingRules.ActionDescription("First", null, "Board meeting", new DateOnly(2025, 12, 1), null, null));
        review.Actions[1].Description.Should().Be("Written by the reviewer.");

        (await SendAsync(HttpMethod.Put, Url(w.P, m), w.Lead, new { title = " " })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await SendAsync(HttpMethod.Put, Url(w.P, m), w.Lead, new { title = "x", meetingNumber = new string('9', 51) }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await StoredMeetingAsync(m)).Title.Should().Be("Board meeting");
    }

    [Fact]
    public async Task The_row_fields_are_checked_against_their_columns_the_pool_and_the_project_s_milestones()
    {
        var w = await BuildAsync();
        var row = Row(1, "Row");
        var m = await MeetingAsync(w.P, w.Lead.UserId, new[] { row });
        var ok = await PutRowAsync(w.Lead, w.P, m, row.Id, RowBody("  Clean   title ", new[] { w.Other.UserId, w.Other.UserId.ToUpperInvariant() }, Start, End, w.M2));
        ok.StatusCode.Should().Be(HttpStatusCode.OK);
        var a = (await ReadAsync<MeetingReviewDto>(ok)).Actions.Single();
        (a.Title, a.PlannedStart, a.PlannedEnd, a.Priority, a.MilestoneId).Should().Be(("Clean title", D(Start), D(End), ActionPriority.High, w.M2));
        a.AssigneeIds.Should().Equal(w.Other.UserId);

        async Task Refused(object body, string? message = null)
        {
            var r = await PutRowAsync(w.Lead, w.P, m, row.Id, body);
            r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            if (message is not null) (await MessageAsync(r)).Should().Be(message);
        }
        await Refused(RowBody(new string('t', 256), Array.Empty<string>(), null, End), MeetingReviewRules.TooLongMessage("Title", 255));
        await Refused(RowBody("x", Array.Empty<string>(), null, End, description: new string('d', 5001)));
        await Refused(new { title = "x" }, MeetingReviewRules.PriorityMessage);
        await Refused(RowBody("x", Array.Empty<string>(), null, End, w.M2Other), ActionItemService.MilestoneOfAnotherProject);
        await Refused(RowBody("x", Enumerable.Range(0, 51).Select(i => $"u{i}"), null, End), MeetingReviewRules.TooManyAssigneesMessage);
        (await StoredRowAsync(row.Id)).Title.Should().Be("Clean title");

        (await PutRowAsync(w.Lead, w.P, m, Guid.NewGuid(), RowBody("x", Array.Empty<string>(), null, End))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Skip_unskip_complete_and_re_open()
    {
        var w = await BuildAsync();
        var r1 = Row(1, $"One {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        var r2 = Row(2, $"Two {w.N}");
        var r3 = Row(3, $"Three {w.N}");
        var m = await MeetingAsync(w.P, w.Lead.UserId, new[] { r1, r2, r3 });
        string U(Guid row, string what) => Url(w.P, m) + $"/actions/{row}/{what}";

        (await SendAsync(HttpMethod.Patch, U(r2.Id, "skip"), w.Lead)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await StoredRowAsync(r2.Id)).State.Should().Be(ProjectMeetingActionState.Skipped);
        var skippedConvert = (await ConvertedAsync(w.Lead, w.P, m, r2.Id)).Results.Single();
        (skippedConvert.Outcome, skippedConvert.Status, skippedConvert.Message).Should().Be(("refused", 409, MeetingReviewRules.RowSkippedMessage));
        (await PutRowAsync(w.Lead, w.P, m, r2.Id, RowBody("Edited while skipped", Array.Empty<string>(), null, End))).StatusCode.Should().Be(HttpStatusCode.OK);

        (await ConvertedAsync(w.Lead, w.P, m, r1.Id)).Created.Should().Be(1);
        (await PutRowAsync(w.Lead, w.P, m, r1.Id, RowBody("x", Array.Empty<string>(), null, End))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await SendAsync(HttpMethod.Patch, U(r1.Id, "skip"), w.Lead)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Skipping the last proposed row finishes the review.
        var last = await SendAsync(HttpMethod.Patch, U(r3.Id, "skip"), w.Lead);
        (await ReadAsync<MeetingReviewDto>(last)).Status.Should().Be(ProjectMeetingStatus.Completed);
        (await StoredMeetingAsync(m)).CompletedAt.Should().NotBeNull();

        // A finished review is read-only until re-opened.
        var finished = await SendAsync(HttpMethod.Patch, U(r3.Id, "unskip"), w.Lead);
        finished.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(finished)).Should().Be(MeetingReviewRules.FinishedMessage);
        (await SendAsync(HttpMethod.Post, Url(w.P, m) + "/complete", w.Lead)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var reopened = await ReadAsync<MeetingReviewDto>(await SendAsync(HttpMethod.Post, Url(w.P, m) + "/reopen", w.Lead));
        (reopened.Status, reopened.ProposedCount, reopened.CreatedCount, reopened.SkippedCount).Should().Be((ProjectMeetingStatus.ReadyForReview, 0, 1, 2));
        (await SendAsync(HttpMethod.Post, Url(w.P, m) + "/reopen", w.Lead)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await SendAsync(HttpMethod.Patch, U(r3.Id, "unskip"), w.Lead)).StatusCode.Should().Be(HttpStatusCode.OK);

        var completed = await ReadAsync<MeetingReviewDto>(await SendAsync(HttpMethod.Post, Url(w.P, m) + "/complete", w.Lead));
        (completed.Status, completed.ProposedCount, completed.SkippedCount).Should().Be((ProjectMeetingStatus.Completed, 0, 2));
    }

    [Fact]
    public async Task On_a_closed_project_the_review_reads_and_completes_but_changes_nothing_else()
    {
        var w = await BuildAsync();
        var row = Row(1, $"Closed {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        var m = await MeetingAsync(w.PC, w.Lead.UserId, new[] { row });

        var review = await ReviewAsync(w.Lead, w.PC, m);
        (review.CanEdit, review.CanConvert, review.CanComplete, review.CanReopen).Should().Be((false, false, true, false));
        review.ClosedReason.Should().Be(ProjectContentRules.ClosedReason(ProjectStatus.Completed));

        foreach (var (method, url, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Put, Url(w.PC, m), new { title = "x" }),
            (HttpMethod.Put, Url(w.PC, m) + $"/actions/{row.Id}", RowBody("x", Array.Empty<string>(), null, End)),
            (HttpMethod.Patch, Url(w.PC, m) + $"/actions/{row.Id}/skip", null),
            (HttpMethod.Post, Url(w.PC, m) + "/convert", new { actionIds = new[] { row.Id } }),
        })
        {
            var r = await SendAsync(method, url, w.Lead, body);
            r.StatusCode.Should().Be(HttpStatusCode.Conflict, url);
            (await MessageAsync(r)).Should().Be(review.ClosedReason);
        }
        (await SendAsync(HttpMethod.Post, Url(w.PC, m) + "/complete", w.Lead)).StatusCode.Should().Be(HttpStatusCode.OK);
        var reopen = await SendAsync(HttpMethod.Post, Url(w.PC, m) + "/reopen", w.Lead);
        reopen.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(reopen)).Should().Be(review.ClosedReason);
    }

    // ── Possibly already tracked (Q12) ───────────────────────────────────────

    [Fact]
    public async Task A_row_like_an_item_created_from_another_meeting_of_the_project_is_flagged_while_the_item_is_seen()
    {
        var w = await BuildAsync();
        var text = $"Prepare the budget {w.N}";
        var first = Row(1, text, end: D(End), assignees: new[] { w.Other.UserId });
        var m1 = await MeetingAsync(w.P, w.Lead.UserId, new[] { first });
        var created = (await ConvertedAsync(w.Lead, w.P, m1, first.Id)).Results.Single();

        var again = Row(1, $"  prepare the BUDGET, {w.N}! ", end: D(End), assignees: new[] { w.Other.UserId });
        var unrelated = Row(2, $"Something else {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        var m2 = await MeetingAsync(w.P, w.Lead.UserId, new[] { again, unrelated });

        var review = await ReviewAsync(w.Lead, w.P, m2);
        var tracked = review.Actions[0].Flags.PossiblyTracked;
        tracked.Should().NotBeNull();
        (tracked!.ActionItemId, tracked.ActionItemCode, tracked.Title).Should().Be((created.ActionItemId!.Value, created.ActionItemCode!, text));
        review.Actions[0].StartsTicked.Should().BeFalse();
        review.Actions[1].Flags.PossiblyTracked.Should().BeNull();
        review.Actions[1].StartsTicked.Should().BeTrue();

        // The first meeting removed: its item is still tracked.
        (await SendAsync(HttpMethod.Delete, $"/api/projects/{w.P}/meetings/{m1}", w.Lead)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ReviewAsync(w.Lead, w.P, m2)).Actions[0].Flags.PossiblyTracked.Should().NotBeNull();

        // The item deleted: never named.
        (await SendAsync(HttpMethod.Delete, $"/api/action-items/{created.ActionItemId}", w.Lead)).IsSuccessStatusCode.Should().BeTrue();
        (await ReviewAsync(w.Lead, w.P, m2)).Actions[0].Flags.PossiblyTracked.Should().BeNull();
    }

    // ── Who ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Rights_404_for_whoever_cannot_see_403_for_whoever_does_not_manage_or_lacks_the_permissions()
    {
        var w = await BuildAsync();
        var row = Row(1, $"Rights {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        var m = await MeetingAsync(w.P, w.Lead.UserId, new[] { row });
        var prow = Row(1, $"Private {w.N}", end: D(End), assignees: new[] { w.PrivLead.UserId });
        var pm = await MeetingAsync(w.PP, w.PrivLead.UserId, new[] { prow });

        (HttpMethod, string, object?)[] Routes(Guid p, Guid meeting, Guid r) => new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, Url(p, meeting) + "/review", null),
            (HttpMethod.Put, Url(p, meeting), new { title = "x" }),
            (HttpMethod.Put, Url(p, meeting) + $"/actions/{r}", RowBody("x", Array.Empty<string>(), null, End)),
            (HttpMethod.Patch, Url(p, meeting) + $"/actions/{r}/skip", null),
            (HttpMethod.Patch, Url(p, meeting) + $"/actions/{r}/unskip", null),
            (HttpMethod.Post, Url(p, meeting) + "/complete", null),
            (HttpMethod.Post, Url(p, meeting) + "/reopen", null),
            (HttpMethod.Post, Url(p, meeting) + "/convert", new { actionIds = new[] { r } }),
        };

        // A public workspace's project is seen by every signed-in user (the query filters hide private
        // workspaces only — MM-2's meeting routes alike): outside W1 or not, whoever does not manage gets 403.
        foreach (var (method, url, body) in Routes(w.P, m, row.Id))
        {
            (await StatusAsync(method, url, w.OutsiderPm, body)).Should().Be(HttpStatusCode.Forbidden, url);
            (await StatusAsync(method, url, w.Bystander, body)).Should().Be(HttpStatusCode.Forbidden, url);
            (await StatusAsync(method, url, w.Team, body)).Should().Be(HttpStatusCode.Forbidden, url + " (no Projects.Edit)");
            (await SendAsync(method, url, null, body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, url);
        }
        foreach (var (method, url, body) in Routes(w.PP, pm, prow.Id))
        {
            (await StatusAsync(method, url, w.Admin, body)).Should().Be(HttpStatusCode.NotFound, "a private project is hidden from the Admin");
            (await StatusAsync(method, url, w.Lead, body)).Should().Be(HttpStatusCode.NotFound, url);
        }
        (await StoredRowAsync(prow.Id)).State.Should().Be(ProjectMeetingActionState.Proposed);

        // A meeting of another project through this project, a made-up meeting, a removed meeting: 404.
        (await StatusAsync(HttpMethod.Get, Url(w.P, pm) + "/review", w.PrivLead)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, Url(w.P, Guid.NewGuid()) + "/review", w.Lead)).Should().Be(HttpStatusCode.NotFound);

        // Manages, but lacks ActionItems.Create: reviews, cannot convert.
        var review = await ReviewAsync(w.Additional, w.P, m);
        (review.CanEdit, review.CanConvert).Should().Be((true, false));
        (await StatusAsync(HttpMethod.Post, Url(w.P, m) + "/convert", w.Additional, new { actionIds = new[] { row.Id } }))
            .Should().Be(HttpStatusCode.Forbidden);
        (await StoredRowAsync(row.Id)).State.Should().Be(ProjectMeetingActionState.Proposed);

        // The Admin manages the public project at workspace level; the private project's lead reviews theirs.
        (await ReviewAsync(w.Admin, w.P, m)).CanConvert.Should().BeTrue();
        (await ReviewAsync(w.PrivLead, w.PP, pm)).CanConvert.Should().BeTrue();
    }

    [Fact]
    public async Task A_meeting_not_read_has_no_review_and_a_removed_one_is_not_found()
    {
        var w = await BuildAsync();
        foreach (var status in new[] { ProjectMeetingStatus.Processing, ProjectMeetingStatus.Failed })
        {
            var m = await MeetingAsync(w.P, w.Lead.UserId, Array.Empty<ProjectMeetingAction>(), status: status);
            var r = await SendAsync(HttpMethod.Get, Url(w.P, m) + "/review", w.Lead);
            r.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await MessageAsync(r)).Should().Be(MeetingReviewRules.NotReadMessage);
            (await StatusAsync(HttpMethod.Post, Url(w.P, m) + "/complete", w.Lead)).Should().Be(HttpStatusCode.Conflict);
        }

        var removed = await MeetingAsync(w.P, w.Lead.UserId, new[] { Row(1, "x") });
        (await SendAsync(HttpMethod.Delete, $"/api/projects/{w.P}/meetings/{removed}", w.Lead)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await StatusAsync(HttpMethod.Get, Url(w.P, removed) + "/review", w.Lead)).Should().Be(HttpStatusCode.NotFound);
    }

    // ── Where an item came from ──────────────────────────────────────────────

    [Fact]
    public async Task The_item_s_meeting_for_whoever_sees_the_meeting_and_one_answer_for_everything_else()
    {
        var w = await BuildAsync();
        var row = Row(1, $"Origin {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        row.ExtractedNumber = "A-3";
        var m = await MeetingAsync(w.P, w.Lead.UserId, new[] { row });
        var item = (await ConvertedAsync(w.Lead, w.P, m, row.Id)).Results.Single().ActionItemId!.Value;

        var prow = Row(1, $"Private origin {w.N}", end: D(End), assignees: new[] { w.PrivLead.UserId });
        var pm = await MeetingAsync(w.PP, w.PrivLead.UserId, new[] { prow });
        var privateItem = (await ConvertedAsync(w.PrivLead, w.PP, pm, prow.Id)).Results.Single().ActionItemId!.Value;

        var removedRow = Row(1, $"Removed origin {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        var rm = await MeetingAsync(w.P, w.Lead.UserId, new[] { removedRow });
        var removedItem = (await ConvertedAsync(w.Lead, w.P, rm, removedRow.Id)).Results.Single().ActionItemId!.Value;
        (await SendAsync(HttpMethod.Delete, $"/api/projects/{w.P}/meetings/{rm}", w.Lead)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // A converted item deleted since: its meeting is still seen, the item no longer is.
        var deletedRow = Row(1, $"Deleted origin {w.N}", end: D(End), assignees: new[] { w.Other.UserId });
        var dm = await MeetingAsync(w.P, w.Lead.UserId, new[] { deletedRow });
        var deletedItem = (await ConvertedAsync(w.Lead, w.P, dm, deletedRow.Id)).Results.Single().ActionItemId!.Value;
        (await SendAsync(HttpMethod.Delete, $"/api/action-items/{deletedItem}", w.Lead)).IsSuccessStatusCode.Should().BeTrue();
        (await StatusAsync(HttpMethod.Get, $"{Url(w.P, dm)}/review", w.Lead)).Should().Be(HttpStatusCode.OK, "the meeting itself stays seen");

        var manual = await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead,
            new { workspaceId = w.W1, projectId = w.P, title = $"Manual meeting {w.N}", assigneeIds = new[] { w.Other.UserId },
                  dueDate = End, priority = "low", source = "meeting", sourceReference = "MoM 7/2026" }));

        foreach (var who in new[] { w.Lead, w.Other, w.Team, w.Admin })
        {
            var r = await SendAsync(HttpMethod.Get, $"/api/action-items/{item}/meeting", who);
            r.StatusCode.Should().Be(HttpStatusCode.OK);
            var origin = await ReadAsync<ActionItemMeetingDto>(r);
            (origin.ActionItemId, origin.MeetingId, origin.ProjectId, origin.Title, origin.MeetingNumber, origin.MeetingDate, origin.ActionNumber)
                .Should().Be((item, m, w.P, "Steering committee", "7/2026", MeetingDay, "A-3"));
            origin.Url.Should().Be(ProjectMeetingRules.MeetingUrl(w.P, m));
        }
        (await StatusAsync(HttpMethod.Get, $"/api/action-items/{privateItem}/meeting", w.PrivLead)).Should().Be(HttpStatusCode.OK);

        var bodies = new List<string>();
        foreach (var (who, id) in new[]
        {
            (w.Lead, Guid.NewGuid()), (w.Lead, manual.Id), (w.Lead, removedItem), (w.Admin, privateItem), (w.Lead, privateItem),
            (w.Outsider, privateItem), (w.Team, privateItem), (w.Lead, deletedItem), (w.Admin, deletedItem),
        })
        {
            var r = await SendAsync(HttpMethod.Get, $"/api/action-items/{id}/meeting", who);
            r.StatusCode.Should().Be(HttpStatusCode.NotFound);
            bodies.Add(await r.Content.ReadAsStringAsync());
        }
        bodies.Distinct().Should().ContainSingle("a made-up id, an item not from a meeting, a removed meeting, a hidden one and a deleted item are answered alike");
        (await MessageAsync(new HttpResponseMessage { Content = new StringContent(bodies[0]) })).Should().Be(ProjectMeetingReviewService.NoMeetingMessage);

        (await SendAsync(HttpMethod.Get, $"/api/action-items/{item}/meeting", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    // ── Nothing leaves; nothing of the minutes in the log ────────────────────

    [Fact]
    public async Task The_review_and_the_convert_send_nothing_to_the_ConverterAPI_queue_no_job_and_log_no_text()
    {
        var w = await BuildAsync();
        var marker = $"SECRETTEXT{w.N}";
        var row = Row(1, $"{marker} title", owner: $"{marker} owner", end: D(End), assignees: new[] { w.Other.UserId });
        var bad = Row(2, $"{marker} bad", end: D(Saturday), assignees: new[] { w.Other.UserId });
        var m = await MeetingAsync(w.P, w.Lead.UserId, new[] { row, bad }, title: $"{marker} meeting");
        var queue = (RecordingMeetingExtractionQueue)Factory.Services.GetRequiredService<IMeetingExtractionQueue>();
        var queued = queue.Count;
        var converter = _factory.Converter;
        (int, int, int, int, int) Calls() =>
            (converter.StartCalls, converter.JobCalls, converter.ResultCalls, converter.ExtractCalls, converter.FilesSent.Count);
        var calls = Calls();

        await ReviewAsync(w.Lead, w.P, m);
        await SendAsync(HttpMethod.Put, Url(w.P, m), w.Lead, new { title = $"{marker} renamed", meetingNumber = "1", meetingDate = MeetingDay });
        await ConvertedAsync(w.Lead, w.P, m, row.Id, bad.Id);
        await SendAsync(HttpMethod.Get, $"/api/action-items/{Guid.NewGuid()}/meeting", w.Lead);

        queue.Count.Should().Be(queued);
        Calls().Should().Be(calls);
        var review = typeof(ProjectMeetingReviewService).GetConstructors().Single().GetParameters().Select(p => p.ParameterType);
        review.Should().NotContain(new[] { typeof(IDocumentExtractionClient), typeof(IDocumentAiConfigService), typeof(IMeetingExtractionQueue) });

        var logged = _factory.Events.Select(e => e.RenderMessage() + " " + e.Exception).ToList();
        logged.Should().Contain(l => l.Contains(m.ToString()), "the convert is logged by id");
        logged.Should().NotContain(l => l.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }
}
