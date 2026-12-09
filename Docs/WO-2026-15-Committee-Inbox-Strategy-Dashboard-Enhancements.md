# Work Order WO-2026-15 — Committee Inbox, Strategy Links, Dashboard and Reporting Enhancements

**Seven requirements of 9 December 2026: committee actions in My Actions, drag and drop on dashboards, strategy widgets that follow the dashboard's workspaces, a workspace filter, several strategies per workspace, project completion by working days, and reporting views for the chatbot**

| Field | Value |
|---|---|
| Application | KUmmand Center (KU Action Tracker) |
| Requested by | Mohammad Khalifa Al-Omari — Enterprise Applications, Digital Services |
| Executor | Claude Code, one work package (or one step of it) per session |
| Date / status | 9 December 2026 — Draft for owner review |
| Code baseline | commit `5b5d2ba` (2026-12-09) plus WO-2026-12 F-8 step 1, built and awaiting commit |
| Backlog | `Docs/KUmmand-Center-Backlog.md` — order, hours, dependencies and what can run at the same time, for this and every open work order |
| Companions | `Docs/WO-2026-12-Executive-Dashboard-Widgets.md` (F-8 step 2 and W-1 … W-7 touch the same dashboard files — see each package's "Fits with"), `Docs/WO-2026-13-Outlook-Add-in.md`, `Docs/WO-2026-14-MoM-to-Actions.md` |

---

## 1. How to run this work order

Same cycle as WO-2026-11 (`Docs/WO-2026-11-Closeout-and-Backlog.md` §4):

> Read `Docs/WO-2026-15-Committee-Inbox-Strategy-Dashboard-Enhancements.md` and `Docs/KUmmand-Center-Backlog.md`. Work on package **<ID>** only. First give me a plan: what you found in the code and, read-only, in the database; the decisions you need from me; the steps and the migration, if any. Wait for my answers. Then build, following Section 6, and stop at the Section 7 stop conditions. Do not start the next package.

Each package ends with a report against its acceptance points, the rule-removal checks and the documentation files. Owner check → commit → migration → restart.

---

## 2. The requirements and what exists today

| # | Requirement (owner's words, shortened) | Exists today (checked at the baseline) | Package |
|---|---|---|---|
| 1 | Actions pushed by the committees management system into table `CMT_ActionsInbox` appear in My Actions; the user assigns one to themself, picks the project or workspace, the action item is created, the row is marked read and the new action item's id is written into its notes | **Nothing in the code names `CMT_ActionsInbox`** — no entity, no configuration, no script. The table is assumed to be in `ActionsCenter`, owned by the other system. `ActionItemService.CreateAsync`, the ownership rule and `ActionSource.Meeting` exist | CM-1, CM-2 |
| 2 | Drag and drop for components, especially on dashboards, to reorder them | The **builder's** layout editor already drags widgets in its list and from its palette (`@angular/cdk`, with buttons for everything). The dashboard page itself has no reordering; the standard dashboards refuse layout changes (system, 409) | DB-3 |
| 3 | Strategy widgets limited to the strategies attached to the dashboard's selected workspaces | A dashboard's workspace links narrow only the **project parts** of the strategy widgets (WO-2026-11 D-2, decision 3a). Objectives, KPIs and plans follow the viewer's strategic scope, whatever the workspaces | DB-2 |
| 4 | The user can filter by workspace on a dashboard | A workspace selector exists on the dashboard page, shown when more than one workspace is offered (`workspaces[]`, `?workspaceId=`; it can only narrow). WO-2026-12 F-8 step 2 (next in the other session) adds the filter bar and puts the context in the address | DB-1 |
| 5 | A workspace can be linked to more than one strategy; strategies are active or archived; projects cannot be connected to objectives of an archived strategy | One link: `Workspace.StrategicPlanId` (`PUT /api/workspaces/{id}/strategy`). `StrategicPlanStatus` has Draft / PendingApproval / Approved / Archived. The objective list for a project (`GetStrategicObjectivesForWorkspaceAsync`) reads that one plan and does not look at its status | ST-1, ST-2 |
| 6 | Project completion = working days completed ÷ the project's working days × 100, by planned start and end | Completion is the share of **done action items** (`ProjectService` stats `CompletionRate`; `ProjectRules.Progress`, falling back to the milestones' mean). A working-day share exists only for the **baseline** (`PortfolioRules.PlannedPercent` / `WindowPercent`, F-6) | PC-1 |
| 7 | A view for Osama (chatbot) with all details of projects, action items, milestones and assignees, with user names, e-mails, employee numbers and user ids | No database view. Users are `AspNetUsers`; HR data is the mirror `ku_employee_info` (`EmpNo`, `EmailAddress`, …) | RV-1 |

