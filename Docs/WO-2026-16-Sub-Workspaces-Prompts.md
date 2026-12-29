# WO-2026-16 — Division workspaces with department sub-workspaces: prompts for Claude Code

Prepared 2026-12-29. Five prompts, to be given one at a time and in order. Each package ends with a report; read it and give the go before starting the next one.

| Package | What it delivers | Migration |
|---|---|---|
| SW-1 | The parent link, its rules and the API (backend) | `Add_Workspace_Parent` (one nullable column) |
| SW-2 | Access that flows from a division to its sub-workspaces (backend) | none |
| SW-2b | The eight open workspace reads closed; top-level creation for Admin and PMO Head only (backend) | none |
| SW-3 | Inherited calendar and approver chain, with override (backend) | none expected |
| SW-4 | The screens (frontend) | none |
| SW-5 | Dashboards, chatbot views, test record, user notes | only if the chatbot views change |

## Decisions already taken by the owner (2026-12-29)

These are settled. A prompt repeats the ones it needs; do not reopen them.

- **D1** A workspace may have a parent workspace. Two levels only: a division workspace and its department sub-workspaces.
- **D2** Access flows downward only. An admin of the division is an admin of each sub-workspace. A member of the division can read each sub-workspace. Nothing flows upward or sideways: a department's people get no access to the division workspace or to sibling departments.
- **D3** An inherited member reads only. Inherited membership does not let someone create items or projects in the sub-workspace, does not put them in its assignee pool, and does not make them an office creator there.
- **D4** A private workspace takes no part: it cannot be a parent and cannot be a sub-workspace. The private-workspace rule stays exactly as it is.
- **D5** A sub-workspace with no calendar of its own uses the division's calendar. A sub-workspace with no strategic-project approver chain of its own uses the division's chain. Either can be replaced by the sub-workspace's own, and put back to inherited.
- **D6** An existing workspace can be placed under a parent, moved to another parent or made top-level again. Only the system Admin role may do that.
- **D7** Sub-workspaces are created on demand. Nothing is generated from the org chart.
- **D8** All other settings stay per workspace and are not inherited: admins, members, project-manager list, office staff, health thresholds, internal classifications, tags, linked strategies.

---

## Prompt 1 — SW-1: the parent link (backend)

