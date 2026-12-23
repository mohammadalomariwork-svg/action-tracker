using System.Text.Json.Nodes;

namespace ActionTracker.Tools.DemoData;

public sealed partial class DemoLoader
{
    private enum Shape
    {
        Green, AmberVariance, AmberOverdue, AmberLateMilestone, RedVariance, RedDelayed,
        Completed, CompletedLate, OnHold, Pending, Draft,
    }

    /// <summary>One project of the story: start and length in days from the load day; slip in working days.</summary>
    private sealed record ProjectSpec(
        int No, string Name, string Short, string Dept, bool Strategic, Shape Shape, int Start, int Length, int Slip, int Pm,
        string Purpose);

    private sealed class DemoMilestone
    {
        public Guid Id;
        public int Index;
        public string Name = "";
        public int? Phase;
        public DateOnly Start;
        public DateOnly Due;
        public bool Gate;
        public bool Key;
        public int Status = 1;   // NotStarted
        public DateOnly? Completed;
        public int Completion;
        public List<DemoItem> Items { get; } = [];
    }

    private sealed class DemoItem
    {
        public Guid Id;
        public string Title = "";
        public DateOnly Start;
        public DateOnly Due;
        public int Status = 1;   // ToDo
        public DateOnly? ActualStart;
        public DateOnly? ActualEnd;
        public List<DemoUser> Assignees = [];
        public DemoMilestone? Milestone;
        public DemoProject? Project;
        public DemoUser Creator = null!;
        public Guid WorkspaceId;
        public bool IsOpen => Status is 1 or 2 or 3 or 5;
    }

    private sealed class DemoProject
    {
        public ProjectSpec Spec = null!;
        public Guid Id;
        public DemoDept Dept = null!;
        public DemoUser Pm = null!;
        public DateOnly Start;
        public DateOnly End;
        public DateOnly BaselineEnd;
        public int Status = 1;   // Draft
        public DateOnly? ActualStart;
        public DateOnly? ActualEnd;
        public Guid? Objective;
        public Guid Classification;
        public int Priority = 2;
        public decimal Budget;
        public List<DemoUser> Sponsors = [];
        public List<DemoMilestone> Milestones { get; } = [];
        public List<DemoItem> Items => Milestones.SelectMany(m => m.Items).ToList();
        public bool Live => Status is 2 or 3;          // Active, On Hold
        public override string ToString() => $"#{Spec.No} {Spec.Name}";
    }

    private readonly List<DemoProject> _projects = [];
    private readonly List<DemoItem> _standalone = [];

    /// <summary>Each move of a project's end: when the loader made it, and the day it is dated to (D8).</summary>
    private readonly List<(DemoProject Project, DateTime Marker, DateOnly When, DateOnly NewEnd)> _slips = [];