---

## 3. Open questions — confirm before starting

A plan reports its findings but does not wait for a decision a default already gives.

| # | Question | Default | Affects |
|---|---|---|---|
| Q1 | Where is `CMT_ActionsInbox` and what are its columns? In particular: how a row names the person it is for (e-mail, employee number, user name), the read flag, the notes column, a stable row id, title / description / due date, the committee and meeting it came from | **No default. The CM-1 plan reads the table's definition and a row count read-only and reports it; if the table is not in `ActionsCenter` or names no person, it stops** | CM-1 |
| Q2 | Which rows does a user see? | Unread rows addressed to that user, matched by the column of Q1 against the user's e-mail (else employee number through `ku_employee_info`). Nobody sees another person's rows; Admin sees none but their own. Rows addressed to nobody or to an unknown person are reported as a count in the plan, not shown | CM-1 |
| Q3 | "Assign them to themselves" | The converting user is the assignee, pre-selected and required; they may add others from the chosen place's assignable users. The user must be assignable there — otherwise that place is not offered | CM-1, CM-2 |
| Q4 | What is written back to the row? | Read flag set; notes get one line appended (existing notes kept): `KUMMAND_ACTION_ID=<action item id>;CODE=<item code>;BY=<user id>;AT=<UTC time>`. Nothing else in the row is changed. A second conversion of the same row is refused | CM-1 |
| Q5 | Can a user set a row aside without creating an action ("not for me", "already done")? | Yes: **Dismiss** marks it read with a notes line `KUMMAND_DISMISSED;BY=…;AT=…;REASON=…`. Tell the committees system's owner both formats before go-live | CM-1, CM-2 |
| Q6 | Source of the created item | `Source = Meeting`, `SourceReference` = the committee / meeting reference of the row (≤ 200), `SourceDate` = the meeting date when the row has one. No new `ActionSource` value | CM-1 |
| Q7 | Sync back to the committees system (status, completion) — the "delta sync" | Out of this work order. CM-1 only makes it possible: the id is in the notes, and Section 8 lists what the sync would need | – |
| Q8 | Reordering on a dashboard: whose order? | **Each user's own order of the widgets on a dashboard they can see**, saved per user, with "Reset to the standard order"; it works on the standard dashboards too. It changes order only — not which widgets are shown, their width or settings. The administrator's order stays the default. Alternative if you prefer: only administrators arrange, on the page instead of in the builder | DB-3 |
| Q9 | Other places to drag | Where a list already has up / down buttons: the strategic approver chain, internal classifications, sub-items. Buttons stay (keyboard). Nothing else | DB-3 |
| Q10 | Strategy widgets on a dashboard **without** workspace links and with no workspace chosen | Unchanged — everything in the viewer's strategic scope, as today. The limit applies only when the dashboard has links or a workspace is chosen | DB-2 |
| Q11 | A linked or chosen workspace that has no strategy | Its strategy widgets show an empty state "No strategy is linked to the selected workspaces", never everything | DB-2 |
| Q12 | Workspace filter: one workspace or several? | One at a time, as today, plus "All workspaces". Multi-select is not built | DB-1 |
| Q13 | Which plans can be linked to a workspace, and which objectives can a project take? | Link: any plan that is not Draft-only-visible to others — in practice Approved, Pending Approval and Archived stay linkable so history is kept; a **new** link to an Archived plan is refused. Objectives offered to a project: those of the workspace's linked plans that are **not Archived**. A project already linked to an objective of a plan that is archived later keeps the link, shown as "archived strategy"; it cannot be newly chosen | ST-1 |
| Q14 | "Strategies can be active or archived" | Uses the existing plan status: Archived = archived; everything else = active. No new field. The existing rule "one active plan per org unit" is unchanged — several plans on a workspace come from different org units or include archived ones | ST-1 |
| Q15 | Project completion: replace the present figure or show both? | **The requested formula becomes "Completion" everywhere** (project page, lists, My Projects, dashboards, the portfolio row, the weekly snapshot from its next run). The present figure stays beside it as **"Actions done"**. Note for the owner: the new figure measures **time passed**, not work done — a project that is late reads 100 % while work remains. That is why both are shown | PC-1 |
| Q16 | Completion details | Window = planned start … planned end, in working days of the project's workspace calendar; completed = working days up to and including yesterday (today counts when it has ended — the same rule as `WindowPercent`); 0 before the start, 100 after the end; Completed = 100; Draft and Pending Approval = 0; On Hold and Cancelled = the formula (frozen at the date they stopped is not built); one decimal | PC-1 |
| Q17 | Chatbot views: who reads them and what must they not show? | A read-only SQL login for the chatbot with SELECT on a new schema `chatbot` only — created by the DBA, not by the application. **Private workspaces and soft-deleted records are left out** (a flag column is not enough: the chatbot has no notion of who may see what). HR columns limited to employee number, name, e-mail, position, department. **Confirm the private-workspace default** — the alternative is to include them with `IsPrivateWorkspace = 1` and make the chatbot's owner responsible | RV-1 |
| Q18 | Does the chatbot answer every user from the same views? | Assumed yes, which is why private data is left out. Per-user answers need the chatbot to pass the user and call the API instead — out of scope | RV-1 |

