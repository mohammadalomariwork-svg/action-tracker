using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.ProjectMeetings;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tools.DemoData;

public sealed partial class DemoLoader
{
    // ── Planning periods ─────────────────────────────────────────────────────

    private async Task PlanningPeriodsAsync()
    {
        _log("Planning periods: two change freezes and one information period");
        var fireSafetyGate = PlanFireSafetyGate();
        var periods = new[]
        {
            new { name = "Fire safety inspection freeze", startDate = DemoClock.S(fireSafetyGate.AddDays(-5)), endDate = DemoClock.S(fireSafetyGate.AddDays(5)), kind = 0 },
            new { name = "Exam period change freeze", startDate = DemoClock.S(PeakMonth.AddMonths(1)), endDate = DemoClock.S(PeakMonth.AddMonths(1).AddDays(13)), kind = 0 },
            new { name = "Campus open days", startDate = DemoClock.S(_clock.Today.AddDays(45)), endDate = DemoClock.S(_clock.Today.AddDays(75)), kind = 1 },
        };
        foreach (var period in periods)
            await _api.PostAsync(Admin, "api/planning-periods", new
            {
                period.name, period.startDate, period.endDate, period.kind, workCalendarId = (Guid?)null, isActive = true,
            });
    }

    /// <summary>The due day of the fire safety project's second gate (the freeze is drawn around it).</summary>
    private DateOnly PlanFireSafetyGate()
    {
        var spec = ProjectSpecs.Single(s => s.No == 18);
        var start = _clock.Day(spec.Start);
        var end = _clock.OnOrBefore(_clock.Today.AddDays(spec.Start + spec.Length));
        return _clock.OnOrBefore(start.AddDays((int)((end.DayNumber - start.DayNumber) * 0.85)));
    }

    // ── Office actions and other standalone actions ──────────────────────────

    private static readonly string[] OfficeTitles =
    [
        "Prepare the quarterly operations report", "Review the cleaning contract performance",
        "Brief the president's office on the HVAC programme", "Agree the summer works calendar",
        "Confirm the security staffing plan for graduation", "Collect department budget forecasts",
        "Follow up on the parking permit complaints", "Update the business continuity plan",
        "Schedule the campus safety walkabout", "Review overtime across the operations teams",
        "Prepare talking points for the board visit", "Close out the audit recommendations",
        "Arrange the facilities town hall", "Confirm the contractor induction process",
        "Check progress on the energy savings target", "Review the service desk satisfaction survey",
        "Agree the priorities for next year's capital plan", "Respond to the students' council requests",
        "Finalise the visitor parking arrangements", "Review the risk register with the department heads",
        "Prepare the operations update for the newsletter", "Confirm the holiday cover rota",
        "Agree the KPI definitions with the strategy lead", "Approve the training plan for supervisors",
        "Review the waste contractor's monthly report", "Follow up on the access card backlog",
        "Check the readiness of the new academic building", "Review supplier payment delays",
        "Confirm the fire warden list for each building", "Prepare the response to the space utilisation review",
    ];

    private static readonly string[] OwnTitles =
    [
        "Update the asset register", "Check the spare parts stock", "Renew the software licences",
        "Prepare the weekly team schedule", "Review the maintenance backlog", "File the inspection certificates",
        "Answer the department's queries", "Check the contractor timesheets",
    ];