    private static readonly ProjectSpec[] ProjectSpecs =
    [
        new(1, "HVAC Modernisation Programme", "HVAC", "FE", true, Shape.RedVariance, -150, 330, 14, 0,
            "Replace end-of-life air handling units in the academic buildings."),
        new(2, "Library Refurbishment", "Library", "FE", false, Shape.AmberVariance, -120, 240, 4, 1,
            "Refurbish the library's study floors and group rooms."),
        new(3, "Energy Metering Roll-out", "Metering", "FE", true, Shape.Green, -90, 270, 0, 0,
            "Install smart energy meters in every campus building."),
        new(4, "Car Park Resurfacing", "Car park", "FE", false, Shape.RedDelayed, -160, 140, 0, 1,
            "Resurface and re-line the main staff and visitor car parks."),
        new(5, "Laboratory Safety Upgrades", "Lab safety", "FE", false, Shape.Green, -60, 200, 0, 0,
            "Upgrade fume cupboards and emergency showers in the teaching labs."),
        new(6, "Roof Waterproofing", "Roofs", "FE", false, Shape.AmberOverdue, -100, 230, 0, 1,
            "Waterproof the flat roofs of the older campus buildings."),
        new(7, "Student Housing Renovation", "Housing", "FE", false, Shape.Completed, -300, 200, 0, 0,
            "Renovate the bathrooms and kitchens of two student housing blocks."),
        new(8, "Wi-Fi 7 Campus Upgrade", "Wi-Fi 7", "SC", true, Shape.AmberOverdue, -110, 300, 0, 2,
            "Upgrade the campus wireless network to Wi-Fi 7."),
        new(9, "Smart Building Sensors", "Sensors", "SC", true, Shape.OnHold, -70, 250, 0, 2,
            "Fit occupancy and air-quality sensors in teaching spaces."),
        new(10, "Visitor Management System", "Visitors", "FE", false, Shape.AmberVariance, -80, 210, 3, 0,
            "Introduce online visitor registration and badge printing at the gates."),
        new(11, "Wayfinding Signage", "Signage", "SC", false, Shape.CompletedLate, -250, 180, 8, 2,
            "Replace campus signage with a consistent wayfinding system."),
        new(12, "Campus IoT Platform", "IoT", "SC", true, Shape.Pending, 20, 260, 0, 2,
            "Build one platform for the campus's connected devices."),
        new(13, "Access Card Replacement", "Access cards", "SC", false, Shape.Draft, 35, 150, 0, 2,
            "Replace staff and student access cards with secure smart cards."),
        new(14, "Contract Management System", "Contracts", "PC", true, Shape.RedVariance, -140, 300, 12, 3,
            "Move every supplier contract into one contract management system."),
        new(15, "Supplier Portal", "Supplier portal", "PC", true, Shape.Green, -50, 220, 0, 3,
            "Let suppliers register, quote and invoice online."),
        new(16, "Framework Agreements Renewal", "Frameworks", "PC", false, Shape.OnHold, -90, 200, 0, 3,
            "Renew the framework agreements for maintenance services."),
        new(17, "Spend Analytics Dashboard", "Spend analytics", "PC", false, Shape.Draft, 28, 120, 0, 3,
            "Give budget holders a view of their spend by category and supplier."),
        new(18, "Fire Safety Compliance", "Fire safety", "HSE", true, Shape.AmberLateMilestone, -130, 290, 0, 4,
            "Bring every building's fire safety systems to the current code."),
        new(19, "Waste Reduction Programme", "Waste", "HSE", true, Shape.Green, -40, 240, 0, 4,
            "Cut waste to landfill through recycling and composting."),
        new(20, "Emergency Drill Programme", "Drills", "HSE", false, Shape.RedDelayed, -200, 185, 0, 4,
            "Run evacuation and lockdown drills in every building."),
        new(21, "Occupational Health Clinic", "Health clinic", "HSE", false, Shape.Completed, -280, 210, 0, 4,
            "Open an on-campus occupational health clinic for staff."),
        new(22, "Chemical Inventory System", "Chemicals", "HSE", false, Shape.Draft, 21, 160, 0, 4,
            "Track hazardous chemicals from purchase to disposal."),
        new(23, "Campus Master Plan 2030", "Master plan", "OFF", true, Shape.Green, -100, 360, 0, 5,
            "Prepare the campus master plan for the next decade."),
        new(24, "Operations Service Desk", "Service desk", "OFF", false, Shape.Completed, -220, 150, 0, 5,
            "One service desk for all campus operations requests."),
    ];

    private static readonly (string Name, int? Phase, string[] Tasks)[] MilestonePlan =
    [
        ("Scope and design", 1, ["Confirm requirements with stakeholders", "Complete site survey", "Approve design brief"]),
        ("Procurement", 2, ["Issue tender documents", "Evaluate bids", "Award contract"]),
        ("Delivery phase 1", 3, ["Mobilise contractor", "Complete first works package", "Weekly site inspections"]),
        ("Delivery phase 2", 3, ["Complete second works package", "Integrate with existing systems", "User acceptance testing"]),
        ("Handover", 5, ["Commissioning tests", "Train operations staff", "Close-out report"]),
    ];

    private static readonly string[] TagPool =
        ["site-works", "contractor", "budget", "safety", "it", "procurement", "stakeholders", "quick-win"];

    private DateOnly PeakMonth => new DateOnly(_clock.Today.Year, _clock.Today.Month, 1).AddMonths(2);

    private async Task ProjectsAsync()
    {
        _log("Projects: 24, created by their project managers, submitted, approved and run");
        foreach (var spec in ProjectSpecs.OrderBy(s => s.No))
        {
            var project = Plan(spec);
            _projects.Add(project);
            await CreateProjectAsync(project);
        }
        foreach (var project in _projects) await RunProjectAsync(project);
    }

    // ── Planning: dates, milestones, items, statuses ─────────────────────────

