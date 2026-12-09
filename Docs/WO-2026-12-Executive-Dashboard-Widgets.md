# Work Order WO-2026-12 — Executive Office Dashboard Widgets

**Portfolio overview · Department view · Project drill-down · Office action tracker · Portfolio roadmap**

| Field | Value |
|---|---|
| Application | KUmmand Center (KU Action Tracker) |
| Requested by | Mohammad Khalifa Al-Omari — Enterprise Applications, Digital Services |
| Executor | Claude Code, one work package (or one step of it) per session |
| Date / status | 7 December 2026 — Draft for owner review |
| Source | `VP_Office_Dashboard_Mockups_with_data_mapping_v1.2.pptx`, slides 2–6 (the five screens). Slide 7 (architecture) is used only for its "standardized records" and "calculation engine" boxes |
| Code baseline | commit `bf4126d` (2026-12-07, WO-2026-11 complete incl. D-5), `CLAUDE.md` dated 2026-11-27, `status.md` dated 2026-12-06 |
| Replaces | The prompt series in `Docs/WO-2026-12-VP-Dashboards-Outlook-Addin/prompts/` (27 November). It was written before P-4b and D-1 to D-5 and no longer matches the code. Do not run it |
| Companion | `Docs/WO-2026-13-Outlook-Add-in.md` |
| **Amendments** | **Owner decisions of 7 December 2026 (AM-1 to AM-5) are at the end of this file. Where they differ from Sections 2–5 and Appendix A, the amendment wins.** Q1, Q2, Q4 and Q13 are answered there |

**Out of this work order by the owner's instruction:** every other integration on the architecture slide — KUBee, MS Teams and President Office, AI LLMs, Fusion / ADERP, budget and procurement, the employee performance framework — and the mockup's "Meetings" and "VP inbox" navigation items.

---

## 1. How to run this work order

Same cycle as WO-2026-11 (see `Docs/WO-2026-11-Closeout-and-Backlog.md` §4):

1. Answer the open questions in Section 3. Each has a default; an unanswered question gets its default.
2. Hand Claude Code one package at a time, in the order of Section 4:

   > Read `Docs/WO-2026-12-Executive-Dashboard-Widgets.md`. Work on package **<ID>** only. First give me a plan: what you found in the code and, read-only, in production data that bears on it; the decisions you need from me; the steps (backend, then frontend) and the migration, if any. Wait for my answers. Then build, following Section 6, and stop at the Section 7 stop conditions. Do not start the next package.

3. Each package ends with a report against its acceptance points, the rule-removal (mutation) checks, and the three documentation files updated.
4. Owner check → commit → migration with a before / after comparison → restart. One commit per step.

---

## 2. Baseline — what the mockups need and what exists today

### 2.1 The dashboard framework (WO-2026-11 D-1 to D-5) — all reused

| Piece | Where | Used here for |
|---|---|---|
| Dashboard records, assignments (role, user, group, everyone), workspace links, widget audiences | `Dashboard`, `DashboardWidget`, `DashboardAssignment`, `DashboardWidgetAudience`, `DashboardWorkspace`, `UserGroup` | Unchanged. Five new dashboard-level settings are added (F-6, F-8) |
| Widget catalogue, 38 keys, one required permission per widget | `Features/Dashboards/Widgets/WidgetCatalog.cs`; client copy `widgets/widget-catalog.json` kept equal by `WidgetCatalogClientCopyTests` | 24 new keys (Appendix A) |
| Widget settings — integers only today (`topN`, `weeks`, `periodDays`); anything else is refused | `WidgetSettings.cs`, `WidgetSettingsFormComponent` | New setting types: switch, single choice, multiple choice (F-6) |
| Data per widget: provider → sources, each source computed once per scope | `WidgetDataProvider<T>`, `IWidgetSources`, `WidgetDataService`, `DashboardNarrowing` | A new portfolio source (F-6) and one provider per new widget |
| Routes `GET /api/dashboards/{id}/data`, `/widgets/{widgetId}/data`, `/widgets/{widgetId}/items` with `year` and `workspaceId` | `WidgetDataService`, `WidgetDrillService` | The same routes take the new filters (F-8) |
| Renderer, tabs, year and workspace selectors, per-widget loading / failure / empty | `features/dashboard/dashboard-view`, `DashboardBodyComponent`, `WIDGET_REGISTRY` | Filter bar, parameters, breadcrumb, print (F-8) |
| Drill-down drawer with levels, breadcrumb, Back, Esc | `drilldown-panel`, `drill-levels.ts`, `drill-rows.ts` | New row kinds: decision, status update, department |
| Builder with palette, settings drawer, preview, one-request save with version check | `/admin/dashboards/:id`, `PUT /api/admin/dashboards/{id}/definition` | The new dashboard settings; "Create office dashboard set" (W-6) |
| System dashboards, insert-only seeder | `SystemDashboards.cs`, `SystemDashboardSeeder` | Five new system dashboards (W-6) |

### 2.2 Data the mockups show

| # | Shown in the mockups | Exists today | Gap | Package |
|---|---|---|---|---|
| 1 | Baseline against forecast finish; variance in working days | **Baseline exists** (P-4b): `Project.BaselinePlannedStartDate / EndDate`, the same on milestones and action items, taken at approval and never changed. Managers change planned dates on active projects directly, with history in `ProjectScheduleChange`. `BaselineRules.SlipDays` gives the slip in calendar days | The **current planned end is the forecast** — no forecast field is added. Missing: the slip in working days | F-6 |
| 2 | Gates and key milestones (diamonds) | Milestones have `IsGeneral`, optional `Phase`; no gate flag | Two flags | F-1 |
| 3 | "Risks / issues" | `ProjectRisk` with rating and status; no issue type | A kind column | F-1 |
| 4 | Last status update, stale flag, Done / Next / Blockers, "request status update" | Nothing for projects (`ActionItemUpdate` is for action items) | New record | F-2 |
| 5 | Decisions pending, "ask of VP", impact if late | Nothing | New record | F-3 |
| 6 | Dependency arrows between projects; freeze bands | No dependencies; `WorkCalendarException` holds holidays, not freeze periods | Two new records, display only | F-4 |
| 7 | Action source (MoM, VP e-mail, manual, project milestone); "assigned by VP Office" | `ActionItem.CreatedByUserId`; no source; `UserGroup` exists | Source columns; a group filter | F-5 |
| 8 | On-time closure, average days to close, ageing 0–7 / 8–30 / 31–60 / 60+, extension requests | Actual dates (A-1), `StaffPerformanceRules` (on time / late), age buckets 0–7 / 8–30 / 31–90 / 90+, pending date-change requests | New rule members next to the existing ones | F-5 |
| 9 | RAG, % complete against plan, department roll-up, trend | Health (On track / At risk / Delayed) and progress in `ProjectRules`; `OrgUnit` tree with `HeadUserId`; `Project.OwnerOrgUnitId`, `Workspace.OrgUnitId` | RAG, planned %, department grouping | F-6 |
| 10 | 8-week history, trend arrows | Nothing stored over time. Hangfire 1.8 runs the data-sync jobs | Weekly snapshot job | F-7 |
| 11 | Department tabs, Type / RAG / Period filters, "Data as of", breadcrumb, screen-to-screen drill, PDF export | Year and workspace selectors only | Dashboard context | F-8 |
| 12 | "Scenario mode (what-if)" | Gantt bars can be moved and resized on the project page (AM-4), saving real dates | A mode that saves nothing | W-7 |