```text
WO-2026-16 SW-1 — Sub-workspaces: the parent link, its rules and the API. Backend only.

Read CLAUDE.MD first and follow it. Before writing code, reply with your plan, the files you
will touch and any question; wait for my go.

GOAL
A workspace can have a parent workspace, so that a division workspace holds department
sub-workspaces. This package adds the link and its rules only. It must change nobody's access:
SW-2 does that.

DECIDED (do not reopen)
- Two levels only: a workspace that has a parent cannot be a parent; a workspace that has
  children cannot be given a parent.
- A private workspace cannot be a parent and cannot be a sub-workspace. A workspace that is a
  parent or a sub-workspace cannot be made private.
- The sub-workspace's org unit must be the parent's org unit or lie under it in the OrgUnit
  tree. Both must have an org unit.
- Only the system Admin role may set, change or clear the parent of an EXISTING workspace.
- Creating a new sub-workspace under a division: whoever may manage that division's settings
  (the existing EnsureCanManageWorkspaceAsync rule) and holds Workspaces.Create.
- Nothing is created automatically from the org chart.

SCOPE
1. Workspace.ParentWorkspaceId (nullable Guid, self FK Restrict, index). No navigation that
   lets a query filter walk Workspace -> Workspace -> Project; keep the filters as they are.
2. Migration Add_Workspace_Parent: the one nullable column, FK and index. No backfill. Down
   drops only what Up added. It must lose no data.
3. A pure rules class (Features/Workspaces/WorkspaceHierarchyRules) holding every check above,
   each refusal an IUserFacingException with a sentence a user can act on.
   400 for a rule broken by the body, 409 for a state conflict, 404 for a parent the caller
   cannot see (hidden = unknown: the same answer as a made-up id).
4. API:
   - POST /api/workspaces takes an optional parentWorkspaceId.
   - PUT /api/workspaces/{id}/parent (set or change) and DELETE /api/workspaces/{id}/parent
     (make top-level): Admin role only, Workspaces.Edit, [WorkspaceSettingsAccess].
     PUT /api/workspaces/{id} must ignore parentWorkspaceId, so an old screen cannot move a
     workspace by accident.
   - Workspace responses carry parentWorkspaceId, parentWorkspaceTitle (only when the caller
     sees the parent at workspace level, else both left out), subWorkspaceCount, and the flags
     canAddSubWorkspace and canChangeParent. Flags come from IProjectAccessService so
     OwnershipRuleTests can check flag = guard.
   - GET /api/workspaces/{id}/sub-workspaces: the children the caller sees, Workspaces.View,
     [WorkspaceLevelAccess].
5. Deleting or deactivating a parent that still has live sub-workspaces is refused (409) and
   names how many.
6. The setting of IsPrivate on create and update must run the new rule.

OUT OF SCOPE
Any change to who sees or may change what (SW-2), inherited settings (SW-3), screens (SW-4),
dashboards and chatbot views (SW-5).

TESTS
Unit tests for every rule and its message. Integration tests per persona for the new routes
(Admin, PMO Head, division admin, division member, department admin, outsider), including
hidden = unknown. WorkspaceRouteAccessTests and WorkspaceSettingsAccessTests must pass with the
new routes. A test that the answers of every existing workspace and project route are byte for
byte the same for a database with no parent links, apart from the new fields.

MIGRATION
Verify on LocalDB. Do NOT apply it to ActionsCenter; tell me the exact command and what fails
while it is pending, and wait for my yes.

DONE MEANS
Build and all tests green; status.md, BACKEND_OVERVIEW.md and CLAUDE.MD updated as CLAUDE.MD
requires; a short report: what changed, what you decided on your own, what is still open.
```

---

## Prompt 2 — SW-2: access flows down (backend)