    private DemoProject Plan(ProjectSpec spec)
    {
        var dept = Dept(spec.Dept);
        var project = new DemoProject
        {
            Spec = spec,
            Dept = dept,
            Pm = Pms[spec.Pm],
            Start = _clock.Day(spec.Start),
            Priority = spec.Strategic ? 3 : _random.Next(2, 4),
            Budget = Math.Round((decimal)(spec.Strategic ? _random.Next(15, 60) : _random.Next(2, 14)) * 100_000m, 0),
            Classification = dept.Classifications[spec.No % 2],
            Objective = spec.Strategic ? (spec.Dept == "OFF" ? Dept("FE").Objectives[0] : dept.Objectives[spec.No % 2]) : null,
        };
        project.End = _clock.OnOrBefore(_clock.Today.AddDays(spec.Start + spec.Length));
        project.BaselineEnd = project.End;
        project.Sponsors = dept == Office ? [Vp] : spec.Strategic ? [dept.Head, Vp] : [dept.Head];

        var futureOnly = spec.Shape is Shape.Draft or Shape.Pending;
        var milestoneCount = futureOnly ? 3 : 5;
        var fractions = milestoneCount == 5 ? new[] { 0.15, 0.4, 0.65, 0.85, 1.0 } : new[] { 0.35, 0.7, 1.0 };
        var span = project.End.DayNumber - project.Start.DayNumber;
        var dues = fractions.Select(f => _clock.OnOrBefore(project.Start.AddDays((int)(span * f)))).ToArray();
        dues[^1] = project.End;

        // The peak month: one future milestone of six Facilities projects (and a second of three) falls in it.
        var peakNumbers = new[] { 1, 2, 3, 5, 6, 10 };
        if (peakNumbers.Contains(spec.No))
        {
            var k = Array.IndexOf(peakNumbers, spec.No);
            var first = Array.FindIndex(dues, d => d > _clock.Today.AddDays(20));
            if (first >= 0 && first < dues.Length - 1)
            {
                dues[first] = _clock.OnOrAfter(PeakMonth.AddDays(2 + 2 * k));
                if (k < 3 && first + 1 < dues.Length - 1)
                    dues[first + 1] = _clock.OnOrAfter(PeakMonth.AddDays(16 + 2 * k));
                for (var i = first + 1; i < dues.Length; i++)
                    if (dues[i] <= dues[i - 1]) dues[i] = _clock.AddWorkingDays(dues[i - 1], 3);
                if (dues[^1] > project.End) dues[^1] = project.End;
            }
        }

        var plan = milestoneCount == 5 ? MilestonePlan : [MilestonePlan[0], MilestonePlan[1], MilestonePlan[2]];
        var start = project.Start;
        for (var i = 0; i < milestoneCount; i++)
        {
            var milestone = new DemoMilestone
            {
                Index = i,
                Name = plan[i].Name,
                Phase = plan[i].Phase,
                Start = start,
                Due = dues[i] < start ? start : dues[i],
            };
            if (milestoneCount == 5)
            {
                milestone.Gate = spec.Strategic ? i is 1 or 3 : i == 2;
                milestone.Key = spec.Strategic ? i is 2 or 4 : i == 4;
            }
            if (peakNumbers.Contains(spec.No) && milestone.Due.Year == PeakMonth.Year && milestone.Due.Month == PeakMonth.Month
                && !milestone.Gate && !milestone.Key)
                milestone.Key = true;
            project.Milestones.Add(milestone);
            start = _clock.OnOrAfter(milestone.Due.AddDays(1));
            if (start > project.End) start = project.End;
        }

        // Items: three per milestone on strategic projects, two on operational ones; one on a draft.
        var perMilestone = futureOnly ? 1 : spec.Strategic ? 3 : 2;
        var pool = dept.Members.Concat([project.Pm]).ToList();
        foreach (var milestone in project.Milestones)
        {
            var days = Math.Max(1, milestone.Due.DayNumber - milestone.Start.DayNumber + 1);
            for (var j = 0; j < perMilestone; j++)
            {
                var itemStart = _clock.OnOrAfter(milestone.Start.AddDays(days * j / perMilestone));
                var itemDue = _clock.OnOrBefore(milestone.Start.AddDays(days * (j + 1) / perMilestone - 1));
                if (itemStart > milestone.Due) itemStart = milestone.Due;
                if (itemDue < itemStart) itemDue = itemStart;
                if (itemDue > milestone.Due) itemDue = milestone.Due;
                var task = MilestonePlan[Math.Min(milestone.Index, 4)].Tasks[j % 3];
                var assignees = new List<DemoUser> { pool[(spec.No + milestone.Index + j) % pool.Count] };
                if (_random.NextDouble() < 0.2)
                {
                    var second = pool[(spec.No + milestone.Index + j + 1) % pool.Count];
                    if (!assignees.Contains(second)) assignees.Add(second);
                }
                milestone.Items.Add(new DemoItem
                {
                    Title = $"{task} — {spec.Short}",
                    Start = itemStart,
                    Due = itemDue,
                    Assignees = assignees,
                    Milestone = milestone,
                    Project = project,
                    Creator = project.Pm,
                    WorkspaceId = dept.WorkspaceId,
                });
            }
        }

        DecideStatuses(project);
        return project;
    }