    private async Task StandaloneActionsAsync()
    {
        _log("Actions outside projects: office actions of the VP and the executive assistant, and the teams' own");
        var today = _clock.Today;
        var n = 0;

        // 60 office actions (24 by the VP, 36 by the executive assistant), spread over the five workspaces.
        for (var i = 0; i < 60; i++)
        {
            var unit = AllUnits.ElementAt(i % 5);
            var creator = i % 5 is 0 or 3 ? Vp : Assistant;
            var worker = unit.Pms[i % unit.Pms.Count];
            var assignees = new List<DemoUser> { worker };
            if (i % 4 == 0 && unit.Members.Count > 0) assignees.Add(unit.Members[i % unit.Members.Count]);
            if (i % 9 == 0 && unit.Head != Vp) assignees.Add(unit.Head);
            var item = OfficeItem(OfficeTitles[i % OfficeTitles.Length] + (i >= OfficeTitles.Length ? " (follow-up)" : ""),
                unit, creator, assignees, ++n);
            await CreateStandaloneAsync(item, n);
        }

        // 12 actions the executive assistant set for the VP.
        for (var i = 0; i < 12; i++)
        {
            var start = _clock.Day(-_random.Next(0, 40));
            var due = _clock.OnOrAfter(start.AddDays(_random.Next(5, 30)));
            var item = new DemoItem
            {
                Title = new[]
                {
                    "Sign off the operations budget", "Meet the new contractor's director", "Approve the safety policy update",
                    "Review the master plan options", "Chair the department heads' meeting", "Approve the energy savings report",
                    "Visit the library refurbishment site", "Approve the visitor system go-live", "Review the fire safety findings",
                    "Agree the supplier portal launch date", "Approve the drill programme report", "Sign the framework renewals",
                }[i],
                Start = start,
                Due = due,
                Status = due < today ? (i % 3 == 0 ? 2 : 1) : (i % 2 == 0 ? 2 : 1),
                Assignees = i % 4 == 0 ? [Vp, Assistant] : [Vp],
                WorkspaceId = Office.WorkspaceId,
            };
            if (item.Status == 2) item.ActualStart = _clock.Past(start);
            await CreateItemAsync(item, Assistant, source: 1, sourceReference: "VP weekly meeting", sourceDate: _clock.Past(start));
            _standalone.Add(item);
        }

        // 40 of the teams' own actions (not office actions: their creators are not the office's).
        for (var i = 0; i < 40; i++)
        {
            var unit = Depts[i % 4];
            var creator = i % 3 == 0 ? unit.Pms[0] : unit.Members[i % unit.Members.Count];
            var start = _clock.Day(-_random.Next(0, 100));
            var due = _clock.OnOrAfter(start.AddDays(_random.Next(5, 35)));
            var item = new DemoItem
            {
                Title = $"{OwnTitles[i % OwnTitles.Length]} — {unit.ShortName}",
                Start = start,
                Due = due,
                Assignees = [creator],
                WorkspaceId = unit.WorkspaceId,
            };
            SetStandaloneStatus(item);
            await CreateItemAsync(item, creator, source: 0);
            _standalone.Add(item);
        }
    }

    private DemoItem OfficeItem(string title, DemoDept unit, DemoUser creator, List<DemoUser> assignees, int n)
    {
        var start = _clock.Day(-_random.Next(0, 120));
        var due = _clock.OnOrAfter(start.AddDays(_random.Next(5, 40)));
        var item = new DemoItem
        {
            Title = title, Start = start, Due = due, Assignees = assignees, WorkspaceId = unit.WorkspaceId, Creator = creator,
        };
        SetStandaloneStatus(item);
        return item;
    }

    private void SetStandaloneStatus(DemoItem item)
    {
        var today = _clock.Today;
        var roll = _random.NextDouble();
        if (item.Due < today)
        {
            if (roll < 0.62)
            {
                item.Status = 4;
                item.ActualStart = _clock.Past(item.Start);
                var lateness = _random.NextDouble() < 0.75 ? -_random.Next(0, 4) : _random.Next(1, 12);
                var end = _clock.Past(_clock.OnOrAfter(item.Due.AddDays(lateness)));
                item.ActualEnd = end < item.ActualStart ? item.ActualStart : end;
            }
            else if (roll < 0.9) { item.Status = roll < 0.78 ? 2 : 1; }   // overdue
            else item.Status = roll < 0.95 ? 6 : 7;                        // Deferred / Cancelled
        }
        else if (item.Start < today)
        {
            item.Status = roll < 0.55 ? 2 : roll < 0.65 ? 3 : roll < 0.9 ? 1 : 4;
            if (item.Status == 4)
            {
                item.ActualStart = _clock.Past(item.Start);
                item.ActualEnd = _clock.Yesterday < item.ActualStart ? item.ActualStart : _clock.Yesterday;
            }
        }
        else item.Status = 1;
        if (item.Status is 2 or 3) item.ActualStart = _clock.Past(item.Start);
    }

    private int _extensionsAsked;

