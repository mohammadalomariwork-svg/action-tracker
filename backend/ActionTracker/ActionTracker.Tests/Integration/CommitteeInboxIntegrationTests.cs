using System.Net;
using ActionTracker.API.Models;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.CommitteeInbox;
using ActionTracker.Application.Features.CommitteeInbox.DTOs;
using ActionTracker.Application.Features.CommitteeInbox.Interfaces;
using ActionTracker.Application.Features.CreateTargets.DTOs;
using ActionTracker.Application.Features.CreateTargets.Services;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Text.Json;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-15 CM-1 through the real pipeline (EF InMemory: the claim's row lock and the rollback of a
/// refused create are shown on SQL Server, outside this suite). One public workspace W1 (Me and Other
/// members, Lead a member on the Project Managers list), a private W2 (PrivMember), a project P1 of
/// W1 led by Lead with a milestone, a Completed P1Closed and a private PP; an Admin who is in no
/// workspace; a Viewer. Rows of <c>CMT_ActionsInbox</c> for each of them, one for nobody, and two of
/// Me's that are no longer open (read there; marked by us with the read flag reset there).
/// </summary>
public class CommitteeInboxIntegrationTests : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public CommitteeInboxIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly DateTime Saturday = new(2030, 6, 29);
    private static readonly DateTime MeetingDate = new(2025, 11, 24);

    private sealed class CmWorld
    {
        public string N = "";
        public Guid W1, W2, P1, P1Closed, PP, M1, ManualItem;
        public Session Me = null!, Other = null!, Lead = null!, Admin = null!, PrivMember = null!, Viewer = null!, Outsider = null!;
        public int RowConvert, RowDismiss, RowRefused, RowRead, RowMarked, RowOther, RowNobody, RowLead, RowAdmin, RowPriv;
    }

    private static string Email(string name) => $"a5.{name}@integration.test";

    private static CommitteeInboxRow NewRow(string email, int actionId, string text, DateTime sent, string? notes = null, bool isRead = false) => new()
    {
        ActionId = actionId, UserEmail = email, EmpNo = null, CommitteeCode = "CMT-07", CommitteeName = "Digital Steering Committee",
        MeetingNumber = "12", MeetingDate = MeetingDate, ActionNumber = actionId.ToString(), ActionDescription = text,
        ActionOwner = "Owner", DueDate = new DateTime(2030, 6, 28), StatusName = "Open", Priority = "High",
        SentDate = sent, IsRead = isRead, Notes = notes,
    };

    private async Task<CmWorld> BuildAsync()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var w = new CmWorld
        {
            N = n,
            Me         = await SignInAsync($"cm1.me.{n}", AppRoles.TeamMember),
            Other      = await SignInAsync($"cm1.other.{n}", AppRoles.TeamMember),
            Lead       = await SignInAsync($"cm1.lead.{n}", AppRoles.ProjectManager),
            Admin      = await SignInAsync($"cm1.admin.{n}", AppRoles.Admin),
            PrivMember = await SignInAsync($"cm1.priv.{n}", AppRoles.TeamMember),
            Viewer     = await SignInAsync($"cm1.viewer.{n}", AppRoles.Viewer),
            Outsider   = await SignInAsync($"cm1.outsider.{n}", AppRoles.TeamMember),
        };
        w.W1 = await AddWorkspaceAsync("CM-1 W1", [], [w.Me.UserId, w.Other.UserId, w.Lead.UserId]);
        w.W2 = await AddWorkspaceAsync("CM-1 W2", [], [w.PrivMember.UserId], isPrivate: true);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.WorkspaceProjectManagers.Add(new WorkspaceProjectManager { WorkspaceId = w.W1, UserId = w.Lead.UserId, UserName = w.Lead.UserId });
        db.WorkspaceProjectManagers.Add(new WorkspaceProjectManager { WorkspaceId = w.W2, UserId = w.PrivMember.UserId, UserName = w.PrivMember.UserId });

        var p1 = NewProject(w.W1, $"CM-1 P1 {n}", w.Lead.UserId);
        var closed = NewProject(w.W1, $"CM-1 P1 closed {n}", w.Lead.UserId);
        closed.Status = ProjectStatus.Completed;
        var pp = NewProject(w.W2, $"CM-1 PP {n}", w.PrivMember.UserId);
        db.Projects.AddRange(p1, closed, pp);
        (w.P1, w.P1Closed, w.PP) = (p1.Id, closed.Id, pp.Id);
        var m1 = NewMilestone(p1.Id, "M1");
        db.Milestones.Add(m1);
        w.M1 = m1.Id;
        var manual = NewItem(w.W1, null, null, $"CM-1 manual {n}", w.Me.UserId);
        db.ActionItems.Add(manual);
        w.ManualItem = manual.Id;

        var t = new DateTime(2026, 12, 8, 9, 0, 0);
        var rows = new Dictionary<string, CommitteeInboxRow>
        {
            ["convert"] = NewRow(Email($"cm1.me.{n}").ToUpperInvariant(), 101, $"Prepare the budget {n}\r\nwith the finance team.", t, notes: "Their note"),
            ["dismiss"] = NewRow(" " + Email($"cm1.me.{n}") + " ", 102, $"Second action {n}", t.AddHours(1)),
            ["refused"] = NewRow(Email($"cm1.me.{n}"), 103, $"Third action {n}", t.AddHours(2)),
            ["read"]    = NewRow(Email($"cm1.me.{n}"), 104, "Read there", t.AddHours(3), isRead: true),
            ["marked"]  = NewRow(Email($"cm1.me.{n}"), 105, "Ours already", t.AddHours(4),
                notes: "x\r\nKUMMAND_ACTION_ID=00000000-0000-0000-0000-000000000001;CODE=ACT-1;BY=u;AT=2026-12-01T00:00:00Z"),
            ["other"]   = NewRow(Email($"cm1.other.{n}"), 106, "Other's action", t),
            ["nobody"]  = NewRow($"nobody.{n}@ku.test", 107, "Nobody's action", t),
            ["lead"]    = NewRow(Email($"cm1.lead.{n}"), 108, $"Lead's action {n}", t),
            ["admin"]   = NewRow(Email($"cm1.admin.{n}"), 109, "Admin's action", t),
            ["priv"]    = NewRow(Email($"cm1.priv.{n}"), 110, $"Private action {n}", t),
        };
        db.Set<CommitteeInboxRow>().AddRange(rows.Values);
        await db.SaveChangesAsync();

        (w.RowConvert, w.RowDismiss, w.RowRefused, w.RowRead, w.RowMarked) =
            (rows["convert"].InboxId, rows["dismiss"].InboxId, rows["refused"].InboxId, rows["read"].InboxId, rows["marked"].InboxId);
        (w.RowOther, w.RowNobody, w.RowLead, w.RowAdmin, w.RowPriv) =
            (rows["other"].InboxId, rows["nobody"].InboxId, rows["lead"].InboxId, rows["admin"].InboxId, rows["priv"].InboxId);
        return w;
    }

    private async Task<CommitteeInboxRow> RowAsync(int inboxId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Set<CommitteeInboxRow>().AsNoTracking().SingleAsync(r => r.InboxId == inboxId);
    }

    private async Task<int> ItemsTitledAsync(string title)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.ActionItems.IgnoreQueryFilters().CountAsync(a => a.Title == title);
    }

    private Task<HttpResponseMessage> ConvertAsync(Session s, int inboxId, object body) =>
        SendAsync(HttpMethod.Post, $"/api/committee-inbox/{inboxId}/convert", s, body);

    private static object Standalone(Guid ws, string title, string[]? others = null, DateTime? due = null, string[]? tags = null) => new
    {
        workspaceId = ws, title, description = "From the committee", startDate = Start, dueDate = due ?? End,
        priority = "high", assigneeIds = others ?? Array.Empty<string>(), tags,
    };

    private async Task<CommitteeInboxPageDto> ListAsync(Session s)
    {
        var response = await SendAsync(HttpMethod.Get, "/api/committee-inbox?pageSize=50", s);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await ReadAsync<CommitteeInboxPageDto>(response);
    }

    // ── Whose rows ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Each_person_sees_only_their_own_open_rows_newest_first_with_the_form_s_values()
    {
        var w = await BuildAsync();

        var mine = await ListAsync(w.Me);
        mine.Available.Should().BeTrue();
        mine.Items.Select(i => i.InboxId).Should().Equal(w.RowRefused, w.RowDismiss, w.RowConvert);
        mine.TotalCount.Should().Be(3, "a row read there or already marked by us is not offered again");
        (await ReadAsync<CommitteeInboxCountDto>(await SendAsync(HttpMethod.Get, "/api/committee-inbox/count", w.Me)))
            .Count.Should().Be(3);

        var first = mine.Items.Single(i => i.InboxId == w.RowConvert);
        first.SuggestedTitle.Should().Be($"Prepare the budget {w.N}");
        first.SuggestedDescription.Should().Be($"Prepare the budget {w.N}\nwith the finance team.");
        first.SuggestedPriority.Should().Be(ActionPriority.High);
        first.SourceReference.Should().Be("CMT-07, Meeting 12, Action 101");
        first.MeetingDate.Should().Be(MeetingDate);
        first.CommitteeName.Should().Be("Digital Steering Committee");

        (await ListAsync(w.Other)).Items.Select(i => i.InboxId).Should().Equal(w.RowOther);
        (await ListAsync(w.Admin)).Items.Select(i => i.InboxId).Should().Equal(new[] { w.RowAdmin },
            "the Admin role sees only rows addressed to its own account");
        (await ListAsync(w.Outsider)).Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Another_person_s_row_and_a_made_up_one_are_answered_alike()
    {
        var w = await BuildAsync();

        foreach (var (who, id) in new[] { (w.Admin, w.RowConvert), (w.Other, w.RowConvert), (w.Me, w.RowNobody), (w.Me, 987_654_321) })
        {
            var convert = await ConvertAsync(who, id, Standalone(w.W1, "x"));
            convert.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await MessageAsync(convert)).Should().Be(CommitteeInboxRules.RowNotFound);

            var dismiss = await SendAsync(HttpMethod.Post, $"/api/committee-inbox/{id}/dismiss", who, new { reason = "x" });
            dismiss.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await MessageAsync(dismiss)).Should().Be(CommitteeInboxRules.RowNotFound);
        }
        (await RowAsync(w.RowConvert)).IsRead.Should().BeFalse();
        (await RowAsync(w.RowNobody)).IsRead.Should().BeFalse();
    }

    [Fact]
    public async Task A_deactivated_account_has_no_rows_even_with_a_token_that_still_works()
    {
        var w = await BuildAsync();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var other = await db.Users.SingleAsync(u => u.Id == w.Other.UserId);
            other.IsActive = false;
            await db.SaveChangesAsync();
        }

        var list = await ListAsync(w.Other);
        list.Items.Should().BeEmpty("a deactivated account is matched to no row");
        list.TotalCount.Should().Be(0);
        (await ReadAsync<CommitteeInboxCountDto>(await SendAsync(HttpMethod.Get, "/api/committee-inbox/count", w.Other)))
            .Count.Should().Be(0);

        var convert = await ConvertAsync(w.Other, w.RowOther, Standalone(w.W1, $"CM-1 deactivated {w.N}"));
        convert.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await MessageAsync(convert)).Should().Be(CommitteeInboxRules.RowNotFound);
        var dismiss = await SendAsync(HttpMethod.Post, $"/api/committee-inbox/{w.RowOther}/dismiss", w.Other, new { reason = "x" });
        dismiss.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var row = await RowAsync(w.RowOther);
        row.IsRead.Should().BeFalse();
        row.Notes.Should().BeNull();
        (await ItemsTitledAsync($"CM-1 deactivated {w.N}")).Should().Be(0);
    }

    // ── Convert ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Convert_creates_what_the_web_form_creates_with_the_meeting_as_source_and_marks_the_row()
    {
        var w = await BuildAsync();
        var title = $"CM-1 converted {w.N}";

        var response = await ConvertAsync(w.Me, w.RowConvert, Standalone(w.W1, title, [w.Other.UserId]));
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var result = await ReadAsync<CommitteeInboxConvertResultDto>(response);
        var item = result.ActionItem;
        result.InboxId.Should().Be(w.RowConvert);
        response.Headers.Location!.AbsolutePath.Should().EndWith($"/api/action-items/{item.Id}");

        // The web form with the same values (and the same assignees) as the same person.
        var web = await SendAsync(HttpMethod.Post, "/api/action-items", w.Me, new
        {
            workspaceId = w.W1, title, description = "From the committee", startDate = Start, dueDate = End,
            priority = "high", assigneeIds = new[] { w.Me.UserId, w.Other.UserId },
        });
        web.StatusCode.Should().Be(HttpStatusCode.Created);
        var webItem = await ReadAsync<ActionItemResponseDto>(web);

        item.Should().BeEquivalentTo(webItem, o => o
            .Excluding(x => x.Id).Excluding(x => x.ActionId).Excluding(x => x.CreatedAt).Excluding(x => x.UpdatedAt)
            .Excluding(x => x.Source).Excluding(x => x.SourceCode).Excluding(x => x.SourceLabel)
            .Excluding(x => x.SourceReference).Excluding(x => x.SourceDate)
            .Excluding(x => x.Assignees));
        item.Assignees.Select(a => a.UserId).Should().BeEquivalentTo(new[] { w.Me.UserId, w.Other.UserId });
        webItem.Assignees.Select(a => a.UserId).Should().BeEquivalentTo(new[] { w.Me.UserId, w.Other.UserId });
        item.Source.Should().Be(ActionSource.Meeting);
        item.SourceReference.Should().Be("CMT-07, Meeting 12, Action 101");
        item.SourceDate.Should().Be(MeetingDate);
        webItem.Source.Should().Be(ActionSource.Manual);

        var row = await RowAsync(w.RowConvert);
        row.IsRead.Should().BeTrue();
        row.ReadDate.Should().NotBeNull();
        row.Notes.Should().StartWith("Their note\r\n" + CommitteeInboxRules.OriginMarker(item.Id) + $"CODE={item.ActionId};BY={w.Me.UserId};AT=");
        row.Notes!.Split("\r\n").Should().HaveCount(2, "their notes are kept and one line is added");

        (await ListAsync(w.Me)).Items.Select(i => i.InboxId).Should().NotContain(w.RowConvert);
    }

    [Fact]
    public async Task A_second_convert_or_a_dismiss_after_it_is_refused_and_makes_no_second_item()
    {
        var w = await BuildAsync();
        var title = $"CM-1 once {w.N}";
        (await ConvertAsync(w.Me, w.RowConvert, Standalone(w.W1, title))).StatusCode.Should().Be(HttpStatusCode.Created);
        var notes = (await RowAsync(w.RowConvert)).Notes;

        var again = await ConvertAsync(w.Me, w.RowConvert, Standalone(w.W1, title));
        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(again)).Should().Be(CommitteeInboxRules.AlreadyConverted);
        var dismiss = await SendAsync(HttpMethod.Post, $"/api/committee-inbox/{w.RowConvert}/dismiss", w.Me, new { reason = "late" });
        dismiss.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(dismiss)).Should().Be(CommitteeInboxRules.AlreadyConverted);

        (await ItemsTitledAsync(title)).Should().Be(1);
        (await RowAsync(w.RowConvert)).Notes.Should().Be(notes);
    }

    [Fact]
    public async Task Rows_read_there_or_marked_by_us_are_refused_even_with_the_read_flag_reset()
    {
        var w = await BuildAsync();

        var read = await ConvertAsync(w.Me, w.RowRead, Standalone(w.W1, "x"));
        read.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(read)).Should().Be(CommitteeInboxRules.AlreadyHandled);

        var marked = await ConvertAsync(w.Me, w.RowMarked, Standalone(w.W1, "x"));
        marked.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(marked)).Should().Be(CommitteeInboxRules.AlreadyConverted);
        (await RowAsync(w.RowMarked)).IsRead.Should().BeFalse("nothing is written to a refused row");
    }

    [Fact]
    public async Task A_refused_create_answers_as_the_web_route_and_leaves_the_row_unread_and_unchanged()
    {
        var w = await BuildAsync();
        var title = $"CM-1 refused {w.N}";

        // A planned end on a Saturday: the working-day rule, with the web route's status and message.
        var nonWorking = await ConvertAsync(w.Me, w.RowRefused, Standalone(w.W1, title, due: Saturday));
        var webNonWorking = await SendAsync(HttpMethod.Post, "/api/action-items", w.Me, new
        {
            workspaceId = w.W1, title, description = "", startDate = Start, dueDate = Saturday, priority = "high",
            assigneeIds = new[] { w.Me.UserId },
        });
        nonWorking.StatusCode.Should().Be(HttpStatusCode.BadRequest).And.Be(webNonWorking.StatusCode);
        (await MessageAsync(nonWorking)).Should().NotBeNullOrEmpty().And.Be(await MessageAsync(webNonWorking));

        // A tag the tag rule refuses.
        var badTag = await ConvertAsync(w.Me, w.RowRefused, Standalone(w.W1, title, tags: ["a,b"]));
        var webBadTag = await SendAsync(HttpMethod.Post, "/api/action-items", w.Me, new
        {
            workspaceId = w.W1, title, description = "", dueDate = End, priority = "high", assigneeIds = new[] { w.Me.UserId },
            tags = new[] { "a,b" },
        });
        badTag.StatusCode.Should().Be(HttpStatusCode.BadRequest).And.Be(webBadTag.StatusCode);
        (await MessageAsync(badTag)).Should().Be(await MessageAsync(webBadTag));

        // Someone who cannot be assigned in W1.
        var notInPool = await ConvertAsync(w.Me, w.RowRefused, Standalone(w.W1, title, [w.Outsider.UserId]));
        notInPool.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(notInPool)).Should().Be(CommitteeInboxRules.AssigneeNotInPool);

        // The model's own checks: no title, no planned end, no priority.
        (await ConvertAsync(w.Me, w.RowRefused, new { workspaceId = w.W1, title = "", dueDate = End, priority = "high" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ConvertAsync(w.Me, w.RowRefused, new { workspaceId = w.W1, title, priority = "high" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ConvertAsync(w.Me, w.RowRefused, new { workspaceId = w.W1, title, dueDate = End }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        // Neither or both places.
        (await ConvertAsync(w.Me, w.RowRefused, new { title, dueDate = End, priority = "high" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ConvertAsync(w.Me, w.RowRefused, new { workspaceId = w.W1, projectId = w.P1, title, dueDate = End, priority = "high" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var row = await RowAsync(w.RowRefused);
        (row.IsRead, row.ReadDate, row.Notes).Should().Be((false, (DateTime?)null, (string?)null));
        (await ItemsTitledAsync(title)).Should().Be(0);
        (await ListAsync(w.Me)).Items.Select(i => i.InboxId).Should().Contain(w.RowRefused);
    }

    [Fact]
    public async Task Convert_into_a_project_and_milestone_the_caller_manages()
    {
        var w = await BuildAsync();
        var title = $"CM-1 project item {w.N}";

        var response = await ConvertAsync(w.Lead, w.RowLead, new
        {
            projectId = w.P1, milestoneId = w.M1, title, description = "", startDate = Start, dueDate = End,
            priority = "medium", assigneeIds = new[] { w.Me.UserId },
        });
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var item = (await ReadAsync<CommitteeInboxConvertResultDto>(response)).ActionItem;
        (item.WorkspaceId, item.ProjectId, item.MilestoneId, item.IsStandalone).Should().Be((w.W1, (Guid?)w.P1, (Guid?)w.M1, false));
        item.Assignees.Select(a => a.UserId).Should().BeEquivalentTo(new[] { w.Lead.UserId, w.Me.UserId }, "the caller and the one chosen");
        item.Source.Should().Be(ActionSource.Meeting);
    }

    // ── Where (Q3) ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Places_where_the_caller_cannot_be_assigned_are_not_offered_and_are_refused_like_any_other()
    {
        var w = await BuildAsync();

        // The Admin role may create in W1 and P1 (the add-in offers both) but is in neither pool.
        var addinWorkspaces = await ReadAsync<List<WorkspaceTargetDto>>(
            await SendAsync(HttpMethod.Get, "/api/outlook-addin/targets/workspaces?for=actionItem", w.Admin));
        addinWorkspaces.Select(t => t.WorkspaceId).Should().Contain(w.W1);
        var inboxWorkspaces = await ReadAsync<List<WorkspaceTargetDto>>(
            await SendAsync(HttpMethod.Get, "/api/committee-inbox/targets/workspaces", w.Admin));
        inboxWorkspaces.Select(t => t.WorkspaceId).Should().NotContain(w.W1).And.NotContain(w.W2);
        inboxWorkspaces.Select(t => t.WorkspaceId).Should().BeSubsetOf(addinWorkspaces.Select(a => a.WorkspaceId),
            "the inbox only narrows the add-in's answer");

        var addinProjects = await ReadAsync<ProjectTargetPageDto>(await SendAsync(HttpMethod.Get,
            $"/api/outlook-addin/targets/projects?search={w.N}&pageSize=50", w.Admin));
        addinProjects.Items.Select(p => p.ProjectId).Should().Contain(w.P1);
        var inboxProjects = await ReadAsync<ProjectTargetPageDto>(await SendAsync(HttpMethod.Get,
            $"/api/committee-inbox/targets/projects?search={w.N}&pageSize=50", w.Admin));
        inboxProjects.Items.Should().BeEmpty();
        inboxProjects.TotalCount.Should().Be(0);

        var madeUp = Guid.NewGuid();
        foreach (var (url, id, text) in new (string, Guid, Func<Guid, string>)[]
        {
            ("/api/committee-inbox/targets/assignees?workspaceId={0}", w.W1, CreateTargetsService.NotAWorkspaceTarget),
            ("/api/committee-inbox/targets/assignees?workspaceId={0}", madeUp, CreateTargetsService.NotAWorkspaceTarget),
            ("/api/committee-inbox/targets/assignees?projectId={0}", w.P1, CreateTargetsService.NotAProjectTarget),
            ("/api/committee-inbox/targets/assignees?projectId={0}", madeUp, CreateTargetsService.NotAProjectTarget),
            ("/api/committee-inbox/targets/projects/{0}/milestones", w.P1, CreateTargetsService.NotAProjectTarget),
            ("/api/committee-inbox/targets/projects/{0}/milestones", madeUp, CreateTargetsService.NotAProjectTarget),
        })
        {
            var response = await SendAsync(HttpMethod.Get, string.Format(url, id), w.Admin);
            response.StatusCode.Should().Be(HttpStatusCode.NotFound, url);
            (await MessageAsync(response)).Should().Be(text(id));
        }

        foreach (var (body, text) in new (object, string)[]
        {
            (Standalone(w.W1, "x"), CreateTargetsService.NotAWorkspaceTarget(w.W1)),
            (Standalone(madeUp, "x"), CreateTargetsService.NotAWorkspaceTarget(madeUp)),
            (new { projectId = w.P1, title = "x", dueDate = End, priority = "high" }, CreateTargetsService.NotAProjectTarget(w.P1)),
        })
        {
            var response = await ConvertAsync(w.Admin, w.RowAdmin, body);
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await MessageAsync(response)).Should().Be(text);
        }
        (await RowAsync(w.RowAdmin)).IsRead.Should().BeFalse();

        // Me: W1 yes, the private W2 no; Lead: P1 yes, the Completed P1Closed and the private PP no.
        (await ReadAsync<List<WorkspaceTargetDto>>(await SendAsync(HttpMethod.Get, "/api/committee-inbox/targets/workspaces", w.Me)))
            .Select(t => t.WorkspaceId).Should().Contain(w.W1).And.NotContain(w.W2);
        (await ReadAsync<ProjectTargetPageDto>(await SendAsync(HttpMethod.Get, $"/api/committee-inbox/targets/projects?search={w.N}", w.Lead)))
            .Items.Select(p => p.ProjectId).Should().Equal(w.P1);
        (await ReadAsync<List<AssignableUserDto>>(await SendAsync(HttpMethod.Get, $"/api/committee-inbox/targets/assignees?projectId={w.P1}", w.Lead)))
            .Select(u => u.UserId).Should().Contain(new[] { w.Lead.UserId, w.Me.UserId });
        (await ReadAsync<ProjectTargetMilestonesDto>(await SendAsync(HttpMethod.Get, $"/api/committee-inbox/targets/projects/{w.P1}/milestones", w.Lead)))
            .Milestones.Select(m => m.MilestoneId).Should().Contain(w.M1);
    }

    [Fact]
    public async Task A_private_or_closed_project_is_answered_like_a_made_up_one()
    {
        var w = await BuildAsync();
        var madeUp = Guid.NewGuid();

        foreach (var (who, row, project) in new[] { (w.Me, w.RowRefused, w.PP), (w.Lead, w.RowLead, w.P1Closed), (w.Lead, w.RowLead, madeUp) })
        {
            var response = await ConvertAsync(who, row, new { projectId = project, title = "x", dueDate = End, priority = "high" });
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await MessageAsync(response)).Should().Be(CreateTargetsService.NotAProjectTarget(project));
        }
        (await RowAsync(w.RowRefused)).IsRead.Should().BeFalse();
        (await RowAsync(w.RowLead)).IsRead.Should().BeFalse();
    }

    // ── Dismiss ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Dismiss_marks_the_row_with_the_reason_on_one_line_and_closes_it()
    {
        var w = await BuildAsync();

        var tooLong = await SendAsync(HttpMethod.Post, $"/api/committee-inbox/{w.RowDismiss}/dismiss", w.Me, new { reason = new string('r', 201) });
        tooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await RowAsync(w.RowDismiss)).IsRead.Should().BeFalse();

        var response = await SendAsync(HttpMethod.Post, $"/api/committee-inbox/{w.RowDismiss}/dismiss", w.Me, new { reason = "Not ours;\r\nsee CMT-08" });
        response.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var row = await RowAsync(w.RowDismiss);
        row.IsRead.Should().BeTrue();
        row.ReadDate.Should().NotBeNull();
        row.Notes.Should().StartWith($"KUMMAND_DISMISSED;BY={w.Me.UserId};AT=").And.EndWith(";REASON=Not ours; see CMT-08");
        row.Notes.Should().NotContain("\n");

        foreach (var request in new[]
        {
            SendAsync(HttpMethod.Post, $"/api/committee-inbox/{w.RowDismiss}/dismiss", w.Me, new { reason = "" }),
            ConvertAsync(w.Me, w.RowDismiss, Standalone(w.W1, "x")),
        })
        {
            var again = await request;
            again.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await MessageAsync(again)).Should().Be(CommitteeInboxRules.AlreadyDismissed);
        }
        (await RowAsync(w.RowDismiss)).Notes.Should().Be(row.Notes);
        (await ListAsync(w.Me)).Items.Select(i => i.InboxId).Should().NotContain(w.RowDismiss);
    }

    [Fact]
    public async Task Dismiss_takes_no_body_too()
    {
        var w = await BuildAsync();
        (await SendAsync(HttpMethod.Post, $"/api/committee-inbox/{w.RowOther}/dismiss", w.Other)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await RowAsync(w.RowOther)).Notes.Should().EndWith(";REASON=");
    }

    // ── Where an item came from ──────────────────────────────────────────────

    [Fact]
    public async Task Committee_origin_for_a_converted_item_and_one_answer_for_anything_else()
    {
        var w = await BuildAsync();
        var created = (await ReadAsync<CommitteeInboxConvertResultDto>(
            await ConvertAsync(w.Me, w.RowConvert, Standalone(w.W1, $"CM-1 origin {w.N}")))).ActionItem;
        var privateItem = (await ReadAsync<CommitteeInboxConvertResultDto>(
            await ConvertAsync(w.PrivMember, w.RowPriv, Standalone(w.W2, $"CM-1 private {w.N}")))).ActionItem;
        var webMeeting = await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Post, "/api/action-items", w.Me, new
        {
            workspaceId = w.W1, title = $"CM-1 web meeting {w.N}", description = "", dueDate = End, priority = "low",
            assigneeIds = new[] { w.Me.UserId }, source = "meeting", sourceReference = "CMT-07, Meeting 12",
        }));
        webMeeting.Source.Should().Be(ActionSource.Meeting);

        foreach (var who in new[] { w.Me, w.Other, w.Admin })
        {
            var response = await SendAsync(HttpMethod.Get, $"/api/action-items/{created.Id}/committee-origin", who);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var origin = await ReadAsync<CommitteeOriginDto>(response);
            (origin.ActionItemId, origin.CommitteeActionId, origin.CommitteeCode, origin.MeetingNumber, origin.ActionNumber, origin.MeetingDate)
                .Should().Be((created.Id, 101, "CMT-07", "12", "101", MeetingDate));
        }
        (await SendAsync(HttpMethod.Get, $"/api/action-items/{privateItem.Id}/committee-origin", w.PrivMember)).StatusCode
            .Should().Be(HttpStatusCode.OK);

        var bodies = new List<string>();
        foreach (var id in new[] { w.ManualItem, webMeeting.Id, Guid.NewGuid(), privateItem.Id })
        {
            var response = await SendAsync(HttpMethod.Get, $"/api/action-items/{id}/committee-origin", w.Me);
            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
            bodies.Add(await response.Content.ReadAsStringAsync());
        }
        bodies.Distinct().Should().ContainSingle("a hidden item, a made-up id and an item not from the inbox are answered alike");
        JsonDocument.Parse(bodies[0]).RootElement.GetProperty("message").GetString().Should().Be(CommitteeInboxRules.NoOrigin);
    }

    // ── Permissions ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Every_inbox_route_needs_ActionItems_Create_and_the_origin_ActionItems_View()
    {
        var w = await BuildAsync();
        var routes = new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, "/api/committee-inbox", null),
            (HttpMethod.Get, "/api/committee-inbox/count", null),
            (HttpMethod.Get, "/api/committee-inbox/targets/workspaces", null),
            (HttpMethod.Get, "/api/committee-inbox/targets/projects", null),
            (HttpMethod.Get, $"/api/committee-inbox/targets/projects/{w.P1}/milestones", null),
            (HttpMethod.Get, $"/api/committee-inbox/targets/assignees?workspaceId={w.W1}", null),
            (HttpMethod.Post, $"/api/committee-inbox/{w.RowConvert}/convert", Standalone(w.W1, "x")),
            (HttpMethod.Post, $"/api/committee-inbox/{w.RowConvert}/dismiss", new { reason = "x" }),
            (HttpMethod.Get, $"/api/action-items/{w.ManualItem}/committee-origin", null),
        };
        foreach (var (method, url, body) in routes)
        {
            (await StatusAsync(method, url, w.Viewer, body)).Should().Be(HttpStatusCode.Forbidden, url);
            (await SendAsync(method, url, null, body)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, url);
        }
        (await RowAsync(w.RowConvert)).IsRead.Should().BeFalse();
    }
}

/// <summary>A test host where the committees system's table cannot be read.</summary>
public sealed class CommitteeInboxMissingWebApplicationFactory : ActionTrackerWebApplicationFactory
{
    private sealed class Off : ICommitteeInboxSchemaState
    {
        public Task<bool> IsAvailableAsync(CancellationToken ct = default) => Task.FromResult(false);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ICommitteeInboxSchemaState>();
            services.AddSingleton<ICommitteeInboxSchemaState>(new Off());
        });
    }
}