    private void DecideStatuses(DemoProject project)
    {
        var spec = project.Spec;
        var today = _clock.Today;
        var items = project.Items;
        var completed = spec.Shape is Shape.Completed or Shape.CompletedLate;

        // The items left open past their planned end, by shape.
        var pastDue = items.Where(i => i.Due < today).OrderByDescending(i => i.Due).ToList();
        var overdueCount = spec.Shape switch
        {
            Shape.AmberOverdue => 3,
            Shape.AmberLateMilestone => 2,
            Shape.RedVariance => 2,
            Shape.RedDelayed => 3,
            _ => 0,
        };
        var overdue = pastDue.Take(overdueCount).ToHashSet();

        foreach (var item in items)
        {
            if (completed || (item.Due < today && !overdue.Contains(item)))
            {
                var roll = _random.NextDouble();
                if (!completed && roll < 0.04) { item.Status = 7; continue; }          // Cancelled
                item.Status = 4;                                                       // Done
                item.ActualStart = _clock.Past(item.Start);
                var lateness = roll < 0.7 ? 0 : roll < 0.9 ? _random.Next(1, 6) : -_random.Next(1, 3);
                var end = _clock.OnOrAfter(item.Due.AddDays(lateness));
                if (end < item.ActualStart) end = item.ActualStart.Value;
                item.ActualEnd = _clock.Past(end);
                if (item.ActualEnd < item.ActualStart) item.ActualStart = item.ActualEnd;
            }
            else if (item.Start < today)
            {
                var roll = _random.NextDouble();
                item.Status = overdue.Contains(item) ? (roll < 0.6 ? 2 : 1) : roll < 0.6 ? 2 : roll < 0.75 ? 3 : 1;
                if (item.Status is 2 or 3) item.ActualStart = _clock.Past(item.Start);
            }
            else item.Status = 1;
        }
        if (spec.Shape is Shape.Draft or Shape.Pending)
            foreach (var item in items) { item.Status = 1; item.ActualStart = null; item.ActualEnd = null; }

        foreach (var milestone in project.Milestones)
        {
            var closed = milestone.Items.All(i => !i.IsOpen);
            var done = milestone.Items.Count(i => i.Status == 4);
            milestone.Completion = milestone.Items.Count == 0 ? 0 : 100 * done / milestone.Items.Count;
            if (closed && (milestone.Due < today || completed))
            {
                milestone.Status = 3;   // Completed
                milestone.Completed = milestone.Items.Where(i => i.ActualEnd is not null).Select(i => i.ActualEnd!.Value)
                    .DefaultIfEmpty(_clock.Past(milestone.Due)).Max();
                milestone.Completion = 100;
            }
            else milestone.Status = milestone.Start < today ? 2 : 1;
        }
    }

    // ── Through the API ──────────────────────────────────────────────────────

    private object ProjectBody(DemoProject p, string? reason = null) => new
    {
        name = p.Spec.Name,
        description = p.Spec.Purpose,
        projectType = p.Spec.Strategic ? 2 : 1,
        internalClassificationId = p.Classification,
        status = p.Status,
        strategicObjectiveId = p.Objective,
        priority = p.Priority,
        projectManagerUserId = p.Pm.Id,
        sponsorUserIds = p.Sponsors.Select(s => s.Id).ToArray(),
        ownerOrgUnitId = p.Dept.UnitId,
        plannedStartDate = DemoClock.S(p.Start),
        plannedEndDate = DemoClock.S(p.End),
        actualStartDate = p.ActualStart is { } s ? DemoClock.S(s) : null,
        actualEndDate = p.ActualEnd is { } e ? DemoClock.S(e) : null,
        approvedBudget = p.Budget,
        scheduleChangeReason = reason,
    };

    private object MilestoneBody(DemoMilestone m, string? reason = null) => new
    {
        name = m.Name,
        description = $"{m.Name}.",
        sequenceOrder = m.Index + 1,
        phase = m.Phase,
        plannedStartDate = DemoClock.S(m.Start),
        plannedDueDate = DemoClock.S(m.Due),
        isDeadlineFixed = m.Gate,
        completionPercentage = m.Completion,
        status = m.Status,
        actualCompletionDate = m.Completed is { } c ? DemoClock.S(c) : null,
        isGate = m.Gate,
        isKeyMilestone = m.Key,
        scheduleChangeReason = reason,
    };

    private async Task CreateProjectAsync(DemoProject p)
    {
        var viewers = p.Dept == Office || p.Spec.Strategic ? Array.Empty<string>() : [Vp.Id];
        p.Id = (await _api.PostAsync(p.Pm, "api/projects", new
        {
            name = p.Spec.Name,
            description = p.Spec.Purpose,
            workspaceId = p.Dept.WorkspaceId,
            projectType = p.Spec.Strategic ? 2 : 1,
            internalClassificationId = p.Classification,
            strategicObjectiveId = p.Objective,
            priority = p.Priority,
            projectManagerUserId = p.Pm.Id,
            sponsorUserIds = p.Sponsors.Select(s => s.Id).ToArray(),
            viewerUserIds = viewers,
            teamMemberUserIds = p.Dept.Members.Select(m => m.Id).ToArray(),
            ownerOrgUnitId = p.Dept.UnitId,
            plannedStartDate = DemoClock.S(p.Start),
            plannedEndDate = DemoClock.S(p.End),
            approvedBudget = p.Budget,
        })).Id();

        foreach (var m in p.Milestones)
        {
            var status = m.Status; var completed = m.Completed; var completion = m.Completion;
            m.Status = 1; m.Completed = null; m.Completion = 0;
            m.Id = (await _api.PostAsync(p.Pm, $"api/projects/{p.Id}/milestones", MilestoneBody(m))).Id();
            m.Status = status; m.Completed = completed; m.Completion = completion;
        }

        foreach (var item in p.Items) await CreateItemAsync(item, p.Pm);

        foreach (var m in p.Milestones.Where(m => m.Status != 1 || m.Completion > 0))
            await _api.PutAsync(p.Pm, $"api/projects/{p.Id}/milestones/{m.Id}", MilestoneBody(m));
    }