```text
WO-2026-16 SW-2 — Sub-workspaces: access from a division to its sub-workspaces. Backend only,
no migration. SW-1 is merged and its migration applied.

Read CLAUDE.MD first and follow it. Before writing code, reply with (a) your plan and (b) the
inventory described under STEP 1; wait for my go.

WHAT SW-1 ESTABLISHED (commit a4c31aa; migration applied to ActionsCenter 2026-12-29 09:52 UTC)
- "Sees a workspace" has two meanings in the code. WhereWorkspaceLevelVisibleTo and the query
  filters hide only private workspaces. The workspace list, [WorkspaceSettingsAccess] and the
  scoping of projects and items use IWorkspaceAccessResolver: Admin / PMO roles, plus the
  workspace's admins and members. SW-2 changes the SECOND meaning only. Private workspaces are
  outside the hierarchy, so WhereWorkspaceLevelVisibleTo and every query filter stay as they are.
- The SW-1 fields and routes (parentWorkspaceId / Title, subWorkspaceCount, orgUnitOutsideParent,
  GET /{id}/sub-workspaces, the 404 for a parent outside the caller's list) already follow the
  resolver. After SW-2 a division's admins and members see its sub-workspaces through them with
  no further change; a department's people still get no parent fields. SW-1 tests that pinned
  "a division member sees only the departments they belong to" change on purpose: list each one.
- "Sub-workspace" here means the ParentWorkspaceId link. The executive dashboards' org-tree
  scope (IOfficeScopeService, WO-2026-12 AM-1) is a different thing and must not change.
- The 926 recorded calls from before SW-1 are the baseline for this package's equivalence test.

DECIDED (do not reopen)
- Downward only. An admin of a division workspace is an admin of each of its sub-workspaces.
  A member of a division workspace can read each of its sub-workspaces.
- Nothing flows upward or sideways. A department's admins and members get nothing in the
  division workspace or in sibling sub-workspaces.
- An inherited member reads only: no right to create standalone items or projects there, not
  in the assignee pool, not an office creator, not on any people picker of the sub-workspace.
- An inherited admin has exactly the rights of a direct admin of the sub-workspace.
- Private workspaces are outside the hierarchy (SW-1 refuses them), so the private-workspace
  query filters in AppDbContext must not change at all.
- Admin, PMO Head and PMO Analyst keep today's visibility. Project-role-only people keep
  exactly the P-2 ceiling.
- Role permissions do not change. The hierarchy only changes which workspaces a person counts
  as admin or member of.

STEP 1 — INVENTORY (report before coding)
List every place that reads WorkspaceAdmins or WorkspaceMembers, or asks "is this user an
admin / member of this workspace", and for each say which of these it becomes:
  A. direct or inherited admin
  B. direct admin or member, or inherited admin or member (read access)
  C. direct only (unchanged)
At least: WorkspaceAccessResolver.GetVisibleWorkspaceIdsAsync, WhereWorkspaceLevelVisibleTo,
IsWorkspaceLevelVisibleAsync, the batch methods of IProjectAccessService
(GetManageableWorkspaceIdsAsync, GetCreatableWorkspaceIdsAsync, GetManyAsync,
GetItemRightsAsync), ICreateTargetsService, IWorkspaceService.GetAssignableUsersAsync,
OfficeScopeService, DecisionPeople, the notification recipient helpers, the dashboard scope
services, and the committee inbox and Outlook add-in targets (they must stay byte for byte for
callers with no inherited access).

SCOPE
1. One place that answers "which workspaces is this user an inherited admin / inherited member
   of" (two levels, one query per request, cached per request like the existing role lookups).
   Everything else reads it; no second copy of the rule.
2. Apply the inventory as agreed.
3. Workspace responses say how the caller got in: accessVia = direct | parent, and for an
   inherited member canManageSettings, canCreateProjects and canCreateActionItems are false.
4. The admins and members lists of a sub-workspace show only its own people; a separate
   read-only list names the people who come from the division (GET
   /api/workspaces/{id}/inherited-people, Workspaces.View, [WorkspaceLevelAccess]).
5. Removing someone from the division, or moving a workspace to another parent, takes effect
   on the next request.

TESTS
- OwnershipRuleTests: add the personas division admin, division member, department admin,
  department member, each against a division workspace, its sub-workspace and a sibling;
  flag = guard for every one.
- Upward and sideways are closed: a department admin asking for the division workspace or a
  sibling gets the same 404 as for a made-up id, on every workspace-level route.
- An inherited member is refused (403, with the reason) on every create and write path of the
  sub-workspace, and is absent from its assignee pool and pickers.
- Lists equal figures: for an inherited reader, project lists, action-item lists, My Projects,
  dashboards and drill-downs agree with each other.
- Equivalence: for a database with no parent links, every production role combination gets
  byte for byte the answers of the build before this package.

DONE MEANS
Build and all tests green; status.md, BACKEND_OVERVIEW.md and CLAUDE.MD updated; the inventory
table kept in BACKEND_OVERVIEW.md as the reference for future write paths; a short report:
what changed, what you decided on your own, what is still open. Change no role grants. Show me
the commit message (2026-12-29-HHmm-SW-2-01 style) and wait for my yes; do not push.
```

---

## Prompt 2b — SW-2b: close the open workspace reads; top-level creation (backend)

Added 2026-12-29 after SW-2's report. Owner decisions: do this before SW-3; only the Admin and PMO Head roles create a top-level workspace.