---

## 3. Open questions — confirm before starting

| # | Question | Default | Affects |
|---|---|---|---|
| Q1 | What is a "department"? | An `OrgUnit` that is a direct child of the dashboard's **root org unit** (a new dashboard setting). A project belongs to the department containing `Project.OwnerOrgUnitId`, else `Workspace.OrgUnitId`; otherwise "Other". Head = `OrgUnit.HeadUserId` | F-6, every widget |
| Q2 | Which action items are "assigned by the VP Office"? | Those created by a member of the dashboard's **office group** (a `UserGroup`, new dashboard setting). The filter narrows what the viewer already sees; it grants nothing | F-5, W-1, W-2, W-4 |
| Q3 | Is "forecast finish" a field of its own? | No. It is the current planned end; the baseline is the approved date (P-4b). Labels read "Baseline" and "Forecast" on these widgets only | F-6 |
| Q4 | RAG thresholds; manual override? | Active and On Hold projects only. **Red**: health Delayed, or more than 10 working days behind baseline. **Amber**: health At risk, or 1 working day or more behind. **Green**: otherwise. Thresholds in configuration. No manual override. A project never approved has no baseline: RAG from health alone | F-6 |
| Q5 | How is "planned %" worked out? | For a date: the mean over the project's live baselined milestones of the share of each baseline window that has passed, in working days (0 before start, 100 after due). No baselined milestone: the same over the project's baseline window | F-6 |
| Q6 | When is a project "stale"? When is a pending decision "old"? | No submitted status update for more than 14 days; pending for more than 10 days. Both in configuration | F-2, F-3 |
| Q7 | Who may be asked for a decision? | Only someone who already sees the project (its sponsors, managers, viewers, team, workspace admins and members). No new access path is created | F-3 |
| Q8 | Who may press "Request status update"? | The project's sponsors, viewers and managers, Admin, PMO Head; once per project in 24 hours | F-2 |
| Q9 | Live figures or a nightly cut? | Live, with the existing once-per-scope computation. "Data as of" is the time the figures were computed. Snapshots are weekly and serve history and trend only; no backfill of the past | F-6, F-7 |
| Q10 | The mockup's "Blocked" action status | Not added. The existing statuses are shown | W-2, W-4 |
| Q11 | "Export board pack (PDF)", "Export roadmap (PDF, A3)" | Print with a print style sheet (A4 landscape; A3 for the roadmap). No PDF library | F-8 |
| Q12 | "Message department head" | Opens an e-mail to the head (`mailto:`). No in-app messaging | W-2 |
| Q13 | Who gets the five new dashboards? | Nobody at first. They are seeded as system dashboards with no assignment. An administrator creates an **office dashboard set** (clones with root org unit, office group, workspaces and audience) | W-6 |
| Q14 | Scenario mode | Nothing is saved; optional; last | W-7 |
| Q15 | Required permission of the new widgets | Portfolio, project and roadmap widgets `Projects.View`; office-action widgets `Dashboard.View` plus the tracker's own list rules. No new permission area (the `Risks.*` area is checked nowhere today — not repeated) | Appendix A |

---

## 4. Execution order

| Order | ID | Work package | Size | Depends on |
|---|---|---|---|---|
| 1 | F-1 | Gate and key-milestone flags; risk kind | S | – |
| 2 | F-2 | Project status updates, stale rule, request an update | M | – |
| 3 | F-3 | Project decisions | M | – |
| 4 | F-4 | Cross-project dependencies; planning periods | M | F-1 |
| 5 | F-5 | Action source, office-group filter, closure rules | M | – |
| 6 | F-6 | Portfolio rules, portfolio source, dashboard and widget settings | L | F-1 to F-5 |
| 7 | F-7 | Weekly snapshots | M | F-6 |
| 8 | F-8 | Dashboard context: filter bar, parameters, drill between dashboards, breadcrumb, print | L | F-6 |
| 9 | W-1 | Portfolio overview widgets (6) | L | F-6, F-8 (trend: F-7) |
| 10 | W-2 | Department view widgets (3) | M | W-1 |
| 11 | W-3 | Project drill-down widgets (7) | L | F-7, F-8 |
| 12 | W-4 | Office action tracker widgets (5) | L | F-5, F-8 |
| 13 | W-5 | Roadmap widgets (3) | L | F-4, F-8 |
| 14 | W-6 | Five system dashboards; office dashboard set | M | W-1 to W-5 |
| 15 | W-7 | Roadmap scenario mode (optional) | L | W-5 |

F-1 to F-5 are independent of one another and of the dashboards; each is useful on the project and action pages by itself. F-5's data part is also needed by WO-2026-13 (O-2).

---

## 5. Work packages

Every package also meets the common acceptance criteria of Section 6.7.

### 5.1 Foundation

#### F-1 — Gate and key-milestone flags; risk kind

- **Data** (migration `Add_MilestoneGates_RiskKind`, additive, no backfill beyond defaults): `Milestone.IsGate`, `Milestone.IsKeyMilestone` (bool, default false); `ProjectRisk.Kind` (new enum `RiskKind { Risk = 0, Issue = 1 }`, default Risk).
- **Rules**: the General milestone (`IsGeneral`) cannot be a gate or key milestone. The flags are set by whoever may manage the project (`IProjectAccessService.EnsureCanManageAsync`) and are outside the baseline and the schedule-change history. `Kind` is editable like any risk field.
- **API / UI**: extend the milestone and risk DTOs and validators — no new controller. Milestone form: two switches; the project Gantt draws a gate as a diamond and marks a key milestone; milestone list: a badge. Risk form, register list, filter, stats and Excel export: "Risk" / "Issue".
- **State what fails while the migration is pending** and the safe order (as P-1 did for its `Projects` column).

**Acceptance** — a viewer or team member cannot set the flags (403 with the reason); existing rows read as not gate / not key / Risk; the existing dashboards' numbers are unchanged.

#### F-2 — Project status updates, stale rule, request an update

- **Data**: `ProjectStatusUpdate` — `Id`, `ProjectId`, `ReportDate`, `Done`, `Next`, `Blockers` (≤ 4000 each), `HeadlineIssue` (≤ 200), `AskOfSponsor` (≤ 200), `Status` (Draft / Submitted), `SubmittedAt`, `AuthorUserId`, audit, `IsDeleted` (drafts only). Query filter: draft privacy and private workspace through the project, written like the `ActionItemUpdate` filter (never navigate Workspace → Project in a filter).
- **Rules** (mirror Action Updates, A-3): a draft is visible to its author only, editable and deletable; submit is one-way; a submitted update is immutable for every role (409). Write: who may manage the project. Read: who sees the project. One draft per author per project.
- **Stale** (Q6): `Portfolio:StaleAfterDays` (default 14). Project responses gain `lastStatusUpdateAt`, `daysSinceStatusUpdate`, `isStale`.
- **Request an update** (Q8): `POST /api/projects/{id}/status-updates/request` → in-app notification and e-mail (`Project.StatusUpdateRequested`, values through `EmailPlaceholders.Encode`) to the lead and additional PMs, never to the requester; a second request within 24 hours is 409 naming the time of the first. The response flag `canRequestStatusUpdate` comes from `IProjectAccessService` so the button follows the server.
- **API**: `/api/projects/{id}/status-updates` — list (submitted + my draft), latest, create (optional `submit`), edit my draft, submit, delete my draft, request.
- **UI**: a "Status updates" tab on the project page (latest on top, history, compose form with Save draft / Submit and the Action Updates confirm text); a stale badge by the project title.