    private async Task CreateStandaloneAsync(DemoItem item, int n)
    {
        var sourceRoll = n % 20;
        var (source, reference) = sourceRoll switch
        {
            < 8 => (1, "VP weekly meeting"),
            < 15 => (0, (string?)null),
            < 19 => (2, $"E-mail from {Heads[n % 4].FullName}"),
            _ => (3, "Operations milestone review"),
        };
        DateOnly? sourceDate = source is 1 or 2 ? _clock.Past(item.Start) : null;

        // Eight are closed the way the screens close them: the assignee asks, the executive assistant approves.
        var viaRequest = item.Creator == Assistant && item.Status == 4 && n % 4 == 1;
        var pendingClose = item.Creator == Assistant && item.Status == 2 && n % 5 == 2;
        var finalStatus = item.Status;
        var actualEnd = item.ActualEnd;
        if (viaRequest) { item.Status = 2; item.ActualEnd = null; }

        await CreateItemAsync(item, item.Creator, source, reference, sourceDate);
        _standalone.Add(item);

        var worker = item.Assignees.First(a => a != Vp && !Heads.Contains(a));
        if (viaRequest || pendingClose)
        {
            await _api.PostAsync(worker, "api/action-items/workflow/status-change-request", new
            {
                actionItemId = item.Id, newStatus = 4, reason = "Done — evidence attached to the update.",
            });
            if (viaRequest)
            {
                var requests = await _api.GetAsync(Assistant, $"api/action-items/workflow/action-item/{item.Id}");
                var pending = Items(requests).First(r => r.Str("status").Equals("pending", StringComparison.OrdinalIgnoreCase));
                await _api.PutAsync(Assistant, $"api/action-items/workflow/requests/{pending.Id()}/review", new
                {
                    isApproved = true, reviewComment = "Confirmed with the VP.",
                });
                item.Status = finalStatus;
                item.ActualEnd = actualEnd;
                await _api.PutAsync(worker, $"api/action-items/{item.Id}", new
                {
                    id = item.Id,
                    actualStartDate = DemoClock.S(item.ActualStart!.Value),
                    actualEndDate = DemoClock.S(item.ActualEnd!.Value),
                });
            }
        }

        // Three ask for more time (extension requests waiting for the executive assistant).
        if (item.Creator == Assistant && item.IsOpen && item.Due >= _clock.Today && !pendingClose && _extensionsAsked < 3)
        {
            _extensionsAsked++;
            await _api.PostAsync(worker, "api/action-items/workflow/date-change-request", new
            {
                actionItemId = item.Id,
                newStartDate = DemoClock.S(item.Start),
                newDueDate = DemoClock.S(_clock.AddWorkingDays(item.Due, 7)),
                reason = "Waiting for the department's input; one more week needed.",
            });
        }

        if (item.Status is 2 or 4 && n % 3 == 0)
            await _api.PostAsync(worker, $"api/action-items/{item.Id}/updates", new
            {
                content = item.Status == 4 ? "Completed; summary sent to the VP's office." : "In progress — first draft shared with the office.",
                isHighImportance = false,
                submit = true,
            });

        if (item.IsOpen && item.Due < _clock.Today && n % 11 == 5)
            await _api.PostAsync(worker, "api/action-items/workflow/escalate", new
            {
                actionItemId = item.Id, reason = "Needs the VP's decision to proceed.",
            });
    }

    // ── Dependencies between projects ────────────────────────────────────────

    private async Task DependenciesAsync()
    {
        _log("Dependencies: twelve between projects (one conflict, two tight)");
        var today = _clock.Today;
        var successors = _projects.Where(p => p.Status is 1 or 2 or 3)
            .SelectMany(p => p.Milestones.Where(m => m.Status != 3 && m.Start > today.AddDays(3) && m.Start < today.AddDays(150))
                .Select(m => (Project: p, Milestone: m)))
            .ToList();
        var predecessors = _projects.Where(p => p.Status != 4)
            .SelectMany(p => p.Milestones.Where(m => m.Due >= today).Select(m => (Project: p, Milestone: m))).ToList();

        var pairs = (from s in successors
                     from p in predecessors
                     where p.Project.Spec.No < s.Project.Spec.No
                     let gap = s.Milestone.Start.DayNumber - p.Milestone.Due.DayNumber
                     select (Pred: p, Succ: s, Gap: gap)).ToList();

        var chosen = new List<(DemoProject PredProject, DemoMilestone Pred, DemoProject SuccProject, DemoMilestone Succ, string Note)>();
        void Take(Func<int, bool> fits, int count, string note)
        {
            foreach (var pair in pairs.Where(x => fits(x.Gap)).OrderBy(_ => _random.Next()))
            {
                if (chosen.Count(c => c.Note == note) >= count) break;
                if (chosen.Any(c => c.Succ == pair.Succ.Milestone || (c.PredProject == pair.Pred.Project && c.SuccProject == pair.Succ.Project)))
                    continue;
                chosen.Add((pair.Pred.Project, pair.Pred.Milestone, pair.Succ.Project, pair.Succ.Milestone, note));
            }
        }
        Take(g => g is >= -25 and <= -4, 1, "Needs the predecessor's output before it can start.");
        Take(g => g is >= 2 and <= 5, 2, "Little room: the predecessor finishes just before.");
        Take(g => g >= 20, 9, "Uses the predecessor's results.");

        foreach (var c in chosen)
            await _api.PostAsync(c.SuccProject.Pm, $"api/projects/{c.SuccProject.Id}/dependencies", new
            {
                predecessorProjectId = c.PredProject.Id,
                predecessorMilestoneId = c.Pred.Id,
                successorMilestoneId = c.Succ.Id,
                note = c.Note,
            });
        DependencyCount = chosen.Count;
    }