---

## 4. Execution order

Hours are working hours for one package run by Claude Code in the Section 1 cycle (plan, owner answers, build with tests, report, owner check, commit, migration), estimated from the pace of WO-2026-11 and WO-2026-12. The order across all work orders is in the backlog file.

| Order | ID | Work package | Req. | Size | Hours | Migration | Depends on |
|---|---|---|---|---|---|---|---|
| 1 | ST-1 | Several strategic plans per workspace; archived rule — backend | 5 | M | 10 | Yes | – |
| 2 | ST-2 | Several strategic plans per workspace — frontend | 5 | M | 8 | No | ST-1 |
| 3 | DB-1 | Workspace filter on every dashboard | 4 | S | 6 | No | WO-2026-12 F-8 step 2 |
| 4 | PC-1 | Project completion by working days | 6 | M | 10 | No | – (before WO-2026-12 W-1) |
| 5 | DB-2 | Strategy widgets follow the dashboard's workspaces | 3 | M | 8 | No | ST-1, DB-1 |
| 6 | DB-3 | Drag and drop: each user's widget order; draggable lists | 2 | L | 12 | Yes | WO-2026-12 F-8 step 2 |
| 7 | CM-1 | Committee inbox — backend | 1 | M | 10 | Decided in the plan | Q1 |
| 8 | CM-2 | Committee inbox — My Actions | 1 | M | 8 | No | CM-1 |
| 9 | RV-1 | Reporting views for the chatbot | 7 | S | 6 | Yes (views only) | ST-1 (reads the new link table) |
| | | **Total** | | | **78** | | |

---

## 5. Work packages

Every package also meets the common acceptance criteria of Section 6.6.

#### ST-1 — Several strategic plans per workspace; archived rule (backend)