    private async Task CreateItemAsync(DemoItem item, DemoUser creator, int source = 3, string? sourceReference = null,
        DateOnly? sourceDate = null, int? priority = null, string? description = null)
    {
        var tags = TagPool.OrderBy(_ => _random.Next()).Take(_random.Next(0, 3)).ToArray();
        item.Creator = creator;
        item.Id = (await _api.PostAsync(creator, "api/action-items", new
        {
            title = item.Title,
            description = description ?? (item.Project is { } p
                ? $"{item.Title.Split(" — ")[0]} for the {p.Spec.Name.ToLowerInvariant()}."
                : item.Title + "."),
            workspaceId = item.WorkspaceId,
            projectId = item.Project?.Id,
            milestoneId = item.Milestone?.Id,
            assigneeIds = item.Assignees.Select(a => a.Id).ToArray(),
            priority = priority ?? PickPriority(),
            status = item.Status,
            startDate = DemoClock.S(item.Start),
            dueDate = DemoClock.S(item.Due),
            progress = item.Status switch { 4 => 100, 3 => 90, 2 => _random.Next(3, 8) * 10, _ => 0 },
            tags,
            source,
            sourceReference,
            sourceDate = sourceDate is { } d ? DemoClock.S(d) : null,
        })).Id();

        // The recorded actual dates: the API stamps today on creation; the worker records the real ones.
        if (item.ActualStart is not null || item.ActualEnd is not null)
            await _api.PutAsync(Worker(item), $"api/action-items/{item.Id}", new
            {
                id = item.Id,
                actualStartDate = item.ActualStart is { } s ? DemoClock.S(s) : null,
                actualEndDate = item.ActualEnd is { } e ? DemoClock.S(e) : null,
            });
    }

    /// <summary>Who records an item's own facts: its project manager, else an assignee who can edit items.</summary>
    private DemoUser Worker(DemoItem item) =>
        item.Project?.Pm
        ?? item.Assignees.FirstOrDefault(a => Pms.Contains(a) || Members.Contains(a) || a == Assistant)
        ?? item.Creator;

    private int PickPriority()
    {
        var roll = _random.NextDouble();
        return roll < 0.15 ? 1 : roll < 0.6 ? 2 : roll < 0.9 ? 3 : 4;
    }