/// <summary>
/// CM-1 while the committees system's table is missing or changed: the inbox lists nothing and says
/// so, convert and dismiss answer 503 with the reason, the origin is not found; everything else works.
/// </summary>
public class CommitteeInboxUnavailableIntegrationTests : TagsIntegrationTestBase, IClassFixture<CommitteeInboxMissingWebApplicationFactory>
{
    public CommitteeInboxUnavailableIntegrationTests(CommitteeInboxMissingWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task The_inbox_says_it_is_unavailable_and_writes_nothing()
    {
        var me = await SignInAsync($"cm1.off.{Guid.NewGuid():N}", AppRoles.TeamMember);
        var ws = await AddWorkspaceAsync("CM-1 off", [], [me.UserId]);

        var list = await ReadAsync<CommitteeInboxPageDto>(await SendAsync(HttpMethod.Get, "/api/committee-inbox", me));
        (list.Available, list.TotalCount, list.Items.Count).Should().Be((false, 0, 0));
        var count = await ReadAsync<CommitteeInboxCountDto>(await SendAsync(HttpMethod.Get, "/api/committee-inbox/count", me));
        (count.Available, count.Count).Should().Be((false, 0));

        foreach (var request in new[]
        {
            SendAsync(HttpMethod.Post, "/api/committee-inbox/1/convert", me,
                new { workspaceId = ws, title = "x", dueDate = Friday, priority = "high" }),
            SendAsync(HttpMethod.Post, "/api/committee-inbox/1/dismiss", me, new { reason = "x" }),
        })
        {
            var response = await request;
            response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
            (await MessageAsync(response)).Should().Be(CommitteeInboxRules.Unavailable);
        }

        var item = await ReadAsync<ActionItemResponseDto>(await CreateItemAsync(me, ws, null));
        (await SendAsync(HttpMethod.Get, $"/api/action-items/{item.Id}/committee-origin", me)).StatusCode
            .Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Get, "/api/committee-inbox/targets/workspaces", me)).StatusCode
            .Should().Be(HttpStatusCode.OK, "the places do not depend on their table");
    }
}