```text
WO-2026-16 SW-2b — Close the eight open workspace reads; restrict who creates a top-level
workspace. Backend only, no migration. SW-2 is committed (90fe4ee).

Read CLAUDE.MD first and follow it. Before writing code, reply with your plan, the caller
inventory described under STEP 1 and any question; wait for my go.

WHY
SW-2's report lists eight GET routes that answer anyone who knows a non-private workspace's
id. Role permissions are about to be granted more widely so that division people can use
sub-workspaces; these reads must be closed first.

DECIDED (do not reopen)
- A workspace's details are read only by people who have it in their workspace list
  (IWorkspaceAccessResolver: Admin / PMO roles, its admins and members, direct or inherited).
  Everyone else gets the same 404 as for a made-up id, with the same text.
- A person who reaches a project only through a project role keeps exactly what they have
  today for that project, through the project routes (/projects/{id}/calendar,
  /assignable-users, people-lookup). They do not read the workspace's routes.
- Only the Admin and PMO Head roles create a top-level workspace (no parent). Anyone else
  holding Workspaces.Create can only create a sub-workspace under a division they manage
  (the SW-1 rule). Refused top-level create: 403 with a sentence that says so.
- Role permissions on the routes stay as they are. Change no role grants.

STEP 1 — CALLER INVENTORY (report before coding)
For each of the eight routes (the workspace itself, members, strategic-project-approvers,
strategies, stats; and the three that need only a sign-in: assignable-users, project-managers,
calendar), list every caller in the web app, the Outlook add-in pane and the backend, and say
who calls it today without having the workspace in their list. In particular:
- the project forms' lead-PM list (project-managers) for someone on the PM list who is not an
  admin or member: P-1 let PM-list people read classifications for this reason; say whether
  the same carve-out is needed here and propose the narrowest one;
- the calendar route for any signed-in user (C-3) and injectWorkspaceCalendar;
- assignable-users from action forms.
If closing a route would break a screen for someone who legitimately uses it today, stop and
propose the fix (a project-scoped route or a narrow carve-out) before coding.

SCOPE
1. The eight routes answer 404 to callers outside the resolver's list, subject to the
   carve-outs agreed after STEP 1. Do it in one place (an attribute or the existing
   [WorkspaceSettingsAccess] / [WorkspaceLevelAccess] machinery), not eight copies.
2. WorkspaceRouteAccessTests gains the rule so that a new workspace read route cannot be left
   open again.
3. The older "not found" wording that lets a hidden private workspace be told from a made-up
   id (status.md) is fixed on these routes: one text for both.
4. Top-level creation: the rule lives in IProjectAccessService with a flag
   (canCreateTopLevelWorkspace on GET /api/workspaces's envelope or the summary: propose
   where), and OwnershipRuleTests checks flag = guard.
5. Frontend: only what the inventory shows is needed so that no screen calls a route that now
   answers 404 for its user. No new screens.

TESTS
- Every persona (Admin, PMO Head, PMO Analyst, division admin, division member, department
  admin, department member, PM-list-only, project-role-only, outsider) on each of the eight
  routes, hidden compared with a made-up id byte for byte.
- Equivalence: callers who have the workspace in their list get byte for byte the answers of
  the build before this package (reuse the recorded calls; list every recorded answer that
  changes and why: each must be an outsider's).
- Top-level create per role; sub-workspace create unchanged from SW-1.

DONE MEANS
Build and all tests green; status.md (the two items removed from the open list),
BACKEND_OVERVIEW.md, FRONTEND_OVERVIEW.md if touched, and CLAUDE.MD updated; a short report:
what changed, what you decided on your own, what is still open, and which answers changed for
whom. Show me the commit message and wait for my yes; do not push.
```

---

## Prompt 3 — SW-3: inherited calendar and approver chain (backend)