**Acceptance** — another user never sees a draft; a submitted update cannot be changed by Admin; a project-only viewer in a private workspace reads the updates, a non-member gets 404; the second request in 24 hours sends nothing.

#### F-3 — Project decisions

- **Data**: `ProjectDecision` — `Id`, `ProjectId`, `DecisionCode` (DEC-NNN per project, as `RiskCode`), `Title` (≤ 255), `Description` (≤ 4000), `ImpactIfLate` (≤ 500), `NeededByDate`, `MilestoneId` (optional, same project), `DecisionOwnerUserId`, `Status` (Pending / Decided / Withdrawn), `RaisedByUserId`, `RaisedAt`, `DecisionText` (≤ 4000), `DecidedByUserId`, `DecidedAt`, audit, `IsDeleted`. Query filter as `ProjectRisk`.
- **Rules**: raise, edit, withdraw — who may manage the project. Decide (text required) — the decision owner, the project's sponsors, Admin. The decision owner must be someone who already sees the project (Q7): the picker lists only those people and the server refuses anyone else. Decided and withdrawn decisions are read-only. Needed-by date follows the working-day rule (`EnsureWorkingDaysAsync`).
- **Permissions**: `Projects.View` to read, `Projects.Edit` plus the manage guard to write (Q15). Flags `canManage`, `canDecide` on each response from `IProjectAccessService` batch methods.
- **Notifications**: to the decision owner when raised; to the raiser and the project's managers when decided. Templates `Project.DecisionRaised`, `Project.DecisionDecided`.
- **API**: `/api/projects/{id}/decisions` (list with status filter, get, create, update, withdraw, decide, delete, restore, stats) and `GET /api/decisions/mine` (pending, the caller is the decision owner).
- **UI**: a "Decisions" tab on the project page with the pending count; form drawer; "Decide" dialog (`ConfirmDialogComponent` pattern); a "Decisions" tab on My Approvals listing `mine`.

**Acceptance** — a person who does not see the project cannot be chosen as decision owner; a team member cannot raise; a sponsor can decide; stats equal the list's rows for the same caller.

#### F-4 — Cross-project dependencies; planning periods

WO-2026-11 excluded dependencies that drive scheduling. These are **display only**.