- **Data**: `WorkspaceStrategicPlan` (`WorkspaceId`, `StrategicPlanId`, `LinkedAt`, `LinkedByUserId`; unique on the pair; no soft delete — removing a link deletes the row). Migration `Add_WorkspaceStrategicPlans`: creates the table and **copies every existing `Workspace.StrategicPlanId` into it**. The old column stays and is no longer read or written (no data is dropped); say in the report where it was read.
- **API**: `GET /api/workspaces/{id}/strategies` (the links with plan name, org unit, period, status, `isArchived`, and how many of the workspace's projects use objectives of each); `PUT /api/workspaces/{id}/strategies` (the full list of plan ids; `Workspaces.Edit` + `[WorkspaceSettingsAccess]`). The old `PUT /api/workspaces/{id}/strategy` keeps working for one release as "replace the list with this one plan or none", so an old screen does not break. Workspace responses carry `strategicPlans[]`; the single `strategicPlanId` field stays, filled with the first active link, marked deprecated.
- **Rules** (one place, `WorkspaceStrategyRules`):
  - a new link to an Archived plan is refused (409); an existing link stays when its plan is archived later;
  - a link cannot be removed while a live project of the workspace is linked to an objective of that plan (409 naming how many) — Q13;
  - `GetStrategicObjectivesForWorkspaceAsync` returns the objectives of **all linked, non-archived** plans, each with its plan's name so the form can group them;
  - project create / update: a strategic project's objective must belong to a linked, non-archived plan **when the objective is set or changed**; an unchanged objective of an archived plan is kept (the PUT's "unchanged is not checked" pattern). Refusal 400 with "This objective belongs to an archived strategy."
  - project responses carry `strategicObjectivePlanId`, `…PlanName`, `strategicObjectivePlanArchived`.