```text
WO-2026-16 SW-3 — Sub-workspaces: inherited working calendar and strategic-project approver
chain, each replaceable. Backend only. SW-1 and SW-2 are merged.

Read CLAUDE.MD first and follow it. Reply with your plan and questions first; wait for my go.

WHAT THE EARLIER PACKAGES ESTABLISHED
- Access to a sub-workspace comes from InheritedWorkspaceAccess (SW-2). An inherited admin may
  change the sub-workspace's settings, so they may set or clear its own calendar and approvers.
- Every GET with a workspace id answers only people who have the workspace in their list;
  people on its Project Managers list keep four reads, calendar among them (SW-2b). Screens
  now read the calendar through GET /api/projects/{id}/calendar and
  GET /api/action-items/{id}/calendar. All three calendar routes must give the same resolved
  calendar.
- A division is named only to callers who have it in their list. For anyone else an inherited
  setting is marked inherited without naming where from.
- Inherited people are on no people list, picker or notification list (SW-2, Q2). The
  approvers of an inherited chain are the division's own approver rows, used as they are.

DECIDED (do not reopen)
- A sub-workspace with no working calendar of its own uses its division's calendar; if the
  division has none, the default calendar, as today.
- A sub-workspace with no strategic-project approver chain of its own uses its division's
  chain. The moment the sub-workspace has at least one approver of its own, only its own chain
  applies. Removing all of its own approvers puts it back to inherited.
- Nothing else is inherited (project-manager list, thresholds, classifications, tags, linked
  strategies, office staff stay per workspace).
- A top-level workspace behaves exactly as today.

SCOPE
1. Calendar: IWorkCalendarService.GetForWorkspaceAsync and TodayForWorkspaceAsync resolve
   own -> parent's -> default. EnsureWorkingDaysAsync, the project calendar route and
   ProjectTimeCompletion must all go through that one resolution. The calendar cache must be
   cleared when a parent link or the parent's calendar changes. A calendar used only through
   inheritance still counts as in use (cannot be deleted or deactivated; usage lists name the
   sub-workspaces as "inherited").
2. Approver chain: ProjectWorkflowService resolves the chain own -> parent's at submit time and
   on validate-submit. A request already in flight keeps the chain it started with. The
   refusals for an empty chain or an inactive first approver say which workspace's chain was
   used.
3. Responses: GET /api/workspaces/{id}/calendar and the approver list say source = own |
   inherited and, when inherited, name the division (only to callers who see it). No new
   column is expected: null calendar and an empty own chain already mean "inherit". If you
   find a column is needed, stop and ask.
4. Changing a parent's calendar may make saved dates of its sub-workspaces non-working days.
   Do what the existing rule does for a workspace's own calendar change (unchanged dates are
   never checked) and report the count the change would affect in the PUT's answer.

TESTS
Resolution order for both settings; override and back to inherited; cache cleared on each
trigger; a strategic project submitted in a sub-workspace walks the division's chain, then its
own once set; the three calendar routes agree for every persona; equivalence for databases
with no parent links (reuse the recorded calls).

DONE MEANS
Build and all tests green; status.md, BACKEND_OVERVIEW.md and CLAUDE.MD updated; a short
report: what changed, what you decided on your own, what is still open. Change no role grants.
Show me the commit message and wait for my yes; do not push.
```

---

## Prompt 4 — SW-4: the screens (frontend)