    private async Task RunProjectAsync(DemoProject p)
    {
        _log($"  {p}");
        var shape = p.Spec.Shape;
        if (shape == Shape.Draft) { await StatusUpdatesAsync(p, draftOnly: true); return; }

        await _api.PostAsync(p.Pm, "api/projects/workflow/submit", new { projectId = p.Id, reason = "Ready for approval." });
        if (p.Spec.Strategic)
        {
            if (shape == Shape.Pending) { p.Status = 6; return; }
            for (var guard = 0; guard < 4; guard++)
            {
                var requests = await _api.GetAsync(Admin, $"api/projects/workflow/project/{p.Id}");
                var pending = Items(requests).FirstOrDefault(r => r.Str("status").Equals("pending", StringComparison.OrdinalIgnoreCase));
                if (pending is null) break;
                var reviewerId = pending.Str("assignedReviewerUserId");
                var reviewer = Everyone.FirstOrDefault(u => u.Id == reviewerId) ?? p.Dept.Head;
                await _api.PutAsync(reviewer, $"api/projects/workflow/requests/{pending.Id()}/review", new
                {
                    requestId = pending.Id(), isApproved = true, reviewComment = "Approved — aligned with the strategy.",
                });
            }
        }
        p.Status = 2;   // Active
        p.ActualStart = _clock.Past(p.Start);
        await _api.PutAsync(p.Pm, $"api/projects/{p.Id}", ProjectBody(p));

        if (p.Spec.Slip > 0)
        {
            // When each move happened (D8 dates the recorded changes): the contracts system slipped further, then
            // recovered part of it; the HVAC programme slipped this week; the signage project before it finished.
            // ThisWeek: after last week's snapshot, so the department trend shows it (Facilities worse, Procurement better).
            var moves = p.Spec.No switch
            {
                14 => new[] { (Slip: 17, DaysAgo: 40, ThisWeek: false), (Slip: 12, DaysAgo: 2, ThisWeek: true) },
                1 => [(14, 2, true)],
                2 => [(4, 25, false)],
                10 => [(3, 15, false)],
                _ => [(p.Spec.Slip, _clock.Today.DayNumber - p.BaselineEnd.DayNumber + 5, false)],
            };
            foreach (var (slip, daysAgo, thisWeek) in moves)
            {
                var when = thisWeek ? _clock.ThisWeek(daysAgo) : _clock.Past(_clock.Today.AddDays(-daysAgo));
                _slips.Add((p, DateTime.UtcNow, when, _clock.AddWorkingDays(p.BaselineEnd, slip)));
                p.End = _clock.AddWorkingDays(p.BaselineEnd, slip);
                var reason = slip == p.Spec.Slip && moves.Length > 1
                    ? "Part of the delay recovered by adding a second implementation team."
                    : "Contractor capacity and late equipment deliveries moved the handover.";
                var last = p.Milestones[^1];
                if (p.End > last.Due)
                {
                    await _api.PutAsync(p.Pm, $"api/projects/{p.Id}", ProjectBody(p, reason));
                    last.Due = p.End;
                    await _api.PutAsync(p.Pm, $"api/projects/{p.Id}/milestones/{last.Id}", MilestoneBody(last, reason));
                }
                else
                {
                    last.Due = p.End;
                    await _api.PutAsync(p.Pm, $"api/projects/{p.Id}/milestones/{last.Id}", MilestoneBody(last, reason));
                    await _api.PutAsync(p.Pm, $"api/projects/{p.Id}", ProjectBody(p, reason));
                }
                await Task.Delay(20);   // the next move's changes carry a later time
            }
        }

        await RisksAsync(p);
        await DecisionsAsync(p);
        await StatusUpdatesAsync(p, draftOnly: false);
        await ItemWorkAsync(p);

        switch (shape)
        {
            case Shape.OnHold:
                p.Status = 3;
                await _api.PutAsync(p.Pm, $"api/projects/{p.Id}", ProjectBody(p));
                break;
            case Shape.Completed or Shape.CompletedLate:
                p.Status = 4;
                p.ActualEnd = _clock.Past(p.End);
                await _api.PutAsync(p.Pm, $"api/projects/{p.Id}", ProjectBody(p));
                break;
        }
    }

    // ── Risks, decisions, status updates ─────────────────────────────────────

    private static readonly (string Title, string Category, bool Issue)[] RiskPool =
    [
        ("Contractor resources may not be available when needed", "Resources", false),
        ("Supply chain delays for key equipment", "Supply chain", false),
        ("Costs may exceed the approved budget", "Financial", false),
        ("Works may disrupt teaching and campus events", "Operations", false),
        ("Integration with existing building systems may be harder than planned", "Technical", false),
        ("Permits and regulatory approvals may take longer", "Compliance", false),
        ("Equipment delivery is late", "Supply chain", true),
        ("Access to one building is restricted during exams", "Operations", true),
        ("A key specialist left the contractor's team", "Resources", true),
    ];

    private async Task RisksAsync(DemoProject p)
    {
        var bad = p.Spec.Shape is Shape.RedVariance or Shape.RedDelayed or Shape.AmberOverdue or Shape.AmberLateMilestone;
        var count = bad ? 4 : p.Spec.Shape is Shape.Completed or Shape.CompletedLate ? 1 : _random.Next(2, 4);
        var picks = RiskPool.OrderBy(_ => _random.Next()).Take(count).ToList();
        if (bad && !picks.Any(r => r.Issue)) picks[^1] = RiskPool.First(r => r.Issue);
        var owners = p.Dept.Members.Append(p.Pm).ToList();
        foreach (var (risk, i) in picks.Select((r, i) => (r, i)))
        {
            var probability = bad ? _random.Next(3, 6) : _random.Next(1, 4);
            var impact = bad ? _random.Next(3, 6) : _random.Next(2, 4);
            var created = await _api.PostAsync(p.Pm, $"api/projects/{p.Id}/risks", new
            {
                projectId = p.Id,
                title = risk.Title,
                description = $"{risk.Title} on the {p.Spec.Name.ToLowerInvariant()}.",
                category = risk.Category,
                probabilityScore = probability,
                impactScore = impact,
                status = i % 3 == 1 ? "Mitigating" : "Open",
                kind = risk.Issue ? "Issue" : "Risk",
                mitigationPlan = "Agreed actions are tracked in the project's weekly meeting.",
                contingencyPlan = "Re-sequence the works and use the framework contractor.",
                riskOwnerUserId = owners[i % owners.Count].Id,
                dueDate = DemoClock.S(_clock.Day(_random.Next(10, 120))),
            });
            if (p.Spec.Shape is Shape.Completed or Shape.CompletedLate || (!bad && i == 0 && _random.NextDouble() < 0.4))
            {
                await _api.PutAsync(p.Pm, $"api/projects/{p.Id}/risks/{created.Id()}", new
                {
                    projectId = p.Id,
                    title = risk.Title,
                    description = $"{risk.Title} on the {p.Spec.Name.ToLowerInvariant()}.",
                    category = risk.Category,
                    probabilityScore = probability,
                    impactScore = impact,
                    status = "Closed",
                    kind = risk.Issue ? "Issue" : "Risk",
                    mitigationPlan = "Agreed actions are tracked in the project's weekly meeting.",
                    contingencyPlan = "Re-sequence the works and use the framework contractor.",
                    riskOwnerUserId = owners[i % owners.Count].Id,
                    dueDate = DemoClock.S(_clock.Day(30)),
                    closedDate = DemoClock.S(_clock.Yesterday),
                });
            }
        }
    }