- **Data**: `ProjectDependency` — `PredecessorProjectId`, `PredecessorMilestoneId?`, `SuccessorProjectId`, `SuccessorMilestoneId?`, `Note` (≤ 500), audit, `IsDeleted`; unique on the four ids among live rows. `PlanningPeriod` — `Name` (≤ 100), `StartDate`, `EndDate` (`DateOnly`, inclusive), `Kind` (Freeze / Information), `WorkCalendarId?` (null = every calendar), `IsActive`, audit, `IsDeleted`.
- **Rules**: a dependency never moves a date. Create / delete: who may manage the **successor** and sees the predecessor. No self-link, duplicate or cycle (409 naming the cycle). **Read: a dependency is returned only when the caller sees both ends**; a hidden end leaves no trace — no placeholder, no count. Deleting a milestone or project soft-deletes its dependencies in the same `SaveChanges` (project restore brings back only rows with the project's delete stamp — keep that rule). Planning periods do not change working-day maths; they are managed with the `Calendars` permissions.
- **Slack** = working days from the predecessor's planned date (milestone due, else project end) to the successor's (milestone start, else project start); negative = conflict. A pure function for F-6.
- **API**: `/api/projects/{id}/dependencies` (both directions, create, delete); `/api/planning-periods` (list with `from` / `to`, CRUD).
- **UI**: a "Dependencies" block on the project page (needs / needed by) with a project + milestone picker over projects the user sees; arrows on the project Gantt for links inside it; a "Planning periods" tab on the Calendars admin page; the project Gantt shades Freeze periods.

**Acceptance** — A → B → A is refused; a user who cannot see B gets no sign of A → B from any route (integration test in a private workspace).

#### F-5 — Action source, office-group filter, closure rules

- **Data** (migration `Add_ActionItemSource`): `ActionItem.Source` (enum `ActionSource { Manual = 0, Meeting = 1, Email = 2, ProjectMilestone = 3 }`, default Manual), `SourceReference` (≤ 200, e.g. "MoM 03-Nov"), `SourceDate?`. No backfill. Follow the `ITagSchemaState` precedent or state plainly what fails while the migration is pending — a new column on `ActionItems` breaks every action-item query on a database without it.
- **Rules**: chosen on create, correctable by whoever may work on the item (`canWork`); refused on a Done item like any field. `ProjectMilestone` is set when an item is created inside a named milestone from the Gantt, unless the user chose otherwise.
- **Office filter** (Q2): `createdByGroupId` on the action-item list filter and on the widget `items` route — items whose creator is a member of that group now. Applied after the caller's scope; the group must be one the dashboard names or one the caller may read.
- **Rule members added to `ActionItemRules`** (new only; each with its database predicate, as the existing ones): `DaysOverdue`, `DaysToClose` (created → actual end), office ageing buckets `0-7`, `8-30`, `31-60`, `60+` (the existing age buckets stay for the existing widgets), `IsExtensionRequest` (a pending date-change request whose requested end is later than the current one). **On time / late reuse `StaffPerformanceRules`**, including its "actual ends before the reliable day are not judged" rule — no second definition.
- **UI**: Source and reference on the action form, detail and edit drawers (send only when changed, as `tagsPatch`); list column and filter on My Actions and workspace lists; two Excel columns.

**Acceptance** — existing items read Manual; `createdByGroupId` never returns an item the caller could not already list; each new rule equals its predicate over a status × date matrix.

#### F-6 — Portfolio rules, portfolio source, dashboard and widget settings

- **`PortfolioRules`** — a new class in `Features/Dashboard/DashboardRules.cs`; `ProjectRules`, `ActionItemRules`, `BaselineRules`, `RiskRules`, `StaffPerformanceRules` are not edited. Pure functions with boundary tests: `VarianceWorkingDays` (baseline end → planned end by the project's workspace calendar; null without a baseline), `PlannedPercent(asOf)` (Q5), `Rag` (Q4, takes the existing health as an input), `MilestoneForecastStatus` (Done · Done late · Overdue · Late +N · At risk +N · On track · Not started · Added after approval), `IsStale`, `IsOldDecision`, `Trend`, dependency `Slack`. Thresholds from `PortfolioOptions` (`RedAboveWorkingDays` 10, `StaleAfterDays` 14, `DecisionOldAfterDays` 10, `MilestoneLoadThreshold` 8), section `Portfolio`.
- **Dashboard settings** (additive columns on `Dashboards`; part of the definition save with its version check; system dashboards keep "only assignments change"): `RootOrgUnitId?`, `OfficeGroupId?`. Builder → Details: org-unit picker and group picker. A widget that needs one and finds none says "This dashboard has no root org unit / office group yet." — never an error.
- **Portfolio source** on `IWidgetSources`, computed once per scope like the others: the **portfolio row set** — per visible project: id, code, name, type, internal classification, department, lead PM, status, health, RAG, % complete (`ProjectRules.Progress`), planned %, baseline and planned end, variance in working days, next open milestone (name, due, forecast status), milestone counts (total, done, late, at risk, due in 30 days, due in the period, on time in the period), open and overdue action items, open and overdue office actions, active risks by rating and kind, pending decisions (count, oldest age), last status update (date, headline issue, ask), stale flag. One round of queries, no N+1. Scope = the widget's existing scope (`IDashboardViewerService.GetScopeAsync`) ∩ projects under the root org unit, when set. **A project the caller cannot see contributes to no number.**
- **Department roll-up** from the row set (Q1): head, strategic / operational counts, RAG mix, mean % complete and planned %, milestones next 30 days, overdue milestones, office actions open / overdue, trend ("none" until F-7 has two snapshots).
- **Widget setting types**: add `Boolean`, `Choice` and `MultiChoice` (fixed option lists) to `WidgetSettingType`, `WidgetSettings.Normalize`, `WidgetSettingValues`, the catalogue JSON and `WidgetSettingsFormComponent`. Unknown settings and values stay refused (400).
- **Test fixture** `PortfolioTestData` (tests project): one root org unit, three departments, about 14 projects shaped like the mockup — late, stale, unbaselined, gates, a dependency, a decision, office actions, and one project in a private workspace the test viewer cannot see — with the expected figures written in the fixture. W-1 to W-5 assert against it.

**Acceptance** — each rule tested on both sides of its boundary (variance 0 / 1 / 10 / 11; no baseline; no milestones; Completed; On Hold); the fixture's row set equals the expected figures and the hidden project is in none; a second widget on the same dashboard does not recompute the source; the five existing system dashboards return byte-identical data before and after.

#### F-7 — Weekly snapshots

- **Data**: `ProjectSnapshot` — `ProjectId`, `SnapshotDate` (the last day of the week it describes), `PercentComplete`, `PlannedPercent`, `Rag?`, `PlannedEndDate`, `VarianceWorkingDays?`, `OpenActions`, `OverdueActions`, `ActiveHighRisks`, `PendingDecisions`, `MilestonesTotal`, `MilestonesDone`, `MilestonesLate`, `CreatedAt`; unique (`ProjectId`, `SnapshotDate`); query filter through the project.
- **Job**: a Hangfire recurring job. Default: a handler in the existing Data Sync framework (`IDataSyncJobHandler`, key `portfolio-snapshot`, weekly, Friday 18:00 Asia/Dubai) so the administrator gets schedule, enable switch, "run now" and run history on `/admin/data-sync` with no new screen — confirm in the plan that the framework suits a job that writes inside the application database; if not, a plain recurring job plus `POST /api/admin/portfolio/snapshots/run` (Admin). It runs in system context (no current user — the query filters are then unrestricted by design) through an internal entry point of the portfolio source that no controller can reach, for every live Active or On Hold project, and upserts one row per project per week. Idempotent; safe with several API instances.
- **Read side**: history for one project (N weeks) and "previous week" for a set of projects, both through the caller's visibility.
- No backfill. Until two snapshots exist, trend is "none" and history says "History starts <date>".

**Acceptance** — two runs in one week leave one row per project; a viewer never receives a snapshot of a hidden project; with the job disabled the API and every widget still work.

#### F-8 — Dashboard context: filter bar, parameters, drill between dashboards, breadcrumb, print

- **Context**: the data routes take, next to `year` and `workspaceId`: `departmentId`, `projectId`, `projectType`, `rag`, `period` (thisMonth / thisQuarter / thisYear / from–to). Each narrows and never widens; a department or project the caller cannot see behaves exactly like one that does not exist. The 38 existing widgets ignore the new values and return what they return today.
- **Client**: a signal-based context in the renderer mirrored in the URL (`?dept=&project=&type=&rag=&period=`), so a filtered view can be bookmarked; still **one request per change**.
- **Dashboard settings** (additive, in the definition save and the builder's Details step): which filter-bar controls to show (department tabs, type, RAG, period); a **required parameter** (none / department / project); **drill targets** (the dashboard to open for a department, for a project, "open tracker", "open roadmap").
- **Filter bar**: department tabs = "All departments" + the root's children holding at least one visible project; "Data as of <time>" with Refresh.
- **Required parameter**: opened without it, the dashboard shows a picker of the departments / projects in scope instead of empty widgets.
- **Drill between dashboards**: a new drill target "open dashboard with parameters". With no target set, a department click filters the current dashboard and a project click opens the project page — both always work. A target the viewer is not assigned to falls back the same way.
- **Breadcrumb**: dashboard › department › project, each step a link.
- **Print** (Q11): a Print action and a print style sheet — A4 landscape, A3 as a dashboard setting; navigation and controls hidden; a header line with name, filters and "Data as of"; widgets not split across pages; **printed in light colours whatever the user's theme** (the known dark-theme print defect must not be repeated here).

**Acceptance** — reloading or sharing the address restores the view, and another user opening it sees only their own data; the five existing dashboards are identical old build against new (same harness as D-3); keyboard reaches tabs, filters and breadcrumb; a six-widget dashboard prints without cut-off content.

### 5.2 Widgets

One provider and one component per catalogue key, specified in **Appendix A**. For every widget:

- **Backend**: a catalogue entry (key, category, title, description, required permission, default span, settings), a `WidgetDataProvider<T>` reading the F-6 portfolio source (add a query only for what the row set lacks), the client catalogue JSON updated. Every figure, colour band and flag is computed on the server; the client formats and draws.
- **Frontend**: a standalone component under `features/dashboard/widgets/`, registered in `WIDGET_REGISTRY` with its span and settings fields; drawn from a `WidgetState`; loading, failure with "Try again", empty and "not configured" states; drill-downs through the existing drawer and levels; chart rules of `CLAUDE.md` (`provideCharts`, fixed-height container); RAG shown by colour **and** word; one shared set of RAG tokens in `_theme-variables.scss`, at least 4.5:1 in both themes, rows at rest and hovered.
- **A list equals its figure** for the same viewer and filters.
- **Checks**: provider tests against `PortfolioTestData` incl. the hidden project and each setting; component specs on fixtures **generated from the DTOs**; the widget on its own on a scratch dashboard in the browser (figures, drill-downs, dark and light, 375 px, keyboard); rule-removal mutations.

| ID | Screen (mockup slide) | Widgets |
|---|---|---|
| W-1 | Portfolio overview (2) | `portfolio.stats`, `portfolio.department-health`, `portfolio.attention`, `office.actions-by-department`, `portfolio.type-split`, `portfolio.upcoming-gates` |
| W-2 | Department view (4) | `portfolio.project-table`, `portfolio.baseline-vs-forecast`, `office.actions-list` (+ `portfolio.stats` reused with other tiles) |
| W-3 | Project drill-down (5) | `project.header`, `project.stats`, `project.milestones`, `project.progress-history`, `project.decisions`, `project.risks-issues`, `project.latest-status` |
| W-4 | Office action tracker (6) | `office.actions-stats`, `office.actions-tracker`, `office.actions-by-owner`, `office.actions-by-source`, `office.actions-closed-per-week` |
| W-5 | Portfolio roadmap (3) | `roadmap.gantt`, `roadmap.load-by-month`, `roadmap.watch-list` |

Package-specific points:

- **W-1** — the existing `projects.attention`, `projects.type-split`, `projects.milestones` and `projects.behind-baseline` are **not changed**; the new widgets are separate keys with the mockup's columns.
- **W-2** — "Assign action to department" opens the existing New Action drawer; "Message department head" is a `mailto:` link (Q12). Both live on the dashboard header when the dashboard requires a department.
- **W-3** — buttons on `project.header` follow the server's flags (`canManage`, `canRequestStatusUpdate`); none is shown that would end in 403. `project.risks-issues` reuses the `risks.top-open` source with a project filter and the kind column — no second risk ranking.
- **W-4** — `office.actions-tracker` lists through the existing action-item list with the F-5 filters; no second query path. Its Board view is read-only (status changes keep going through the status-change workflow). "New action" and "Export to Excel" reuse what exists.
- **W-5** — built on the project Gantt's `gantt-layout.util.ts` and row rendering; no Gantt library. Bars are not draggable (that is W-7). A dependency with an end the viewer cannot see is neither drawn nor mentioned. The watch-list is fixed rules returning structured findings; the sentence is composed on the client from a template per finding type.

#### W-6 — Five system dashboards; office dashboard set

- Extend `SystemDashboards.cs` / the insert-only seeder with five system dashboards — **no assignment** (Q13), so nobody has a tab and nobody's landing page changes:

| System key | Requires | Filter bar | Layout |
|---|---|---|---|
| `exec-overview` | – | departments, type, RAG, period | `portfolio.stats` · `portfolio.department-health` · `portfolio.attention` (2) + `office.actions-by-department` (1) · `portfolio.type-split` (1) + `portfolio.upcoming-gates` (2) |
| `exec-department` | department | departments, type, RAG, period | `portfolio.stats` · `portfolio.project-table` · `portfolio.baseline-vs-forecast` (2) + `office.actions-list` (1) |
| `exec-project` | project | – | `project.header` · `project.stats` · `project.milestones` (2) + `project.progress-history` (1) · `project.decisions` + `project.risks-issues` + `project.latest-status` |
| `exec-actions` | – | departments | `office.actions-stats` · `office.actions-tracker` · `office.actions-by-owner` + `office.actions-by-source` + `office.actions-closed-per-week` |
| `exec-roadmap` | – | departments, RAG | `roadmap.gantt` · `roadmap.load-by-month` (2) + `roadmap.watch-list` (1) |

- **Create office dashboard set** (Dashboards Management, needs `DashboardManagement.Create` and `Assign`): asks once for a name prefix, root org unit, office group, workspaces and audience; clones the five in **one transaction**; wires the clones' drill targets to one another; only the overview clone takes the audience's tab order first. Names are neutral ("Executive portfolio overview") — the code never says "VP".
- State the exact rows the seeder inserts at the next production start, as D-3 and D-5 did.
- An administrator guide `Docs/Executive-Dashboards-Setup-Guide.md`.

**Acceptance** — after an upgrade every existing user has exactly the tabs they had; an administrator creates a set for one office in one flow and a member of the audience walks overview → department → project → back by mouse and by keyboard, seeing only permitted data; a second office's set shows different numbers from the same widgets.

#### W-7 — Roadmap scenario mode (optional)

- A toggle on `roadmap.gantt`. While on: a banner "Scenario — not saved. Live plans are unchanged."; project bar ends and gate diamonds can be moved by dragging (`@angular/cdk/drag-drop`) and by keyboard (arrow = one working day, Shift + arrow = one week), snapped to working days.
- `POST /api/dashboards/{id}/widgets/{widgetId}/scenario` takes up to 200 `{ projectId | milestoneId, newDate }` overrides and returns the roadmap, load and watch-list data computed by `PortfolioRules` on the overridden dates. **It writes nothing**, is not cached, and ignores an override for a record the caller cannot see.
- Moved bars keep a ghost outline of the original; Reset; Print prints the scenario with the banner; leaving with changes asks first.

**Acceptance** — the affected tables are identical before and after a scenario session (integration test); a viewer without edit rights can run a scenario; every move is announced to assistive technology.

---

## 6. Rules for every work package

### 6.1 Read first
`CLAUDE.md` (its conventions and every "a new … must …" rule apply), `status.md`, `BACKEND_OVERVIEW.md`, `FRONTEND_OVERVIEW.md`, `Docs/WO-2026-11-Closeout-and-Backlog.md`, then the files named in the package and one existing feature of the same shape.

### 6.2 Follow the code where it differs from the briefing
No MediatR; routes are `/api/<resource>`; entity keys are `Guid`, user ids `string`. The permission directive is `*appHasPermission`.

### 6.3 Data and the production database
- Migrations additive only; no rename, drop or re-type; backfills inside the migration and counted in the plan first.
- **The development machine is connected to the production database `ActionsCenter`.** Nothing in this work order writes test data there. Unit and integration tests run on in-memory / LocalDB databases; migrations are verified on throwaway LocalDB copies (empty, and production-like one migration behind) and applied to production only on the owner's request with a before / after comparison. Production is otherwise read-only, for findings.
- `Database:MigrateOnStartup` is off locally; a new startup seeder is registered through `RunSeederAsync` with the entity types it needs and is insert-only.
- For every migration, state what fails while it is pending and the safe order.

### 6.4 Access
- A dashboard, a widget, a filter or a group narrows; nothing here widens what a person may read. Visibility stays with the query filters, `IWorkspaceAccessResolver`, `IDashboardViewerService` and `IStrategicScopeService`. After any `IgnoreQueryFilters()` re-apply `WhereWorkspaceVisibleTo(_db)`.
- Every new write path calls an `IProjectAccessService` guard; every new response flag comes from its batch methods. A new route with a workspace id carries `[WorkspaceLevelAccess]` or `[WorkspaceSettingsAccess]`.
- A record the caller cannot see is never named, counted, drawn or hinted at — in a widget, a drill-down, an export, a dependency arrow, a watch-list sentence, an error message or a notification.

### 6.5 One rule, one place
Every definition lives in `DashboardRules.cs`. Where the client must repeat a rule (date validation only), the file pair is named and marked "change both together". Existing rule classes are not edited.

### 6.6 Frontend
Standalone components, signals, theme tokens only, both themes, 375 px, keyboard; `showErrorHere` in on-page error handlers; `ConfirmDialogComponent`; focus with `afterNextRender`; every date field uses the working-day hint and validator. No new npm or NuGet package without the owner's approval (`@angular/cdk` is already approved).

### 6.7 Common acceptance criteria
1. `dotnet build`, `dotnet test`, `ng build`, `ng test` pass with no new warnings or failures.
2. New endpoints appear in Swagger with their policy; 401 / 403 / 404 behave as described.
3. Private-workspace data is exposed by no new route, widget, export, job or notification — proven by a test with a hidden project.
4. Old build against new build in the browser for everything that existed before (the D-3 harness, mocks checked against the DTOs): identical except for the changes the package names.
5. One rule-removal mutation per rule, each making a test fail.
6. `status.md`, `BACKEND_OVERVIEW.md`, `FRONTEND_OVERVIEW.md` and the entity / feature lists of `CLAUDE.md` describe what was actually built.

---

## 7. Stop conditions

Stop and ask before continuing if:

- a default in Section 3 would be hard to reverse and has no answer (Q1 department, Q2 office actions, Q4 RAG, Q13 who gets the dashboards);
- a migration would drop, rename or re-type a column, or a backfill touches more rows than planned;
- the change would alter an existing rule class, the approval workflows, the baseline, the ownership rule, the private-workspace filters, or what any of the 38 existing widgets returns;
- a private-workspace filter would have to navigate Workspace → Project;
- a new package is needed;
- the code differs materially from Section 2.

---

## 8. Out of scope

KUBee, MS Teams and President Office, AI LLMs, Fusion / ADERP, budget and procurement, the employee performance framework; meetings and minutes; the VP inbox; AI extraction of actions; automatic rescheduling from dependencies and critical path; re-baselining; saving scenarios; a manual RAG override; a "Blocked" status; a PDF or Gantt library; in-app messaging; Azure AD group sync; changes to `/management`.

---

## Appendix A — Widget catalogue additions (24)

Common to all: title override, column span, workspace narrowing, audience, shown on / off (existing). "Scope" = the F-6 portfolio scope with the dashboard's filters.

### Portfolio (`Projects.View`)

| Key | Shows | Data and rules | Settings | Click opens |
|---|---|---|---|---|
| `portfolio.stats` | Stat tiles, chosen in settings: active projects (strategic · operational); health G / A / R with a bar; milestones on time (X of Y due this period); behind schedule; % complete vs plan; milestones next 30 days (N overdue); office actions open (overdue · due this week); decisions pending (N old); active high risks | Counts over projects with a RAG. Milestones on time = of live milestones with a baseline due date in the period, those done on or before it, or not yet due and planned on or before it | Tiles and their order (multi-choice) | The rows behind each tile |
| `portfolio.department-health` | Per department: head, strategic, operational, RAG mix, % complete / plan, milestones 30 days, overdue milestones, office actions, overdue office actions, trend (arrow and word) | Department roll-up. Trend: worse if red projects or total days behind grew since the previous snapshot, better if either fell and neither grew | Columns; show "Other" | Department → drill target, else filter; numbers → rows |
| `portfolio.attention` | Red and amber projects, worst first: project, department, type, RAG, issue, ask, variance (WD) | Issue = headline of the last submitted status update, else the top active risk or issue, else the rule that fired in words. Ask = the oldest pending decision, else the update's ask | `topN`; include amber | Project → drill target, else its page; ask → the decision |
| `portfolio.type-split` | Strategic and Operational rows: projects, RAG mix, % done, plan %, late | Row set by `ProjectType` | Group by internal classification instead (one-workspace dashboards) | Row sets / clears the type filter; numbers → projects |
| `portfolio.upcoming-gates` | Date, gate or key milestone, project, department, forecast status | Flagged milestones due within N days, plus overdue ones not done | Days ahead (7–90, default 30); all milestones; `topN` | Project page at the milestone; "Open roadmap" |
| `portfolio.project-table` | Code, project, type, RAG, PM, % done / plan, next milestone, due, variance (WD), open actions, last update (stale marked) | Row set; server-side sort and paging | Columns; default sort; include Draft and Pending Approval | Project → drill target; Excel export of the same rows |
| `portfolio.baseline-vs-forecast` | Per project over months: grey baseline bar, forecast bar, the part past baseline marked, today line | Baseline and planned dates; "no baseline" in words where there is none | Months back / ahead; `topN` | Project → drill target |

### Office actions (`Dashboard.View`; needs the dashboard's office group)

| Key | Shows | Data and rules | Settings | Click opens |
|---|---|---|---|---|
| `office.actions-by-department` | Per department: open, overdue, due this week, on-time %; total row; ageing bars 0–7, 8–30, 31–60, 60+ | F-5 rules; on-time over the period setting | `periodDays` (default 90); show ageing | Items behind each number or bar; "Open tracker" |
| `office.actions-list` | Most urgent open office actions: action, owner (+N), due, status | Open items, most days overdue first | `topN` (default 5) | The item; "View all N" → tracker |
| `office.actions-stats` | Open; overdue (% of open); due this week; on-time closure; average days to close; extension requests | F-5 rules | Tiles; targets for on-time % (default 80) and days (default 14); `periodDays` | Items; pending requests |
| `office.actions-tracker` | Filters (status, source, priority, owner); views Table, Board, By owner; id, action, department, owner, source, priority, assigned, due, days overdue, status, last update, project | The existing action-item list with the F-5 filters | Default view; columns; page size; show New action / Export | The item; New action; Excel export |
| `office.actions-by-owner` | Top owners: department, open, overdue, load bar | Open office actions by assignee; a shared item counts for each (said in a foot note) | `topN` (default 6) | That owner's items |
| `office.actions-by-source` | Bars: Meeting, E-mail, Manual, Project milestone | Open office actions by `Source` | Open only / all in period | Items with that source |
| `office.actions-closed-per-week` | Stacked bars per week: closed on time, closed late | Done items by actual end week; on time by `StaffPerformanceRules`; "not judged" completions named | `weeks` (default 4) | Items closed that week |

### Project (`Projects.View`; needs a project in the context)

| Key | Shows | Data and rules | Settings | Click opens |
|---|---|---|---|---|
| `project.header` | Code, name, RAG, type, sponsors, PM, objective, baseline date, last update with "stale: N days"; buttons Open full project plan, Request status update, Assign action | Project read + RAG + stale + flags | Buttons shown | Project page; F-2 request; New Action drawer |
| `project.stats` | % complete vs plan; last status update; forecast finish (+N wd vs baseline); milestones (X of Y, late, at risk); open actions (overdue); risks / issues (high) | The project's row | Tiles | Milestones; items; risk register |
| `project.milestones` | Milestone (gate marked), baseline, forecast, variance (WD), % done, status | `MilestoneForecastStatus`; "Added after approval" without variance | Gates and key only; phase column | Project page at the milestone |
| `project.progress-history` | Weekly % complete coloured by that week's RAG; planned % line | F-7 history plus the live current week | `weeks` (default 8) | Week values; "Show as table" |
| `project.decisions` | Pending decisions: raised, impact if late, needed by; old ones marked. Without a project: across the scope, with a project column | F-3 | Only mine; `topN` | The decision; Decide where `canDecide` |
| `project.risks-issues` | Top active risks and issues: kind, rating, owner, mitigation | `risks.top-open` source, one project | `topN` (default 3); kinds | The risk |
| `project.latest-status` | Done, Next, Blockers of the last submitted update; stale notice; last request | F-2; shown as text, never as markup | Lines before "Show more" | Status updates tab |

### Roadmap (`Projects.View`)

| Key | Shows | Data and rules | Settings | Click opens |
|---|---|---|---|---|
| `roadmap.gantt` | Projects grouped by department (collapsible, "N projects · xG yA zR"): RAG, code, name, S / O, % done; baseline line; bar start → planned end filled to % complete, coloured by RAG; gate diamonds; dependency arrows; planning-period bands; today line; quarters over months | Row set, flagged milestones, dependencies with both ends visible, planning periods in range. Each row also says its dependencies in words | Zoom (month / quarter / year); group by (department / type / workspace / none); show baseline, gates, dependencies, periods; range | Project → drill target |
| `roadmap.load-by-month` | Departments × months: gates and key milestones planned per month; totals; totals over the threshold marked by colour and word | By planned due month; threshold from options, overridable | Threshold; all milestones | Milestones in the cell |
| `roadmap.watch-list` | Findings by fixed rules: peak month (and a freeze right after it); tight dependency (slack under N working days); two same-department gates in one fortnight; more than N active projects in a department in a quarter; a gate inside a freeze | Structured findings from `PortfolioRules`; a rule that would need a hidden project yields nothing | Rules on / off; thresholds; maximum findings (default 6) | The projects or milestones named |

---

## Appendix B — Traceability to the mockup

| Mockup element | Package |
|---|---|
| Slide 2: KPI tiles; department health; projects needing attention; actions assigned by the office with ageing; strategic vs operational; gates next 30 days | W-1 |
| Slide 2: department tabs; Type / RAG / Period; Data as of; Export board pack | F-8 |
| Slide 3: roadmap, load table, watch-list | W-5 |
| Slide 3: Export roadmap (A3) | F-8 |
| Slide 3: Scenario mode | W-7 |
| Slide 4: department KPIs, projects table, baseline vs forecast, office actions | W-2 |
| Slide 4: Message department head; Assign action | W-2 |
| Slide 5: header, tiles, milestones, history, decisions, risks, latest status | W-3 |
| Slide 5: Request status update | F-2 |
| Slide 6: tiles, tracker (Table / Kanban / By owner), by owner, by source, closed per week, Export to Excel, New action | W-4 |
| Slides 2–6 as five linked screens | W-6 |
| Slide 7 "standardized records": Dependency, Status Update, Decision, Snapshot | F-4, F-2, F-3, F-7 |
| Slide 7 "calculation engine" | F-6, F-7 |
| Navigation: Meetings, VP inbox; slide 7 integrations | Out of scope |

---

## Amendments — owner decisions, 7 December 2026

These replace the defaults of Q1, Q2, Q4 and Q13. Where an amendment differs from Sections 2–5 or Appendix A, the amendment wins. Every package's plan must say how it applies them.

### AM-1 — A department is a sub org unit of the workspace's org unit (replaces Q1)

- The dashboard setting **root org unit is dropped**. The executive dashboards work on an **office workspace**: the workspace the viewer has chosen in the dashboard's existing workspace selector (chosen automatically when the viewer has one). The executive dashboards require a workspace: with several and none chosen, the dashboard shows the workspace picker instead of figures.
- **Root** = that workspace's `Workspace.OrgUnitId`. **Departments** = the direct child org units of the root. A workspace with no org unit: the widgets say "This workspace has no org unit yet." and show the workspace's own projects ungrouped.
- **"Sub-workspace"**: workspaces have no parent link in the data, and none is added. A sub-workspace is derived — a workspace whose org unit lies under the office workspace's org unit. Its projects belong to the department (child org unit) that contains that workspace's org unit.
- **Portfolio scope** = projects of the office workspace + projects of its sub-workspaces + projects whose `OwnerOrgUnitId` lies under the root — always ∩ what the viewer may see. A project's department: `OwnerOrgUnitId` when under the root, else its workspace's org unit; directly on the root or outside every child: "Other" (labelled with the office workspace's name).
- A dashboard may still pin one office workspace (new optional dashboard setting `OfficeWorkspaceId`, for clones made for one office); pinned = no picker.
- **Consequence to decide in the F-6 plan — visibility.** A dashboard never grants access. A VP sees a department's projects only where the existing rules let them: admin or member of that workspace, or a role on the project (sponsor, viewer, PM, team). A VP who is only a member of the office workspace will see the departments' figures as empty. Options: (a) default — the setup guide tells the administrator to add the VP as a member of each sub-workspace (no code, private workspaces stay private); (b) a workspace-level "office readers" rule that gives the office workspace's admins read access to its sub-workspaces — this changes the private-workspace filters and is a stop condition until the owner approves it explicitly.

### AM-2 — Office actions are action items created by a VP (replaces Q2)

- The dashboard setting **office group is dropped**.
- **Office action** = an action item whose creator (`CreatedByUserId`) holds the **VP** role (AM-5) and is an admin or member of the office workspace, and which lies in the portfolio scope of AM-1 or is a standalone item of the office workspace or one of its sub-workspaces. This covers both cases named by the owner: items a VP created anywhere in the office's scope, and new items the VP creates for the people of the workspace.
- "Created by a VP" is evaluated on the role **now** (a person who leaves the role stops counting; say so in the widget's foot note). To be confirmed in the F-5 plan with read-only production data: whether office staff create items on the VP's behalf — such items would not count under this rule.
- F-5: the list filter becomes `createdByOfficeOf=<workspaceId>` (server-resolved creators) instead of `createdByGroupId`. It still only narrows what the caller already sees.
- The "department" of an office action: its project's department, else the department of its workspace, else "Other".

### AM-3 — RAG thresholds are configured per workspace (replaces Q4's "in configuration")

- **Workspace Settings → new section "Project health thresholds"**: *Amber from N working days behind baseline* (default 1) and *Red above N working days behind baseline* (default 10); amber < red, 0–365; "Use system defaults" clears them. Stored as two nullable columns on `Workspaces` (additive; null = the system default from `Portfolio:AmberFromWorkingDays` / `Portfolio:RedAboveWorkingDays`). `PUT /api/workspaces/{id}/health-thresholds` with `[WorkspaceSettingsAccess]`, right `EnsureCanManageWorkspaceAsync` (the workspace's admins and Admin); `GET` for whoever sees the workspace at workspace level. State what fails while the migration is pending — a new column on `Workspaces` is read by almost every request.
- **A project's RAG uses the thresholds of its own workspace**, never the viewer's or the dashboard's, so a project shows the same colour on every dashboard and on its own page.
- The rest of Q4 stands: Active and On Hold projects only; health Delayed is red and At risk is amber whatever the thresholds; no manual override; no baseline = health alone.
- Stale days, "old decision" days and the milestone-load threshold stay system configuration unless the owner asks for them per workspace too.
- Belongs to **F-6** (rule, columns, API) with the settings section as its frontend step.

### AM-4 — A new role "VP" (new)

- Add `AppRoles.VP = "VP"` and seed it in `RoleSeeder` (insert-only; never touch an existing role of that name — check production read-only first: production already has roles the seeder does not know, such as SVP).
- **Default grants** in `DefaultRolePermissionsSeeder` — read-only and enough for the dashboards to draw: `Dashboard.View`, `Projects.View`, `Milestones.View`, `ActionItems.View`, `Workspaces.View`, `ActionItems.Create` (a VP assigns actions), and the strategy read permissions (`StrategicPlans.View`, `StrategicObjectives.View`, `KPIs.View`). Not granted: anything that edits projects, `ManagementDashboard.View`, administration. The plan lists the exact rows the seeder will insert in production; the owner may change the list before it runs. A VP usually holds other roles as well; effective permissions are merged as today.
- The role decides **who gets the dashboards** (AM-5) and **whose created actions are office actions** (AM-2). It grants no data access by itself (AM-1's visibility point).
- Belongs to **F-5** (first package that needs it); documentation lists the role with the others.

### AM-5 — The five executive dashboards go to the VP role (replaces Q13)

- W-6 seeds the five system dashboards (`exec-overview`, `exec-department`, `exec-project`, `exec-actions`, `exec-roadmap`) **assigned to the VP role** (by `AspNetRoles.Id`, as every role assignment). Holders of the role get the five tabs after the overview; nobody else's tabs change. With AM-1 and AM-2 a system dashboard needs no per-office configuration, so they work as seeded.
- **"Create office dashboard set" is removed from W-6.** An administrator who wants a variant clones a dashboard in Dashboards Management, as today.
- Tab order for a VP: the existing rule (User → Group → Role, then sort order). The five take sort orders after the existing system dashboards; `exec-overview` first among them. `exec-department` and `exec-project` need a parameter: they have a tab, and opened without a department / project they show the picker (F-8).
- **Any further dashboard created by this work order or later is seeded with no assignment**; the owner assigns it in Dashboards Management. The seeder stays insert-only: an assignment the owner removes is not re-added.
- The plan states the exact production rows: 5 `Dashboards`, their `DashboardWidgets`, 5 `DashboardAssignments` (role VP).

### AM-6 — Proposals accepted as written (owner, 7 December 2026)

The owner accepted every proposal and default in this file and will ask for changes after the work orders are complete. So: AM-1 visibility is option (a) — the VP is added as a member of each sub-workspace, no change to the private-workspace rules; a sub-workspace is derived from the org-unit tree, no parent link; items created by office staff do not count as office actions; the VP role gets the grants listed in AM-4. Every remaining question of Section 3 takes its default. A plan still reports findings, but does not wait for a decision that a default or an amendment already gives.

### AM-7 — The production database is the working database (owner, 7 December 2026; replaces Section 6.3's production rule and the matching stop condition)

`ActionsCenter` is not in real production use yet. Development, manual testing and browser checks use it directly, and "anything would write to the production database" is no longer a stop condition.

- Migrations are applied to it as part of each package, still with the before / after comparison of the existing data and still additive only (CLAUDE.md: no migration that loses data).
- Automated tests (`dotnet test`, the integration-test host, migration trials on throwaway LocalDB copies) keep their own databases — that is how the test suite is built, not a restriction.
- Records created while testing are named so they can be recognised ("TEST — …") and soft-deleted when the package is reported; the report lists them.
- The database holds about 1,690 real user accounts. A test must not assign items to, add to projects, or notify anyone but the owner and the developers — in-app notifications reach real people even while e-mail delivery is failing.
- To be revisited by the owner when the application goes into real use.

### AM-8 — Baseline moved: project actual end date and header facts (8 December 2026)

Built outside this work order and committed with F-4 (`e6acde0`): `Project.ActualEndDate` (nullable; set to today when a project moves to Completed unless the save gives the day; editable while Completed; null on every other status and on projects completed earlier — rules in `ProjectActualDates`), migration `Add_Project_ActualEndDate`, and a project page header card showing PM, sponsors, classifications, planned and actual dates.

- **F-6**: the portfolio row set carries `ActualEndDate`. A Completed project still has no RAG; where a widget shows a completed project, "finished on time / N working days late" compares the actual end with the baseline end, and is blank when the actual end is null.
- **F-7**: the snapshot may record it; no new column is required for it.
- **W-3**: `project.header` on the dashboard does not repeat what the page header card already shows; it links to the project page. `project.stats`' "forecast finish" tile shows the actual end for a Completed project.
- F-1 to F-4 are done and committed; the list of standing rules for later packages is in `status.md` and `CLAUDE.md`.

### AM-9 — Decisions taken in the F-6 plan (owner, 8 December 2026)

Built in F-6 step 1 (migration `Add_WorkspaceHealthThresholds_DashboardOfficeWorkspace`, applied 8 December). Later packages read these as the rule.

- **Office staff list (changes AM-2 and the AM-6 line "items created by office staff do not count").** Each workspace has an office staff list (`/api/workspaces/{id}/office-staff`, a section in Workspace Settings). An **office action** is an item created by someone who is an admin or member of the office workspace **and** either holds the VP role or is on that workspace's office staff list — evaluated at the time of the request. Everything else in AM-2 stands. The definition lives in `IOfficeScopeService`; W-1, W-2 and W-4 use it and never restate it.
- **Owning org unit on projects.** A project's `OwnerOrgUnitId` can be set and cleared in the project forms (any live org unit; `GET /api/projects/org-unit-options`). It decides the project's department as AM-1 says. The field's UI comes with F-6 step 2.
- **Interpretations accepted:** an On Hold project's RAG is judged as if it were Active; variance counts working days from baseline end to planned end on the project's own workspace calendar; "in the period" is the current calendar quarter until F-8 adds the period filter; health thresholds are set or cleared as a pair, amber below red; the office workspace is the pinned one, else the chosen one, else the only one on offer.
- **Separate fix, outside the packages:** risks are soft-deleted and restored with their project, and the risk routes answer 404 for a deleted or hidden project (own commit, between F-6 step 1 and step 2).
- **Data set-up the dashboards need (owner, no code):** assign the VP role; fill the office staff lists; set owning org units on projects; set org-unit heads; Digital Services has no child org units, so it has no departments until some are added.

### AM-10 — Fast-track rules from F-8 step 2 onward (owner, 9 December 2026)

Every package still open is run under `Docs/Fast-Track-to-18-Dec.md`. It replaces Section 1's plan-and-wait cycle, the per-step reports, the live run and browser comparison in every package, and the "every API stopped" rule before a migration; it keeps the migration trial and comparison, the hidden-project test, "a list equals its figure", the access guards and DTO-generated fixtures. Where it differs from Sections 1, 6 and 7 of this file, it wins. Scope and acceptance points are unchanged. W-6's "office dashboard set" stays removed (AM-5), whatever another list says.

### AM-11 — "% complete" in the executive widgets after WO-2026-15 PC-1 (9 December 2026)

WO-2026-15 PC-1 gives projects a second figure: **Completion** = the share of the planned window that has passed, in working days (`ProjectRules.TimeCompletion`), shown beside **Actions done** = the existing progress (`ProjectRules.Progress`, `PercentComplete`). PC-1 runs before W-1.

- Every "% complete vs plan" in this work order — the tiles of `portfolio.stats` and `project.stats`, the "% done / plan" columns of `portfolio.department-health`, `portfolio.type-split` and `portfolio.project-table`, the bar fill of `roadmap.gantt`, the bars of `project.progress-history` — compares **Actions done** with the planned % of the baseline. It is labelled "Actions done" (or "Done"), never "Completion".
- `TimeCompletion` is **not** used in any "vs plan" comparison: both sides would then measure time passed, and a project behind on its work would read as on plan. Where a widget shows a project's own figures (`project.stats`, `portfolio.project-table`), Completion may be shown as a third, separately labelled figure.
- RAG, variance and planned % are unchanged, as PC-1 itself says. `PortfolioTestData`'s expected figures for "% complete" stay the Actions-done figures.

### Effect on the packages

| Package | Change |
|---|---|
| F-5 | VP role (AM-4); office filter by creator role and office workspace (AM-2) instead of a group |
| F-6 | No `RootOrgUnitId` / `OfficeGroupId`; optional `OfficeWorkspaceId`; departments and scope by AM-1; RAG thresholds per workspace with the Workspace Settings section (AM-3); the visibility decision of AM-1 raised in the plan; `PortfolioTestData` gains an office workspace, two sub-workspaces with different thresholds, and a VP who is a member of only one of them |
| F-8 | The workspace selector doubles as the office-workspace choice; department tabs come from the chosen workspace's org unit |
| W-1, W-2, W-4 | "Not configured" states read "no org unit" / "choose a workspace"; office-action widgets use AM-2 |
| W-6 | Assigned to the VP role; no office dashboard set (AM-5) |
| Appendix A | "needs the dashboard's office group / root org unit" → "needs an office workspace" |