    public int DependencyCount { get; private set; }

    // ── Meetings (no ConverterAPI: the checked answer is written as the job would) ──

    private async Task MeetingsAsync()
    {
        _log("Meetings: one completed, one ready for review, on the Wi-Fi 7 project");
        var project = _projects.Single(p => p.Spec.No == 8);
        var pm = project.Pm;
        var completedId = await InsertMeetingAsync(project, 4, _clock.Day(-20), [
            ("Order the remaining access points for the science buildings", "DEMO — Team member 3", 10, "high"),
            ("Agree the weekend installation windows with the library", "DEMO — Project manager 3", 14, "medium"),
            ("Share the coverage test results with the departments", "DEMO — Team member 4", 21, "medium"),
            ("Book the network switch upgrade with the data centre team", "Smart Campus team", 18, "low"),
            ("Circulate the minutes", "DEMO — Project manager 3", 2, "low"),
        ]);
        var readyId = await InsertMeetingAsync(project, 5, _clock.Day(-6), [
            ("Confirm the cut-over plan for the halls of residence", "DEMO — Team member 3", 12, "high"),
            ("Update the risk register for the delayed switches", "DEMO — Project manager 3", 7, "medium"),
            ("Prepare the user guide for the new network", "DEMO — Team member 4", 20, "medium"),
            ("Ask procurement about the extended warranty", "Procurement", 15, "low"),
        ]);

        // The completed meeting: reviewed by the project manager through the review screen's routes.
        var review = await _api.GetAsync(pm, $"api/projects/{project.Id}/meetings/{completedId}/review");
        var actions = review!["actions"]!.AsArray().Select(a => a!).ToList();
        // The items sit inside the milestone's planned dates (the nesting rule), from today or its start.
        var milestone = project.Milestones.Where(m => m.Status != 3 && m.Due >= _clock.Today.AddDays(25)).MinBy(m => m.Start)
            ?? throw new DemoStepException("The meetings' project has no open milestone for the converted actions.");
        var from = _clock.OnOrAfter(milestone.Start > _clock.Today ? milestone.Start : _clock.Today);
        var people = new[] { Members[2], pm, Members[3] };
        for (var i = 0; i < 3; i++)
        {
            var end = _clock.OnOrBefore(from.AddDays(10 + 5 * i));
            if (end > milestone.Due) end = milestone.Due;
            await _api.PutAsync(pm, $"api/projects/{project.Id}/meetings/{completedId}/actions/{actions[i].Id()}", new
            {
                title = actions[i].Str("title"),
                description = actions[i].Str("description"),
                assigneeIds = new[] { people[i].Id },
                plannedStart = DemoClock.S(from),
                plannedEnd = DemoClock.S(end < from ? from : end),
                priority = i == 0 ? 3 : 2,
                milestoneId = milestone.Id,
            });
        }
        var converted = await _api.PostAsync(pm, $"api/projects/{project.Id}/meetings/{completedId}/convert", new
        {
            actionIds = actions.Take(3).Select(a => a.Id()).ToArray(),
        });
        if (converted?["created"]?.GetValue<int>() != 3)
            throw new DemoStepException("Converting the meeting's actions was refused: " +
                string.Join("; ", (converted?["results"] as JsonArray ?? []).Select(r => r.Str("message")).Where(m => m != "")));
        await _api.PatchAsync(pm, $"api/projects/{project.Id}/meetings/{completedId}/actions/{actions[4].Id()}/skip");
        await _api.PatchAsync(pm, $"api/projects/{project.Id}/meetings/{completedId}/actions/{actions[3].Id()}/skip");
        // The review ends by itself once no row is left proposed; Complete only when it has not.
        var after = await _api.GetAsync(pm, $"api/projects/{project.Id}/meetings/{completedId}/review");
        if (after.Str("status") != "completed")
            await _api.PostAsync(pm, $"api/projects/{project.Id}/meetings/{completedId}/complete");
        MeetingIds = [completedId, readyId];
    }