- Everything that read `Workspace.StrategicPlanId` moves to the link table: the strategic-project precondition ("the workspace has a linked plan" → "has at least one linked, non-archived plan"), dashboards' strategy parts, exports. List them in the plan.
- The private-workspace rule: the link table has no query filter and no navigation from `Workspace` that a filter could follow (the Dashboard link tables' pattern) — read it only after the workspace was loaded through its own filter.

**Acceptance** — after the migration every workspace has exactly the link it had (before / after comparison); a workspace with two plans offers both plans' objectives and none from an archived one; a project keeps an objective whose plan is archived and cannot be moved to another archived one; removing a plan in use is refused with the count; the old single-plan route still works; a user who cannot see the workspace gets 404 on both routes.

**Fits with** — independent of the dashboard work; RV-1 and DB-2 read its table.

#### ST-2 — Several strategic plans per workspace (frontend)

- Workspace Settings → **Linked strategies** replaces "Linked Strategic Plan": the linked plans as rows (name, org unit, period, an **Active** or **Archived** badge, projects using it), add from a picker that leaves out archived and already linked plans, remove with `ConfirmDialogComponent`; the server's refusal shown in place (`showErrorHere`). Controls follow `canManageSettings` + `Workspaces.Edit`.
- The strategic-objective field of the four project edit screens (project form, project page drawer, My Projects drawers, workspace page drawer): objectives grouped by strategy; a current objective of an archived strategy stays selected, marked "archived strategy", and is not offered again once changed. One shared component so the four screens cannot differ.
- Project page header and Details view: the objective with its strategy's name and the archived mark.
- The workspace detail page's read-only summary lists the strategies.

**Acceptance** — the four project screens behave the same (one spec over the shared component, one per host); nothing calls the old single-plan route; both themes; keyboard.

#### DB-1 — Workspace filter on every dashboard

Requirement 4 is mostly there; this package makes it dependable and visible. **Run after WO-2026-12 F-8 step 2**, which rebuilds the same header as a filter bar.

- Plan first: for each of the five system dashboards and one administrator dashboard, with three kinds of user (sees many workspaces, sees one, sees none), record whether the selector appears and what it lists. Report the cases where a user would expect it and does not get it.
- The selector is part of the F-8 filter bar on **every** dashboard where at least one shown widget follows a workspace and the viewer is offered two or more; with exactly one, the workspace is named as text instead of silently applied.
- "All workspaces" is the first option. The choice is kept in the address (`?workspaceId=`, F-8's context) so a link or a reload shows the same thing, and is remembered per dashboard for the session.
- Every widget states its relation to the filter: follows it, or "Not filtered by workspace" in the widget's menu / tooltip for the ones that do not (after DB-2 the strategy widgets follow it).
- The drill-down lists already carry the chosen workspace; a test pins figure = list for each widget with a workspace chosen.

**Acceptance** — the nine recorded cases behave as the table in the report says; a chosen workspace survives reload and tab change; a widget's figure equals its drill-down's count with a workspace chosen, for every widget (table-driven); an unknown or hidden `workspaceId` in the address shows nothing and reveals nothing (existing rule, re-tested).

**Fits with** — same files as F-8 step 2 (`dashboard-view`, the filter bar): never at the same time as it.

#### PC-1 — Project completion by working days

- **Rule** `ProjectRules.TimeCompletion` (`DashboardRules.cs`, pure, working days passed in), built on the existing `PortfolioRules.WindowPercent` — not a second copy of the arithmetic: planned start … planned end of the project, as Q16.
- **One measure, two names** (Q15): everywhere `ProjectRules.Progress` or the project stats' `CompletionRate` is shown as the project's completion today, show **Completion** = the new rule and **Actions done** = the present figure. In the API: add `timeCompletion` and keep the existing fields' values and names (so the 38 widgets' parity tests and old clients do not change), then switch each screen's "Completion" label to the new field. List every screen in the plan: project page stats cards and Gantt header, project lists, My Projects, workspace page, strategy page's project list, the dashboards' project widgets and drill-downs, Excel exports, the portfolio row (`PercentComplete`), the weekly snapshot.
- **Portfolio and snapshots**: the portfolio row gets `TimeCompletion` beside `PercentComplete`; RAG, variance and planned % are **not** changed (they compare baseline with plan — a different question). `ProjectSnapshots` gets no new column in this package; if the owner wants the new figure's history, that is a column and a decision for the plan.
- Milestones: unchanged (their completion is entered by hand).
- The calendar comes from the project's own workspace (`GetForWorkspaceAsync`), resolved once per request for lists.

**Acceptance** — hand-computed cases in tests: not started, first day, mid-way across a weekend and a holiday, last day, after the end, start = end, a window with no working day, Completed, Draft; the same project shows the same Completion on every screen listed (one end-to-end test over the response fields each screen reads); the existing dashboards answer byte for byte as before except for the added field; lists of 100 projects do not resolve the calendar 100 times.

**Fits with** — **run before WO-2026-12 W-1**: the portfolio widgets show completion, and building them on the final meaning avoids redoing their fixtures. Touches `DashboardRules.cs` and `PortfolioSource.cs`: never at the same time as F-8 step 2 or a W package.

#### DB-2 — Strategy widgets follow the dashboard's workspaces

- **Rule**: for a strategy widget, the plans in view = the viewer's strategic scope **∩** the plans linked (ST-1) to the workspaces in the widget's scope — the dashboard's links the viewer can see, narrowed by the chosen workspace. No links and no choice = today's behaviour (Q10). No plan in the intersection = an empty state (Q11), never everything.
- Where: the `IDashboardAnalyticsService.GetStrategyAsync(year, narrowing)` overload and every strategy provider that uses it; the drill-down levels of those widgets (objective → KPIs → targets / actuals) use the same set, so a list always equals its figure. Archived plans appear only when the widget already shows them today.
- This replaces WO-2026-11 D-2's decision 3a ("strategy narrows only its project parts"). Record that in the report and in the documentation files.
- The builder: a strategy widget on a dashboard with workspace links shows a note "Shows the strategies linked to this dashboard's workspaces", and the preview applies the rule.
- The rule narrows only: a workspace link never shows a plan outside the viewer's strategic scope (a Strategy Editor stays in their subtree).

**Acceptance** — a dashboard linked to workspace A (plan P1) and B (plan P2): no choice → P1 and P2; A chosen → P1 only; a viewer whose scope holds only P2 → P2 or the empty state, never P1; an unlinked dashboard answers byte for byte as before; every strategy widget's figure equals its drill-down with and without a chosen workspace; a private workspace's link contributes nothing for a viewer who cannot see it and its plan's name is not revealed.

**Fits with** — needs ST-1's table and DB-1's selector. Touches the dashboard providers: never at the same time as a W package.

#### DB-3 — Drag and drop: each user's widget order; draggable lists

- **Data** (Q8): `DashboardUserLayout` (`DashboardId`, `UserId`, `OrderJson` — the user's widget ids in order —, `UpdatedAt`; unique on the pair). Migration `Add_DashboardUserLayouts`. Nothing on `Dashboard` or `DashboardWidget` changes.
- **API**: `PUT /api/dashboards/{id}/my-layout` (`Dashboard.View`; the ids must be widgets this user is shown on this dashboard — others are ignored, never an error that reveals them), `DELETE` = back to the standard order. `/mine` and `/{id}` return the widgets in the user's order: saved ids first in their order, then any widget added since, in the standard order; an id no longer shown is skipped. The order is applied **after** every visibility rule and changes no data scope.
- **Dashboard page**: an **Arrange** button turns on arranging: each widget gets a drag handle (`@angular/cdk/drag-drop`, already installed) and Move earlier / Move later buttons for the keyboard; rows are re-flowed with the existing `dashboardRows` so what is dropped is what is drawn; **Done** saves once, **Cancel** restores, **Reset to the standard order** deletes. While arranging, widget clicks (drill-downs) are off. Not available in the builder's preview or in print.
- **Builder** (administrators): dragging works on the "As drawn" rows as well as in the list — dropping there changes the same draft order.
- **Lists** (Q9): drag handles added beside the existing up / down buttons on the strategic approver chain, internal classifications and sub-items; the same save as the buttons.
- Screen readers: a live region announces "Moved <widget> to position n of m".

**Acceptance** — one user's order never changes another's or the standard order; a widget the user loses (permission, audience) disappears without breaking the saved order, and a new one appears at the end; the system dashboards can be arranged per user and still refuse definition changes (409 unchanged); everything a drag can do, the keyboard can do (spec); with no saved layout the page is byte for byte today's; the saved body cannot name a widget of another dashboard.

**Fits with** — after F-8 step 2 (same page). It touches the dashboard body, not the widgets, so it can run beside W-2 … W-5 in a separate worktree — see the backlog's rules.

#### CM-1 — Committee inbox (backend)

**Plan first (Q1):** read `CMT_ActionsInbox`'s definition (columns, types, keys, indexes), the row count, how many are unread, and how many rows' addressee matches an active user — read-only. Report it without row contents. Propose the column mapping and wait.

- **Mapping without ownership**: the table belongs to the committees system. Map it as an entity **excluded from migrations** (`ExcludeFromMigrations`) — the application never creates, alters or drops it — with only the columns the mapping needs. `IAppDbContext` exposes it read-only; the two writes below are the only writes, through one small service.
- **API** — `CommitteeInboxController`, `/api/committee-inbox`, every route `ActionItems.Create`:
  - `GET` — the caller's unread rows (Q2), newest first, paged: row id, title, description, due date, committee, meeting reference and date, received date. `GET /count` for the badge.
  - `GET /targets` — where this caller may create and be assigned: workspaces (standalone items) and projects that accept items, each with its milestones' windows. **Built from `IProjectAccessService`'s batch methods and the assignable-users pools — no second copy of a rule.** If WO-2026-13 O-1 is already built, reuse its target lists; if not, build them here in a shared service (`Features/CreateTargets`) that O-1 will reuse.
  - `POST /{rowId}/convert` — body: workspace **or** project (+ optional milestone), title, description, planned start, planned end, priority, extra assignees, tags. Steps: (1) the row is the caller's and unread, else 404; (2) **claim** it with one conditional update (`… WHERE <id> AND <unread>`) inside a transaction — of two requests exactly one continues, the other gets 409 "already converted"; (3) build `ActionItemCreateDto` with the caller as assignee (Q3) and the source of Q6, call `IActionItemService.CreateAsync` as the caller; (4) write the notes line of Q4; commit. A refusal by the service rolls the claim back and returns the service's own status and message. If the service cannot take part in an outer transaction, say so in the plan and use the two-step alternative: create first, then mark, with a notes marker that makes a retry find the item instead of creating a second one.
  - `POST /{rowId}/dismiss` (Q5) — reason ≤ 200.
  - `GET /api/action-items/{id}/committee-origin` (`ActionItems.View`) — for an item created here: committee, meeting reference and date, taken from a small link table **only if the plan shows the inbox row cannot be found again from the notes cheaply**; otherwise from the row.
- Text from the inbox is plain text: control characters removed, cut to the fields' lengths (title 255, description 5,000 with the remainder noted).
- No background job, no notification in this package: the rows appear when the user opens My Actions.

**Acceptance** — a user sees only their own unread rows (test with two users and one addressed to nobody); converting creates an item that differs from a web-form item only in source and the notes line; converting twice, or twice at once, creates one item; a refused create (non-working day, not assignable, closed project) leaves the row unread and unchanged; the notes line is appended, earlier notes intact; a place where the user is not assignable is never offered and is refused if sent; no migration script contains the inbox table.

**Fits with** — independent of the dashboard work. Shares the target lists with WO-2026-13 O-1 (whichever is built first owns them).

#### CM-2 — Committee inbox in My Actions (frontend)

- My Actions gets a section **"From committees (n)"** above the lists, shown only when the count is above zero and the user holds `ActionItems.Create`; collapsed to a one-line banner when there are more than five. Not counted in the My Actions stats cards.
- Each row: title, committee and meeting, date, due date, the text (expandable, `dir="auto"`), **Create action** and **Dismiss**.
- **Create action** opens the existing action drawer pattern pre-filled: title, description, planned end from the row; assignee = the user (fixed chip) plus optional others; **Where**: a workspace (standalone) or a project and milestone, from `/targets` only; the working-day hint, priority, tags and source fields the other action forms use (`<app-working-day-hint>`, `<app-tag-input>`, `<app-action-source-fields>` read-only for the source). Save → the row leaves the list, a toast links to the new item; a refusal is shown in the drawer (`showErrorHere`) and the row stays.
- **Dismiss** asks for an optional reason in `ConfirmDialogComponent`.
- The action item page shows "From committee: <committee>, <meeting>" under the source when `committee-origin` answers.
- The header badge is not changed (it counts approvals).

**Acceptance** — a user with nothing in the inbox sees no change on My Actions and makes one extra request (the count); the drawer cannot be saved for a place outside `/targets`; a 409 "already converted" removes the row and says so; both themes; keyboard only.

#### RV-1 — Reporting views for the chatbot

- **Views** in schema `chatbot`, created by one migration with `CREATE OR ALTER VIEW` (Down drops the views and the schema, nothing else). Explicit column lists, no `SELECT *`, enum numbers **and** their names:
  - `chatbot.vw_Projects` — code, name, description, status, classification (global and internal), workspace, owning org unit, planned / baseline / actual dates, lead project manager (user id, user name, display name, e-mail, employee number), strategic objective and its strategy, counts of milestones and action items (total, done, open, overdue by the stored status and date), created / updated;
  - `chatbot.vw_ProjectPeople` — one row per project and person: role (lead PM, additional PM, sponsor, viewer, team member) and the person columns;
  - `chatbot.vw_Milestones` — project, code, name, phase, status, planned / baseline dates, completion, gate / key flags, General flag;
  - `chatbot.vw_ActionItems` — code, title, description, status, priority, workspace, project and milestone (or standalone), planned / baseline / actual dates, progress, escalated, source fields, creator (person columns), tag names as one text, sub-item counts;
  - `chatbot.vw_ActionItemAssignees` — one row per item and assignee with the person columns;
  - `chatbot.vw_ActionItemSubItems` — with their assignees as one text;
  - `chatbot.vw_Users` — user id, user name, display name, e-mail, active, org unit, employee number, position, department (from `ku_employee_info`, joined by e-mail; say in the plan how many users match none or several).
- **Left out** (Q17): rows of private workspaces and soft-deleted records, everywhere, including through joins; HR columns beyond the five named; documents' content; comments and updates.
- "Overdue" in a view is the stored rule by date and status, documented in the view's header comment; completion by working days (PC-1) is **not** computed in SQL — it needs the calendar. The views expose the dates; if the chatbot needs the figure, it reads `ProjectSnapshots` through a further view, decided in the plan.
- A test builds the views on LocalDB from the migration and selects from each, so a later column rename fails the build instead of the chatbot; a second test compares each enum's names in the view with the C# enum.
- `Docs/Chatbot-Views.md`: every view and column with its meaning, the two rules above, sample queries, and the DBA's steps — create the login, grant `SELECT ON SCHEMA::chatbot`, nothing else. The application creates no login and grants nothing.

**Acceptance** — no view returns a row of a private workspace or a deleted record (test with seeded data of both); each project, milestone, item and assignee of the seeded public data appears exactly once in its view; the views survive the model as it is after ST-1; the migration's Down leaves the database as it was.

**Fits with** — touches only a migration and tests; can run beside anything, subject to the backlog's one-migration-at-a-time rule.

---

## 6. Rules for every work package

### 6.1 Read first
`CLAUDE.md`, `status.md`, `BACKEND_OVERVIEW.md`, `FRONTEND_OVERVIEW.md`, `Docs/WO-2026-11-Closeout-and-Backlog.md`, `Docs/KUmmand-Center-Backlog.md`, the files named in the package.

### 6.2 One rule, one place
Rights come from `IProjectAccessService`; working days from `IWorkCalendarService`; counting rules from `DashboardRules.cs`. A package adds no second copy of a rule; where a client copy is unavoidable it is named in the code as one ("change both together").

### 6.3 Seeing and narrowing
A dashboard, a link, a filter or a saved layout decides what is **shown**, never what can be **read**. A hidden workspace, plan or project is answered like one that does not exist.

### 6.4 Data and the database
Additive migrations; state what fails while one is pending; never drop a column that holds data. WO-2026-12 AM-7 applies: `ActionsCenter` is the working database; migrations per package with a before / after comparison; test records named "TEST — …", listed and soft-deleted; a test assigns or notifies nobody but the owner and the developers. **`CMT_ActionsInbox` is another system's table: no test row is converted or dismissed there without the owner naming the rows.**

### 6.5 Frontend and dependencies
Standalone components, signals, theme tokens, both themes, keyboard, `*appHasPermission`, `showErrorHere`, `ConfirmDialogComponent`. `@angular/cdk` drag and drop is installed. A new package or an upgrade is an owner decision.

### 6.6 Common acceptance criteria
1. `dotnet build`, `dotnet test`, `ng build`, `ng test` pass with no new warnings or failures.
2. New endpoints in Swagger with their policy; 401 / 403 / 404 / 409 as described.
3. No private-workspace record is revealed through a new route, view, filter or error message — proven by a test.
4. What the package does not name is unchanged (old build against new on the existing harness for the dashboards).
5. One rule-removal mutation per rule, each making a test fail.
6. The three documentation files and `CLAUDE.md`'s entity / feature lists updated.

---

## 7. Stop conditions

Stop and ask before continuing if:

- `CMT_ActionsInbox` is not in `ActionsCenter`, has no column that names a person, no read flag or no notes column — or writing to it needs a right the application's login does not have;
- the committees system would have to change for a package to work;
- a migration would alter or drop another system's table, or lose data of ours;
- a rule of the application would have to be relaxed or copied;
- PC-1 would change a figure of RAG, variance or planned %, or a stored snapshot;
- DB-2 would show a viewer a plan outside their strategic scope;
- RV-1 would have to include private workspaces, or create a login or a grant;
- the package's dashboard files are being changed by another session at the same time (see the backlog's rules);
- a new package or a package upgrade is needed.

---

## 8. Out of scope

Sync from KUmmand Center back to the committees system (it would need: a status / completion column or a second table on their side, a Data Sync job reading items by the ids in the notes, and their agreement on which system owns the status); pushing rows into the inbox; committee actions for people without a KUmmand Center account; multi-select workspace filter; arranging widget width or which widgets are shown per user; freezing completion while a project is on hold; changing RAG to use the new completion; per-user chatbot answers and any chatbot code; a "strategy" record separate from the strategic plan.

---

## Appendix — Traceability to the request

| # | Requested | Package |
|---|---|---|
| 1 | Committee actions in My Actions, self-assign, choose project or workspace, mark read, id in notes | CM-1, CM-2 |
| 2 | Drag and drop to reorder, especially on dashboards | DB-3 |
| 3 | Strategy widgets limited to the selected workspaces' strategies | DB-2 (needs ST-1) |
| 4 | Filter a dashboard by workspace | DB-1 |
| 5 | Several strategies per workspace; active / archived; no projects on archived objectives | ST-1, ST-2 |
| 6 | Project completion by working days | PC-1 |
| 7 | Views for the chatbot | RV-1 |