```text
WO-2026-16 SW-4 — Sub-workspaces on screen. Frontend only, no migration. SW-1 to SW-3 are
merged and deployed to the dev API.

Read CLAUDE.MD and FRONTEND_OVERVIEW.md first and follow them. Reply with your plan, a list of
components you will add or change, and questions; wait for my go.

RULES
- Every control follows a server flag plus the request's permission. No client copy of an
  access rule and no role check in the client.
- Where the caller does not see the division, never call a /workspaces/{parentId}/... route
  and never show its name: the API leaves it out.
- Both themes, 4.5:1 text contrast, keyboard reachable, showErrorHere for refusals shown on
  the page, the shared ConfirmDialogComponent for confirmations.
- Generate spec fixtures from the DTOs (shared/testing/api-fixtures-sw4.json).

SCOPE
1. Workspace list: sub-workspaces grouped under their division, collapsible, with the
   division's count of sub-workspaces. A sub-workspace whose division the caller cannot see is
   listed on its own, top-level.
2. Division page: a "Sub-workspaces" section (title, org unit, projects, open actions, each a
   link), and "Add sub-workspace" behind canAddSubWorkspace + Workspaces.Create. The create
   form reuses the workspace create form with the parent fixed and the org-unit list limited
   to the division's unit and the units under it.
3. Sub-workspace page: breadcrumb Division > Department, and a line "Part of <division>".
   An inherited reader sees a note "You see this workspace through <division>" and no write
   control (the flags already say so).
4. Workspace Settings of a sub-workspace:
   - "People from the division" read-only list under Admins and Members.
   - Working Calendar: "Inherited from <division>: <calendar>" with "Use a different
     calendar" and, once own, "Use the division's calendar".
   - Strategic Project Approvers: the inherited chain read-only with "Set this workspace's own
     approvers"; once own, "Use the division's approvers" (confirm dialog, names what will be
     removed).
5. Workspace Settings, Admin role only (canChangeParent): "Parent workspace" card to place
   under a division, move, or make top-level. The confirm dialog states who gains and who
   loses access, from the server's answer.
6. Private switch on the create and edit forms: disabled with the reason while the workspace
   is a parent or a sub-workspace, and the parent picker disabled while Private is on.
7. Excel export of the workspace list: a "Parent workspace" column.

TESTS
Specs for each component and flag; a harness in the style of p2b-ui.mjs with the SW-2 personas
against a mocked API that decides from the approved rights table.

DONE MEANS
Build, lint and specs green; status.md, FRONTEND_OVERVIEW.md and CLAUDE.MD updated; a report
with screenshots of both themes for each new screen.
```

---

## Prompt 5 — SW-5: dashboards, chatbot views, records

```text
WO-2026-16 SW-5 — Sub-workspaces: dashboards, chatbot views, test record and user notes.
SW-1 to SW-4 are merged.

Read CLAUDE.MD first and follow it. Reply with your plan and questions first; wait for my go.

DECIDED
- Choosing a division in a dashboard's workspace filter includes its sub-workspaces the viewer
  sees. It only narrows: it never shows a workspace, project or plan the viewer could not
  already see.
- A dashboard or widget linked to a division workspace covers its sub-workspaces the same way.
- The office scope (IOfficeScopeService, by org unit) is not changed.

SCOPE
1. Backend: where the chosen or linked workspace becomes a narrowing (DashboardScopeRules,
   WidgetDataService.NarrowingOf, WidgetScopeFilters.ApplyListScopeAsync, the strategy
   intersection in PlansInViewAsync), a division stands for itself plus its visible
   sub-workspaces. Figure = drill-down for every catalogue key: extend the DB-1 table test
   with a division row. Dashboards with no division chosen or linked answer byte for byte as
   before.
2. Frontend: the workspace select shows sub-workspaces indented under their division; the
   relation note says "Includes its sub-workspaces" when a division is chosen.
3. Chatbot views: add ParentWorkspaceId and ParentWorkspaceName where a workspace is named
   (CREATE OR ALTER in a new migration, private and deleted still hidden; ChatbotViewsTests
   updated). Verify on LocalDB; do not apply to ActionsCenter without my yes. Update
   Docs/Chatbot-Views.md.
4. Docs/WO-2026-16-Test-Record.md: every decision D1 to D8 as test cases per persona, with
   what was run and the result; the cases that need the real ActionsCenter marked "not yet
   run".
5. Docs/Sub-Workspaces-User-Guide.md: one page for a division admin (create a sub-workspace,
   who sees what, inherited calendar and approvers) and one paragraph for the system Admin
   (moving a workspace and its effect on access).

DONE MEANS
As SW-1, plus a closing note listing anything left for housekeeping in status.md section 21.
```

---

## Before you start

- The work-order number WO-2026-16 and the package codes SW-1 to SW-5 are proposals; change them if that number is taken.
- Each migration is verified on LocalDB only. Applying it to ActionsCenter stays your decision, package by package.
- SW-2 is the package that changes access. Its equivalence test (no parent links = no change for anyone) is the one to insist on before deploying.