    private static readonly string[] DecisionPool =
    [
        "Approve additional budget for the {0}",
        "Choose the supplier for the {0}",
        "Agree the phasing of works for the {0}",
        "Approve weekend works for the {0}",
        "Confirm the scope change requested for the {0}",
        "Agree the handover date of the {0}",
    ];

    /// <summary>Who the decisions of the story wait on — DEMO-1 asks for 30 in all; decided by their owner, withdrawn by the PM.</summary>
    private int _decisionNo;

    private async Task DecisionsAsync(DemoProject p)
    {
        var count = p.Spec.Shape switch
        {
            Shape.RedVariance or Shape.RedDelayed or Shape.AmberOverdue or Shape.AmberLateMilestone => 3,
            Shape.Completed or Shape.CompletedLate => 1,
            Shape.OnHold => 1,
            _ => 2,
        };
        for (var i = 0; i < count; i++)
        {
            var n = _decisionNo++;
            var owner = n % 5 is 0 or 2 ? Vp : p.Dept.Head;
            if (p.Dept == Office) owner = Vp;
            var milestone = p.Milestones.FirstOrDefault(m => m.Status != 3);
            DateOnly? neededBy = (n % 7) switch
            {
                0 or 3 => _clock.Day(-_random.Next(3, 15)),   // overdue while pending
                1 or 4 or 5 => _clock.Day(_random.Next(7, 40)),
                _ => null,
            };
            var created = await _api.PostAsync(p.Pm, $"api/projects/{p.Id}/decisions", new
            {
                title = string.Format(DecisionPool[n % DecisionPool.Length], p.Spec.Short.ToLowerInvariant() + " project"),
                description = "Needed to keep the plan on track; options and costs are in the attached note.",
                impactIfLate = "The next milestone moves by the same number of days.",
                neededByDate = neededBy is { } d ? DemoClock.S(d) : null,
                milestoneId = milestone?.Id,
                decisionOwnerUserId = owner.Id,
            });
            var outcome = p.Spec.Shape is Shape.Completed or Shape.CompletedLate ? 1 : (n % 15) switch
            {
                1 or 4 or 7 or 10 or 12 or 14 => 1,   // decided
                9 or 13 => 2,                          // withdrawn
                _ => 0,                                // pending
            };
            if (outcome == 1)
                await _api.PostAsync(owner, $"api/projects/{p.Id}/decisions/{created.Id()}/decide", new
                {
                    decisionText = "Agreed. Proceed as proposed and report the cost in the next status update.",
                });
            else if (outcome == 2)
                await _api.PostAsync(p.Pm, $"api/projects/{p.Id}/decisions/{created.Id()}/withdraw");
        }
    }

    private static readonly int[] StaleProjects = [3, 6, 16, 20];

    private async Task StatusUpdatesAsync(DemoProject p, bool draftOnly)
    {
        if (draftOnly) return;
        var completed = p.Spec.Shape is Shape.Completed or Shape.CompletedLate;
        var stale = StaleProjects.Contains(p.Spec.No);
        var newest = completed ? _clock.Past(p.End) : stale ? _clock.Day(-_random.Next(18, 26)) : _clock.Day(-_random.Next(1, 7));
        newest = _clock.Past(newest);
        var count = completed ? 2 : 4;
        var rag = p.Spec.Shape switch
        {
            Shape.RedVariance or Shape.RedDelayed => "red",
            Shape.AmberOverdue or Shape.AmberLateMilestone or Shape.AmberVariance => "amber",
            _ => "green",
        };
        for (var i = count - 1; i >= 0; i--)
        {
            var report = _clock.OnOrBefore(newest.AddDays(-14 * i));
            if (report < (p.ActualStart ?? p.Start)) continue;
            await _api.PostAsync(p.Pm, $"api/projects/{p.Id}/status-updates", new
            {
                reportDate = DemoClock.S(report),
                done = i == 0 && completed ? "Handover completed and the close-out report issued."
                    : "Completed the planned works for the fortnight; site inspections passed.",
                next = completed ? "Lessons learned session with the department." : "Start the next works package and confirm the test plan.",
                blockers = rag == "green" ? null : rag == "amber"
                    ? "Two tasks are behind; the contractor is adding a crew."
                    : "Equipment deliveries are late and the handover has moved.",
                headlineIssue = rag == "red" ? "Handover at risk" : rag == "amber" ? "Some tasks behind plan" : null,
                askOfSponsor = rag == "red" ? "Agree the revised handover date." : null,
                submit = true,
            });
        }
        if (p.Spec.No is 1 or 14)
            await _api.PostAsync(p.Pm, $"api/projects/{p.Id}/status-updates", new
            {
                reportDate = DemoClock.S(_clock.Past(_clock.Today)),
                done = "Draft — figures still being checked.",
                submit = false,
            });
    }