    public Guid[] MeetingIds { get; private set; } = [];

    private async Task<Guid> InsertMeetingAsync(DemoProject project, int number, DateOnly date,
        (string Description, string Owner, int DueInDays, string Priority)[] actions)
    {
        var title = $"Wi-Fi 7 Campus Upgrade — steering meeting {number}";
        var answer = new JsonObject
        {
            ["document_type_id"] = 2,
            ["document_title"] = title,
            ["document_date"] = DemoClock.S(date),
            ["document_summary"] = "Progress against plan, installation windows and the late network switches.",
            ["is_confidential"] = false,
            ["committee_meetings"] = new JsonObject
            {
                ["meeting_number"] = number.ToString(),
                ["meeting_date"] = DemoClock.S(date),
                ["meeting_time"] = "10:00",
                ["meeting_location"] = "Smart Campus meeting room",
                ["meeting_duration"] = "1 hour",
                ["next_meeting"] = DemoClock.S(date.AddDays(14)),
                ["committee_meeting_attendees"] = new JsonArray(
                    Attendee("DEMO — Project manager 3", "Project manager", "Chair"),
                    Attendee("DEMO — Department head 2", "Head of Smart Campus", "Member"),
                    Attendee("DEMO — Team member 3", "Network engineer", "Member"),
                    Attendee("DEMO — Team member 4", "Service analyst", "Member")),
                ["committee_meeting_agenda_items"] = new JsonArray(
                    Agenda("1", "Progress against plan"), Agenda("2", "Installation windows"), Agenda("3", "Risks and issues")),
                ["committee_meeting_discussion_items"] = new JsonArray(
                    Discussion("1", "1", "Access point installation", "Two of five buildings complete; science buildings next."),
                    Discussion("2", "3", "Network switches", "The switch delivery moved by three weeks.")),
                ["committee_meeting_action_items"] = new JsonArray(actions.Select((a, i) => (JsonNode)new JsonObject
                {
                    ["action_number"] = (i + 1).ToString(),
                    ["action_description"] = a.Description,
                    ["owner"] = a.Owner,
                    ["planned_closure_date"] = DemoClock.S(_clock.OnOrAfter(date.AddDays(a.DueInDays))),
                    ["status"] = 1,
                    ["priority"] = a.Priority,
                    ["related_discussion_item"] = i % 2 == 0 ? "1" : "2",
                    ["notes"] = "",
                }).ToArray()),
            },
        };
        var minutes = MinutesReader.Read(answer.ToJsonString()).Minutes
                      ?? throw new DemoStepException("The demo minutes were not read as meeting minutes.");

        var pdf = MinutesPdf(title, date, actions.Select(a => a.Description));
        var ready = date.ToDateTime(new TimeOnly(14, 0), DateTimeKind.Utc);
        var meeting = new ProjectMeeting
        {
            Id = Guid.NewGuid(),
            ProjectId = project.Id,
            Title = title,
            MeetingNumber = minutes.MeetingNumber,
            MeetingDate = minutes.MeetingDate,
            MeetingTime = minutes.MeetingTime,
            Location = minutes.Location,
            Duration = minutes.Duration,
            NextMeetingDate = minutes.NextMeetingDate,
            Summary = minutes.DocumentSummary,
            IsConfidentialInDocument = minutes.IsConfidential,
            Status = ProjectMeetingStatus.ReadyForReview,
            FileSha256 = Convert.ToHexString(SHA256.HashData(pdf)).ToLowerInvariant(),
            PagesDone = 1,
            PagesTotal = 1,
            Model = "demo (no AI used)",
            PromptVersion = "demo",
            ExtractionJson = minutes.ToJson(),
            UploadedByUserId = project.Pm.Id,
            CreatedAt = ready.AddMinutes(-3),
            ReadyAt = ready,
            AttemptCount = 1,
            AttemptStartedAt = ready.AddMinutes(-3),
        };

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.ProjectMeetings.Add(meeting);
        db.Documents.Add(new Document
        {
            Id = Guid.NewGuid(),
            Name = title,
            FileName = "minutes.pdf",
            ContentType = "application/pdf",
            FileSize = pdf.LongLength,
            Content = pdf,
            RelatedEntityType = "ProjectMeeting",
            RelatedEntityId = meeting.Id,
            UploadedByUserId = project.Pm.Id,
            CreatedAt = ready.AddMinutes(-3),
        });
        var position = 0;
        foreach (var item in minutes.ActionItems)
        {
            position++;
            db.ProjectMeetingActions.Add(new ProjectMeetingAction
            {
                Id = Guid.NewGuid(),
                MeetingId = meeting.Id,
                SortOrder = position,
                ExtractedNumber = item.Number,
                ExtractedDescription = item.Description,
                ExtractedOwner = item.Owner,
                ExtractedDueDate = item.DueDate,
                ExtractedStatus = item.Status,
                ExtractedPriority = item.Priority,
                ExtractedNotes = item.Notes,
                RelatedDiscussionItem = item.RelatedDiscussionItem,
                Title = item.Description ?? $"Action {position}",
                Description = $"{item.Description}\n\nFrom {title} ({DemoClock.S(date)}).",
                AssigneeIdsJson = "[]",
                PlannedEnd = item.DueDate,
                Priority = item.Priority switch { "High" => ActionPriority.High, "Low" => ActionPriority.Low, _ => ActionPriority.Medium },
                State = ProjectMeetingActionState.Proposed,
            });
        }
        await db.SaveChangesAsync();
        return meeting.Id;
    }