    // ── Item work: sub-items, updates, requests, escalations ─────────────────

    private static readonly string[] UpdatePool =
    [
        "Work started on site; first inspection booked.",
        "Contractor confirmed the crew for next week.",
        "Materials delivered and checked.",
        "Halfway through; no issues so far.",
        "Waiting for the building manager to confirm access.",
        "Completed and signed off by the department.",
    ];

    private async Task ItemWorkAsync(DemoProject p)
    {
        var items = p.Items;
        foreach (var item in items.Where(i => i.Status is 2 or 3 or 4).Take(8))
        {
            var author = item.Assignees.FirstOrDefault(a => a != Vp && !Heads.Contains(a)) ?? p.Pm;
            var notes = item.Status == 4 ? 2 : 1;
            for (var n = 0; n < notes; n++)
                await _api.PostAsync(author, $"api/action-items/{item.Id}/updates", new
                {
                    content = UpdatePool[(item.Title.Length + n * 3 + (item.Status == 4 ? 2 : 0)) % UpdatePool.Length],
                    isHighImportance = item.Status != 4 && _random.NextDouble() < 0.15,
                    submit = true,
                });
        }

        foreach (var item in items.Where(i => i.Status is 2 or 1 && i.Due >= _clock.Today && i.Start <= _clock.Day(30)).Take(3))
        {
            var span = item.Due.DayNumber - item.Start.DayNumber;
            if (span < 4) continue;
            var subs = span > 20 ? 3 : 2;
            for (var s = 0; s < subs; s++)
            {
                var start = _clock.OnOrAfter(item.Start.AddDays(span * s / subs));
                var end = _clock.OnOrBefore(item.Start.AddDays(span * (s + 1) / subs));
                if (end < start) end = start;
                if (end > item.Due) end = item.Due;
                var created = await _api.PostAsync(p.Pm, $"api/action-items/{item.Id}/sub-items", new
                {
                    title = new[] { "Prepare", "Check", "Confirm" }[s] + " " + item.Title.Split(" — ")[0].ToLowerInvariant(),
                    description = "Part of the parent action.",
                    startDate = DemoClock.S(start),
                    endDate = DemoClock.S(end),
                    assigneeIds = new[] { item.Assignees[0].Id },
                });
                if (s == 0 && start < _clock.Today)
                    await _api.PatchAsync(p.Pm, $"api/action-items/{item.Id}/sub-items/{created.Id()}/done", new { isDone = true });
            }
        }

        if (!p.Live) return;

        // A team member asks for more time on a task (reviewed by the project's managers).
        var worker = p.Dept.Members.FirstOrDefault();
        var candidate = items.FirstOrDefault(i => i.IsOpen && i.Due >= _clock.Today && i.Assignees.Contains(worker!)
            && _clock.AddWorkingDays(i.Due, 5) <= i.Milestone!.Due);
        if (worker is not null && candidate is not null)
        {
            var newDue = _clock.AddWorkingDays(candidate.Due, 5);
            await _api.PostAsync(worker, "api/action-items/workflow/date-change-request", new
            {
                actionItemId = candidate.Id,
                newStartDate = DemoClock.S(candidate.Start),
                newDueDate = DemoClock.S(newDue),
                reason = "The supplier moved the delivery by a week.",
            });
            if (p.Spec.No is 3 or 15)
            {
                var requests = await _api.GetAsync(p.Pm, $"api/action-items/workflow/action-item/{candidate.Id}");
                var pending = Items(requests).First(r => r.Str("status").Equals("pending", StringComparison.OrdinalIgnoreCase));
                await _api.PutAsync(p.Pm, $"api/action-items/workflow/requests/{pending.Id()}/review", new
                {
                    isApproved = true, reviewComment = "Agreed — still inside the milestone.",
                });
                candidate.Due = newDue;
            }
        }

        // Escalations on overdue tasks of the red projects.
        if (p.Spec.Shape is Shape.RedVariance or Shape.RedDelayed)
        {
            var late = items.FirstOrDefault(i => i.IsOpen && i.Due < _clock.Today);
            if (late is not null)
                await _api.PostAsync(Worker(late), "api/action-items/workflow/escalate", new
                {
                    actionItemId = late.Id,
                    reason = "Blocked by the contractor; needs a decision on extra resources.",
                });
        }
    }
}