    private static JsonNode Attendee(string name, string title, string role) => new JsonObject
    {
        ["name"] = name, ["title"] = title, ["department"] = "Smart Campus", ["role"] = role, ["is_present"] = true, ["is_guest"] = false,
    };

    private static JsonNode Agenda(string number, string title) => new JsonObject
    {
        ["item_number"] = number, ["title"] = title, ["presenter"] = "DEMO — Project manager 3", ["item_type"] = "Update",
        ["description"] = title + ".", ["was_discussed"] = true,
    };

    private static JsonNode Discussion(string number, string agenda, string title, string summary) => new JsonObject
    {
        ["item_number"] = number, ["agenda_item_number"] = agenda, ["title"] = title, ["category"] = "Progress",
        ["presenter"] = "DEMO — Project manager 3", ["discussion_summary"] = summary, ["decision"] = 1,
        ["decision_details"] = "Noted; actions agreed.",
    };

    /// <summary>A one-page PDF with the minutes' title and actions (synthetic; built here, no library).</summary>
    public static byte[] MinutesPdf(string title, DateOnly date, IEnumerable<string> actions)
    {
        static string Esc(string s) => s.Replace("—", "-").Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        var lines = new List<string> { "DEMO DATA - synthetic minutes", title, $"Date: {DemoClock.S(date)}", "", "Actions:" };
        lines.AddRange(actions.Select((a, i) => $"{i + 1}. {a}"));
        var text = new StringBuilder("BT /F1 11 Tf 50 790 Td 16 TL\n");
        foreach (var line in lines) text.Append('(').Append(Esc(line)).Append(") Tj T*\n");
        text.Append("ET");
        var stream = text.ToString();

        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>",
            $"<< /Length {Encoding.ASCII.GetByteCount(stream)} >>\nstream\n{stream}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    // ── Items created from e-mail (the Outlook add-in's convert route) ───────

    private async Task EmailItemsAsync()
    {
        _log("E-mail: two actions created from e-mails through the Outlook add-in's route");
        var mails = new[]
        {
            (Subject: "Library refurbishment: noise complaints from the reading rooms",
             Sender: Heads[0], Assignee: Pms[1], Days: 10,
             Body: "Dear VP,\n\nStudents have complained about drilling noise in the reading rooms during the day. "
                   + "Could the noisy works be moved to the evenings until the exams are over?\n\nRegards,\nDepartment head 1"),
            (Subject: "Supplier portal: request for a demonstration to the finance team",
             Sender: Heads[2], Assignee: Pms[3], Days: 15,
             Body: "Hello,\n\nThe finance team would like a short demonstration of the supplier portal before it goes live, "
                   + "so they can plan the invoice checks.\n\nThank you,\nDepartment head 3"),
        };
        var n = 0;
        foreach (var mail in mails)
        {
            n++;
            var received = _clock.Day(-(3 + n * 2)).ToDateTime(new TimeOnly(6, 30 + n), DateTimeKind.Utc);
            var payload = new JsonObject
            {
                ["title"] = mail.Subject,
                ["description"] = mail.Body,
                ["workspaceId"] = Office.WorkspaceId.ToString(),
                ["assigneeIds"] = new JsonArray(mail.Assignee.Id),
                ["priority"] = 3,
                ["status"] = 1,
                ["startDate"] = DemoClock.S(_clock.Day(0)),
                ["dueDate"] = DemoClock.S(_clock.Day(mail.Days)),
                ["email"] = new JsonObject
                {
                    ["internetMessageId"] = $"<demo-{n}-{Guid.NewGuid():N}@demo.invalid>",
                    ["conversationId"] = $"DEMO-CONVERSATION-{n}",
                    ["subject"] = mail.Subject,
                    ["senderName"] = mail.Sender.FullName,
                    ["senderEmail"] = mail.Sender.Email,
                    ["receivedAt"] = received.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
                    ["bodyText"] = mail.Body,
                },
                ["client"] = "PC",
            };
            await _api.PostFormAsync(Vp, "api/outlook-addin/action-items",
                new Dictionary<string, string> { ["payload"] = payload.ToJsonString() });
        }
    }

    // ── The committees system's inbox (three rows for the VP) ────────────────

    private async Task CommitteeRowsAsync(DemoSettings settings)
    {
        _log("Committee inbox: three rows for the VP");
        await using var connection = await DemoDatabase.OpenDemoAsync(settings);
        var rows = new[]
        {
            (Number: "1", Text: "Present the campus parking strategy options to the committee", Due: 21, Priority: "High"),
            (Number: "2", Text: "Report on the progress of the fire safety compliance programme", Due: 30, Priority: "Medium"),
            (Number: "3", Text: "Nominate a representative for the sustainability working group", Due: 10, Priority: "Low"),
        };
        var meetingDate = _clock.Day(-6);
        var i = 0;
        foreach (var row in rows)
        {
            i++;
            await using var command = new SqlCommand(@"
INSERT INTO dbo.CMT_ActionsInbox
    (ActionId, UserEmail, CommitteeId, CommitteeCode, CommitteeName, MeetingId, MeetingNumber, MeetingDate,
     ActionNumber, ActionDescription, ActionOwner, DueDate, StatusCode, StatusName, Priority, ActionCreatedDate, SentDate, IsRead)
VALUES
    (@actionId, @email, 900, 'DEMO-COC', N'DEMO — Campus Operations Committee', 9007, '7', @meetingDate,
     @number, @text, @owner, @due, 1, 'Open', @priority, @created, @sent, 0);", connection);
            command.Parameters.AddWithValue("@actionId", 990000 + i);
            command.Parameters.AddWithValue("@email", Vp.Email);
            command.Parameters.AddWithValue("@meetingDate", meetingDate.ToDateTime(TimeOnly.MinValue));
            command.Parameters.AddWithValue("@number", row.Number);
            command.Parameters.AddWithValue("@text", row.Text);
            command.Parameters.AddWithValue("@owner", Vp.FullName);
            command.Parameters.AddWithValue("@due", _clock.Day(row.Due).ToDateTime(TimeOnly.MinValue));
            command.Parameters.AddWithValue("@priority", row.Priority);
            command.Parameters.AddWithValue("@created", meetingDate.ToDateTime(new TimeOnly(12, 0)));
            command.Parameters.AddWithValue("@sent", meetingDate.AddDays(1).ToDateTime(new TimeOnly(7, 0)));
            await command.ExecuteNonQueryAsync();
        }
    }

    // ── The VP asks for two status updates ───────────────────────────────────

    private async Task StatusUpdateRequestsAsync()
    {
        foreach (var no in new[] { 6, 20 })
        {
            var project = _projects.Single(p => p.Spec.No == no);
            await _api.PostAsync(Vp, $"api/projects/{project.Id}/status-updates/request");
        }
    }
}
