# KU Action Tracker - Backend Overview

> Last updated: 2026-12-29 (WO-2026-16 SW-2b — a workspace's own reads answer only people who have it in their workspace list (the Project Managers list keeps four of them), everyone else the 404 of a made-up id; only the Admin and PMO Head roles create a top-level workspace; `GET /api/projects/{id}/project-managers`, `GET /api/action-items/{id}/calendar` and `/assignable-users`; `inWorkspaceList: false` on project and action-item responses, `canCreateTopLevelWorkspace` on the workspace summary; the screens follow both; **the API and the web app go out together**; no migration. WO-2026-16 SW-2 — sub-workspaces, backend: access from a division to its sub-workspaces — a division admin is an admin of each sub-workspace, a division member reads it; `InheritedWorkspaceAccess` / `IAppDbContext.InheritedWorkspacesOf`, `accessVia` on workspace responses, `GET /api/workspaces/{id}/inherited-people`; people lists, assignee pools, office creators and notifications stay with the workspace's own people; no migration. WO-2026-16 SW-1 — sub-workspaces, backend: `Workspace.ParentWorkspaceId`, the pure `WorkspaceHierarchyRules`, `parentWorkspaceId` on POST, `PUT` / `DELETE /api/workspaces/{id}/parent` (Admin role only), `GET /{id}/sub-workspaces`; migration `Add_Workspace_Parent` **applied to ActionsCenter 2026-12-29 09:52 UTC (13:52 UTC+4)**. the web app's development address is https://localhost:4200 — the app registration's redirect addresses moved to HTTPS: `AppSettings.FrontendBaseUrl` defaults to `https://localhost:4200` (the links in e-mails and the add-in's `context`); on a development machine the git-ignored `appsettings.json` sets `App:FrontendBaseUrl` to it and lists it in `AllowedOrigins` instead of `http://localhost:4200`; the unit tests use the https address; no migration. RESET-1 — the owner's one-time clean-up of ActionsCenter before go-live, committed 2026-12-28 07:04:49 UTC (11:04 UTC+4): every workspace, project and action item with everything under them and their files, comments, e-mail links and notifications deleted for good (1,114 rows), the office pin cleared on 17 soft-deleted dashboards and their workspace links removed; users, roles, permissions, org units, calendars, strategy, dashboards, settings, e-mail logs, Hangfire, the chatbot views, the migration history, `ku_employee_info` and `CMT_ActionsInbox` unchanged; next codes ACT-001, PRJ-2026-001, MS-2026-001; scripts and results in `Docs/RESET-1` (not a migration, no code change). DEMO-1 — removed on 2026-12-28 at the owner's request: `ActionTracker.Tools.DemoData`, `DemoEnvironment` / `DemoEmailSender` and their calls in `Program.cs` (as before DEMO-1), the tests `Unit/Demo` and `Docs/Demo-Database.md` (git history 48a965c). WO-2026-14 MM-6 — deployment notes completed: "Switching it on in production" (the order, the settings, the outbound HTTPS rule with proxy and certificate, request limits for a 10 MB upload, the IIS application pool, what users see while the feature is off); documentation only, no code, no migration. WO-2026-14 MM-5 — `meetingCount` on `GET /api/projects/{id}` only (`IProjectService.GetByIdWithMeetingCountAsync`, through the meeting's query filter; every other field unchanged); no migration. WO-2026-14 MM-3 — the meeting review and convert API: `ProjectMeetingReviewController`, `IProjectMeetingReviewService`, `MeetingOwnerMatcher`, `MeetingReviewRules`, `ActionItemCreateRefusals` (shared with `ActionItemsController.Create`), `ExceptionMiddleware.StatusOf` / `ClientMessage` public; no migration. WO-2026-12 W-7 — roadmap scenario mode: `POST /api/dashboards/{id}/widgets/{widgetId}/scenario`, `RoadmapScenarioRules`, `PortfolioScenario`, `RoadmapGanttData.scenario`; `PortfolioData` and its rows records with reference equality; nothing saved; no migration. WO-2026-15 HK-2 — housekeeping: the shared `ConfirmDialogComponent` answers once per opening (also when pressed while it is still opening, and then closes) and gives focus back to its opener after Escape; CM-1's three SQL Server checks as LocalDB tests (`CommitteeInboxLocalDbTests`); MailKit 4.16.0 and Microsoft.Identity.Web / .MicrosoftGraph 3.16.0 (HK-2-03: the two moderate advisories; the sign-in libraries keep their versions); direct references lift Newtonsoft.Json to 13.0.4 (Hangfire's) and System.Security.Cryptography.Pkcs / .Xml to 9.0.21 (HK-2-04: no transitive advisory left; Hangfire's jobs read and run across the old and the new build); no migration. WO-2026-14 MM-2 — the meeting record and the import pipeline, backend: `ProjectMeetings` / `ProjectMeetingActions`, `/api/projects/{id}/meetings` (list, one, import 202, retry, remove), the extraction job on the Hangfire server (`IMeetingExtractionQueue`, `MeetingExtractionJob`), the sample's three parts embedded byte for byte (`committee-sample-2026-12`), document type `ProjectMeeting` (read-only through `/api/documents`); migration `Add_ProjectMeetings` applied to ActionsCenter 2026-12-10 17:58 UTC (21:58 UTC+4); the feature stays switched off. WO-2026-15 DB-3 — each user's own widget order: `PUT` / `DELETE /api/dashboards/{id}/my-layout`, entity / table `DashboardUserLayouts` (`DashboardUserLayout`), `DashboardUserLayoutRules`, `DashboardMyLayoutDto` (+ validator), `ownOrder` on `DashboardViewDto`, `IDashboardViewerService.SaveMyLayoutAsync` / `ResetMyLayoutAsync`; migration `Add_DashboardUserLayouts` applied to ActionsCenter 2026-12-10 15:36 UTC (19:36 UTC+4). WO-2026-14 MM-1 — the ConverterAPI connection: `DocumentAiConfigController` (`GET` / `PUT /api/document-ai-config`, `POST …/test`) and `DocumentAiStatusController` (`GET /api/document-ai/status`), entity / table `DocumentAiConfigs`, area DocumentAi (24), `IDocumentAiConfigService`, `IDocumentExtractionClient` / `ConverterApiClient`, `ConfiguredKeySecretProtector` and the config keys `SecretProtection:*`, a new section "Deployment notes — AI document parsing" (production needs `SecretProtection:Key` before this code is deployed); migration `Add_DocumentAiConfig` applied to ActionsCenter 2026-12-10 12:10 UTC (16:10 UTC+4). WO-2026-15 CM-1 — the committee inbox, backend: `CommitteeInboxController` (`/api/committee-inbox` list, count, places, convert, dismiss; `/api/action-items/{id}/committee-origin`), entity `CommitteeInboxRow` over the committees system's `dbo.CMT_ActionsInbox` (excluded from migrations; `ICommitteeInboxWriter` the only writes, `ICommitteeInboxSchemaState`), `ICreateTargetsService`'s opt-in `CreateTargetAssignee`; no migration. WO-2026-15 ST-2 (frontend) — `PUT /api/workspaces/{id}/strategy` and the workspace's `strategicPlanId` / `strategicPlanName` have no caller in the web app any more; to be dropped as a housekeeping item (status.md section 21), nothing removed. WO-2026-15 DB-2 — strategy widgets follow the dashboard's workspaces: a strategy widget's plans = the viewer's strategic scope ∩ the plans linked (ST-1) to the widget's workspaces when it is limited to some (replaces WO-2026-11 D-2's decision 3a), `noLinkedStrategy` on the strategy data, every strategy key `Follows`, `workspaceId` on the KPI drill level, `WorkspaceStrategyLinks.PlanIdsLinkedToAsync`; no migration. WO-2026-15 ST-1 — several strategic plans per workspace: entity / table `WorkspaceStrategicPlans` (`WorkspaceStrategicPlan`), `GET` / `PUT /api/workspaces/{id}/strategies`, rules `WorkspaceStrategyRules` (new link refused for an Archived plan, removal refused while a project uses its objectives, a set or changed objective must be of a linked plan that is not archived), `PUT …/strategy` and `strategicPlanId` kept for the current screens, `Workspaces.StrategicPlanId` no longer read or written; migration `Add_WorkspaceStrategicPlans` applied to ActionsCenter 2026-12-10 08:23 UTC (12:23 UTC+4). Earlier entries: git history)

## Tech Stack

- **Framework:** .NET 9 / ASP.NET Core
- **ORM:** Entity Framework Core (SQL Server)
- **Identity:** ASP.NET Core Identity
- **Authentication:** Dual JWT (Local HS256 + Azure AD OIDC)
- **Real-time:** SignalR
- **Validation:** FluentValidation
- **Logging:** Serilog (structured logging)
- **API Docs:** Swagger / Swashbuckle

---

## Architecture

Four-layer clean architecture:

```
ActionTracker.API/            -> Controllers, Middleware, Configuration, SignalR Hubs
ActionTracker.Application/    -> Business Logic, DTOs, Service Interfaces, Validators
ActionTracker.Infrastructure/ -> Data Access, EF Core, Auth, Authorization
ActionTracker.Domain/         -> Entities, Enums, Constants
```

---

## Authentication & Authorization

### Dual JWT Authentication

| Scheme | Description |
|--------|-------------|
| `LocalBearer` | HS256 symmetric key signing for local email/password users |
| `AzureAD` | OpenID Connect discovery against Microsoft Entra ID v2.0 |
| `MultiAuth` | Policy scheme that routes to LocalBearer or AzureAD based on `tid` claim presence |

### Authentication Flows
- **Local Login:** `POST /auth/login` -> validates credentials -> returns JWT access + refresh tokens
- **Azure AD Login:** `POST /auth/azure-login` -> validates MSAL token -> auto-provisions user if first login -> returns JWT tokens
- **Token Refresh:** `POST /auth/refresh-token` -> rotates refresh token -> returns new token pair
- **Logout:** `POST /auth/logout` -> revokes all refresh tokens for user

### Authorization Model

**Role-Based Access Control (RBAC)**
- Centralized in `ActionTracker.Domain.Constants.AppRoles` (single source of truth)
- Pre-seeded roles (11): **Admin**, **Workspace Admin**, **PMO Head**, **PMO Analyst**, **Project Sponsor**, **Project Manager**, **Project Coordinator**, **Team Member**, **Strategy Editor**, **Viewer**, **VP** (WO-2026-12 F-5)
- **VP** (WO-2026-12 F-5, AM-4) — a vice president. Default grants (eleven rows): View on Dashboard, Workspaces, Projects, Milestones, ActionItems, StrategicObjectives, KPIs, StrategicPlans, KpiActuals, ActionItems.Create and, since WO-2026-13 O-1, OutlookAddin.Use. Nothing that edits projects, no ManagementDashboard.View, no administration. The role grants no data by itself: a VP sees what their workspace memberships and project roles allow. Holding it (now) and being an admin or member of an office workspace makes someone an *office creator* for that workspace's office actions (below). In ActionsCenter the role and its ten grants were inserted 2026-12-08 10:32 UTC by the first start of the F-5 code; nobody holds it there
- Deprecated roles **Manager** and **User** are auto-deleted by `RoleSeeder` on every startup (idempotent)
- ASP.NET Identity roles with role claims in JWT
- `DefaultRolePermissionsSeeder` seeds a per-role permission matrix on startup, idempotent (skips rows that already exist). A (role, area, action) key counts as existing in any state — in effect, inactive or soft-deleted — so the seeder never duplicates a grant, never changes an existing row and never restores a grant removed through the role UI (which soft-deletes). Team Member gets View + Create + Edit on ActionItems (Create added in WO-2026-11 A-1b, when POST `/api/action-items` started requiring it; production already had it)
- **Strategy Editor** is granted View/Create/Edit/Delete on Strategic Objectives and KPIs, plus View on Dashboard / OrgChart / Notifications. Effective scope is enforced at the service layer via `IStrategicScopeService`

**Fine-Grained Permissions (RBAC + ABAC Hybrid)**
- Permissions defined as Area.Action pairs (e.g., `Projects.View`, `ActionItems.Delete`)
- **24 Areas:** Dashboard, Workspaces, Projects, Milestones, ActionItems, StrategicObjectives, KPIs, Reports, OrgChart, UserManagement, PermissionsManagement, Roles, EmailTemplates, Notifications, Risks, **StrategicPlans**, **KpiActuals**, **MailServerConfig**, **DataSync**, **Calendars** (View / Create / Edit / Delete — Admin: all, Workspace Admin: View), **ManagementDashboard** (View — granted to nobody by default), **DashboardManagement** (View / Create / Edit / Delete / Assign — Admin only; WO-2026-11 D-1), **OutlookAddin** (Use — area `1000001d`, action `Use` `20000009`; granted by the seeder to every role it gives ActionItems.Create: Admin, PMO Head, PMO Analyst, Project Manager, Project Coordinator, Team Member, VP; WO-2026-13 O-1), **DocumentAi** (View / Edit — area `1000001e`, mappings `30002401` / `30002403`; Admin only; WO-2026-14 MM-1)
- **7 Actions:** View, Create, Edit, Delete, Approve, Export, Assign
- Stored in `RolePermission` (role-level) and `UserPermissionOverride` (user-level) tables
- **Effective Permissions** = Role Permissions + User Overrides (denials take precedence)
- Checked at runtime via `PermissionRequirement` + `PermissionAuthorizationHandler`

**Authorization Policies**
| Policy | Requirement |
|--------|------------|
| `LocalOrAzureAD` | Authenticated via either scheme |
| `AdminOnly` | Admin role |
| `AdminOrManager` | Admin or Manager role |
| `{Area}.{Action}` | Dynamic policies auto-generated from PermissionPolicies constants |

**Org Unit Scoping**
- Users assigned to org unit via `ApplicationUser.OrgUnitId`
- Workspaces linked to org unit via `Workspace.OrgUnitId`
- `IOrgUnitScopeResolver` resolves visible org units (assigned unit + all descendants)
- Controllers filter queries by `VisibleOrgUnitIds`

**Strategic Scope Service (`IStrategicScopeService`)**
- Implementation: `Infrastructure.Services.StrategicScopeService`
- Adds a second, role-driven layer of scoping for **Strategic Objectives**, **KPIs**, **KPI Targets**, and **`KpiTarget` documents**
- `GetVisibleOrgUnitIdsAsync(userId)`:
  - **Admin** → returns `null` (unrestricted)
  - **Strategy Editor** → returns user's org-unit IDs from `IOrgUnitScopeResolver` (level-2 ancestor + descendants); empty list when user has no `OrgUnitId`
  - Any other role → returns `null` (unrestricted; existing permission policies decide)
- `EnsureCanWriteAsync(userId, orgUnitId)` throws `UnauthorizedAccessException` if `orgUnitId` is outside the user's visible set
- Wired into `StrategicObjectiveService`, `KpiService`, and `DocumentService` (the latter only for `KpiTarget` documents)
- **Strategy Editor role assignment** (`UserManagementService.UpdateRoleAsync`) is rejected unless the target user has an active org unit at level 2 or deeper

---

## API Controllers & Endpoints (45 Controllers)

### AuthController (`/api/auth`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/login` | Local email/password authentication |
| POST | `/azure-login` | Azure AD federated login (validates MSAL token, auto-provisions) |
| POST | `/refresh-token` | Refresh JWT pair with token rotation |
| POST | `/logout` | Revoke all refresh tokens for current user |

### ActionItemsController (`/api/action-items`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | Paginated action items (filtered, org-unit scoped). Dashboard drill-down filters: `openOnly`, `overdueOnly`, `isEscalated`, `dueBucket`, `ageBucket`, and since WO-2026-12 W-1 `officeAgeBucket` (open items 0-7 / 8-30 / 31-60 / 60+ days since creation — `ActionItemRules.OfficeAgeBucket` / `OfficeAgeBucketPredicate`, the ageing bars of `office.actions-by-department`) (definitions in `ActionItemRules`; an unknown bucket key is ignored). Tag filter `tagIds` (repeated; WO-2026-11 A-5): items with any of the tags, by id — needs `ActionItems.View` (403), 503 while the tag tables are missing; the same parameter works on `/my-actions`, `/created-by-me` and `/assigned-via-sub-items`. WO-2026-12 F-5: `source` (`ActionSource`, name or number; also on `/my-actions`) and `createdByOfficeOf=<workspaceId>` (office actions — see "Office actions" below). WO-2026-12 W-4: `actualEndFrom` / `actualEndTo` (actual end on or after / on or before these days, whole days — one week of `office.actions-closed-per-week`) and sort `due` (planned end, then id — stable paging) |
| GET | `/my-actions` | Items assigned to current user |
| GET | `/assigned-via-sub-items` | WO-2026-11 A-2. Items where the caller is assigned to a live sub-item but **not** to the item itself (My Actions → "Assigned through a sub-item"). User taken from the token; status / priority / search filters, paging and sorting apply; assignee / creator / include-deleted / scope fields of the filter are ignored. Each row adds `mySubItemCount`. Not part of `/my-stats`, `/my-actions` or any dashboard count. Requires `ActionItems.View` |
| GET | `/created-by-me` | Items created by current user |
| GET | `/my-stats` | Stats for user's assigned items (total, critical, in-progress, completed, overdue). Overdue = `ActionItemRules.OverduePredicate` (open and flagged Overdue or past the planned end by date) — the items the list shows with `isOverdue` (2026-12-06; was: stored status Overdue only) |
| GET | `/{id}` | Single action item by GUID |
| POST | `/` | Create action item (auto-generates ActionId ACT-001). Requires `ActionItems.Create` (WO-2026-11 A-1b). `isStandalone` in the body is ignored — the flag is true exactly when no `projectId` is given (see "Standalone flag" below). Refused with 400 when a created or changed date is not a working day in the workspace calendar (WO-2026-11 C-3, see "Working-day rule" below); the reason comes back as `ApiResponse.message` |
| PUT | `/{id}` | Update action item. Requires `ActionItems.Edit` (WO-2026-11 A-1b). `isStandalone` in the body is ignored — the flag changes only when the save changes `projectId` (see "Standalone flag" below). `startDate` / `dueDate` are the planned start / planned end. Refused with 400 when a created or changed date is not a working day in the workspace calendar (WO-2026-11 C-3, see "Working-day rule" below) — for a standalone item the check runs before the date edit is turned into a date-change request. Actual dates (WO-2026-11 A-1, see "Actual dates" below): `actualStartDate`, `clearActualStartDate`, `actualEndDate` — 400 with the reason as `ApiResponse.message` when one is refused (every `ArgumentException` is now returned that way). A Done item accepts a payload that carries only actual dates; anything else is 422 "Completed action items cannot be edited." |
| PATCH | `/{id}/status` | Update status (Done sets Progress=100%; records / clears actual dates — WO-2026-11 A-1). An open status asked for on an item past its planned end (by date) is stored as Overdue (`ActionItemRules.IsOverdue`); Deferred, Cancelled and Done are kept as asked (2026-12-06; was: any status but Done, compared by the minute). Requires `ActionItems.Edit` (A-1b) |
| DELETE | `/{id}` | Soft delete (requires ActionItems.Delete). Its live sub-items are soft-deleted with it and marked `DeletedWithParent` (WO-2026-11 A-2). WO-2026-11 P-2b (B3): a project item needs the manage right on its project and — WO-2026-11 P-4 — a project that is Draft, Active or On Hold (409 with the reason otherwise; before: Draft only); a standalone item its creator, an admin of its workspace or the Admin role — not its assignees (403 `StandaloneDeleteOnly`) |
| PATCH | `/{id}/restore` | Restore soft-deleted item (requires ActionItems.Edit). Restores exactly the sub-items deleted with it; a sub-item deleted on its own stays deleted (A-2). P-2b: the same right as the delete |
| POST | `/process-overdue` | Flags Overdue the items `ActionItemRules.OverduePredicate` counts as overdue and are not flagged yet: To Do / In Progress / In Review items whose planned end is before today (2026-12-06; was: everything not Done past its planned end by the minute, Deferred and Cancelled too). Nothing schedules it (`Roles = "Admin"` — a role check, not a permission policy) |

**Ownership rule (WO-2026-11 P-2b).** POST: a project item needs the manage right on the project; a standalone item the B2
create rule (an admin or member of the workspace, or the Admin / PMO Head / PMO Analyst role — 403 `CreateItemMembersOnly`). PUT,
PATCH status, sub-items, updates, files, date / status requests and escalate need the **work right**: the item's creator and
assignees, whoever manages its project; for a standalone item the creator, assignees, the workspace's admins and the Admin role
(403 `ItemWorkersOnly` / `StandaloneWorkersOnly`). A move out of a project needs the manage right on it, into a project the manage right
on that one, into another workspace the create rule there. Every response carries **`canWork`** (that rule), **`canDelete`** (on a live
item the delete would succeed, on a deleted one the restore — permission policies aside) and `viaProjectRole`; `GET /{id}` also
**`canGiveDirection`** (escalated and allowed — see `give-direction`; null elsewhere).

**Project rules (WO-2026-11 P-4).** An item of a project that is Pending Approval, Completed or Cancelled cannot be created, changed,
status-changed, deleted, restored, moved in or out or given a date-change request — 409 (`ProjectClosedForChangesException`) with
the reason, for every caller. Carve-outs (D1): a PUT that changes only the actual dates; on a Cancelled project an open item may be closed
(status Done / Cancelled / Deferred and its progress, nothing else — `ActionItemEditScope` compares the body with the stored item, so a
drawer sending every field counts only what changes) on PUT, PATCH status and the status-change request. A project item created
without a milestone, moved into a project without one or with its milestone cleared (`Guid.Empty`) goes into the project's **General**
milestone (`GeneralMilestone.PlaceAsync`: created on demand — "General", no phase, placed last, the project's dates moved inward to
working days; widened in Draft, frozen after Draft; a concurrent duplicate is retried onto the existing one). A named milestone must be
one of the project's own (400); a standalone item cannot have one (400); a move with a pending date / status request is 409; a
standalone item cannot be moved and re-dated in one save (400). Planned dates must lie inside the milestone's (400 naming both;
only created or changed dates are checked). Responses add **`canEdit`** (`canWork` and the project accepts the edit — open, or carve-out b)
and **`plannedDatesFrozen`**; `canDelete` on a project item also needs an open project.

**Planned dates on active projects (WO-2026-11 P-4b, AM-6).** A PUT that changes a project item's planned start / end (a change =
another calendar day) calls `IProjectAccessService.EnsureCanChangeItemPlannedDatesAsync` on the project the item will be in: Draft —
anyone who may edit the item (unchanged); **Active / On Hold — only the project's managers** (403 `PlannedDatesManagersOnly`: "raise a
date-change request"); Pending Approval / Completed / Cancelled — 409 with the reason. Then the P-4 / C-3 checks (nesting, working days,
General — which widens for a manager on Active / On Hold within the project, never for a worker). After the project's baseline every
change is recorded (`ScheduleChangeLog`, cause Direct, reason from the optional **`scheduleChangeReason`** ≤ 1,000 characters).
Moving an item to another project clears its baseline (D8). Responses add **`baselineStartDate`**, **`baselineDueDate`**,
**`addedAfterBaseline`** (a project item of a baselined project without a baseline), `plannedStartBaselineVarianceDays`,
`plannedEndBaselineVarianceDays`, `actualEndBaselineVarianceDays` (calendar days, + = later), and the per-caller flags
**`plannedDatesFrozen`** (a project item whose planned dates this caller cannot change directly — flag = guard) and
**`canRequestDateChange`** (the caller works on the item, it is not Done / Deferred / Cancelled, its project is open — standalone: always
open — and no date-change request is pending).

**Tags (WO-2026-11 A-5).** POST and PUT take `tags` (names; see "Tags" under `TagsController`): on PUT it replaces
the tags (`[]` clears them), and leaving it out keeps them — when the PUT moves the item to another workspace the
tags are carried over by name. A Done item refuses `tags` like every other field (422). 400 for a broken tag rule,
503 when tags are sent while the tag tables are missing (`[]` is then accepted as "nothing to change"). Every
action-item response carries `tags` (`[{ id, name }]`, sorted by name, only the item's own workspace; empty while
the tables are missing).

**Source (WO-2026-12 F-5).** Where an item came from. POST takes `source` (`ActionSource`: `manual` / `meeting` / `email` /
`projectMilestone`, name or number; missing = Manual), `sourceReference` (≤ 200 characters after trimming; blank = none — e.g.
"MoM 03-Nov") and `sourceDate` (the day of the meeting or e-mail; not after today in the workspace calendar's time zone). PUT takes the
same three — **missing keeps** each one — plus `clearSourceDate: true`; `sourceReference: ""` removes the reference; a date together
with `clearSourceDate` is 400; only a changed date is checked against today. 400 (`ActionSourceRuleException`, `IUserFacingException`)
with the reason: "Source reference must not exceed 200 characters.", "The source date cannot be after today (yyyy-MM-dd).", "Source
must be Manual, Meeting, Email or ProjectMilestone.", "Send either sourceDate or clearSourceDate, not both." (the update validator
gives the same messages). The source fields follow the item's rights like any field: a Done item refuses a change (422), a closed
project 409 (`ActionItemEditScope` counts a source change as a change; sending the stored values is not one). The source date is a
recorded fact — outside the planned-date freeze, the date-change requests and the working-day rule. Every response carries `source`
(camelCase name), `sourceCode` (number), `sourceLabel` ("Manual", "Meeting", "E-mail", "Project milestone"), and `sourceReference` /
`sourceDate` when set. Items created before F-5 read Manual. Rules: `ActionItemSourceRules` (`Features/ActionItems`) — client copy
`shared/utils/action-source.util.ts`, **change both together**. The Gantt's panel starts a new item in a named milestone as
ProjectMilestone (a client default; the server stores what it is sent).

**Office actions (WO-2026-12 F-5, AM-1 / AM-2).** `createdByOfficeOf=<workspaceId>` keeps the items that are office actions of that
office workspace: created by someone who **now** holds the VP role **or** is on the workspace's office staff list (WO-2026-12 F-6, `WorkspaceOfficeStaff` — owner decision of 2026-12-08, replacing AM-6's "items created by office staff do not count"), and is an admin or member of the office workspace, and either a
standalone item of a workspace in the office scope or a project item of a project in the scope. **Scope** = the office workspace and its
sub-workspaces (workspaces whose org unit lies in the subtree of the office workspace's org unit, the root included; a workspace without
an org unit is its own scope) and every project whose owner org unit lies in that subtree. Resolved once per request by
`IOfficeScopeService.ResolveAsync` (`Features/Dashboard/Services/OfficeScopeService.cs`); the test is `OfficeActionRules`
(`DashboardRules.cs`: function + predicate, `ProjectInScope` / `ProjectPredicate` for F-6). **It only narrows:** applied in
`FilterAsync` after every visibility rule, so it never returns an item the caller could not already list; an office workspace the
caller cannot see (or that does not exist) matches nothing. Losing the role or the membership counts from the next request. Items
created *for* a VP by office staff are not office actions (AM-6). The same parameter works on the widget drill-down routes
(`/api/dashboards/{id}/widgets/{widgetId}/items` and `/items/status-counts`, same `FilterAsync`).

Every action-item response (list, single, create, update) carries `subItemCount` and
`subItemDoneCount` (live sub-items, through the sub-item query filters; one grouped query per
page). They are display only: no count, stat or dashboard figure includes sub-items (A-2).

Every endpoint needs a signed-in user (controller-level `[Authorize]`). A user without the policy
named above gets 403. Since A-1b the create / edit / status writes carry a policy; the documents API checks
View / Edit per type since A-4 (see DocumentsController). The four `/{id}/comments` routes and
the `comments` array of the response were removed in WO-2026-11 A-3 — action items use Action Updates
(`ActionItemUpdatesController`, below).

### ActionItemFormController (`/api/action-items`, WO-2026-16 SW-2b)
What the form of an existing action item needs when its workspace is not in the caller's list. A sign-in; the item decides.

| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/{id}/calendar?from=&to=` | The item's workspace calendar, same shape as `GET /api/workspaces/{id}/calendar`. Whoever can open the item; reached only through a project role in a private workspace, `Projects.View` as well (403), as on the project's own route. 404 for a hidden item, as for an unknown id |
| GET | `/{id}/assignable-users` | Whoever may work on the item (`canWork`; 403 otherwise). A standalone item: the workspace's assignee pool. A project item: the answer of `GET /api/projects/{id}/assignable-users` for the caller; without `Projects.View` the workspace pool only (private workspace: 403) |

### WorkspacesController (`/api/workspaces`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | All active workspaces scoped via `IWorkspaceAccessResolver` (admin/member-driven, with Admin / PMO Head / PMO Analyst unrestricted) |
| GET | `/summary` | Aggregate stats scoped to the caller's visible workspaces. Optional `workspaceId` query narrows to a single workspace. `canCreateTopLevelWorkspace: true` for the Admin and PMO Head roles, left out otherwise (WO-2026-16 SW-2b; set by this route only — the portfolio widget uses the same figures without it) |
| GET | `/{id}` | Workspace details (includes `members`, `strategicPlans[]` — the linked plans as `GET /{id}/strategies` lists them — and, deprecated since WO-2026-15 ST-1 and read by no screen since ST-2, `strategicPlanId` / `strategicPlanName` = the first linked plan that is not archived) |
| GET | `/{id}/stats` | Workspace statistics (projects, action items, completion rates) |
| GET | `/by-admin/{adminUserId}` | The workspaces a person is a direct admin of, limited to the caller's own workspace list (SW-2b) |
| POST | `/` | Create workspace. Without a parent: the Admin and PMO Head roles only (403 otherwise, before anything else is checked — SW-2b). Optional `strategicPlanId` = its first linked plan, under the rules of any new link (ST-1: unknown, deleted or revision copy 404, Archived 409 — nothing is written). Optional `parentWorkspaceId` (WO-2026-16 SW-1) creates a sub-workspace — see "The parent link" below |
| PUT | `/{id}` | Update workspace. `strategicPlanId` is ignored since WO-2026-15 ST-1 (links change only through `PUT /{id}/strategies` or `/{id}/strategy`). A `parentWorkspaceId` is ignored (SW-1). For a workspace with a parent or sub-workspaces: made private 409, deactivated with active sub-workspaces 409, reactivated under an inactive parent 409, an org unit that breaks the link 400 |
| GET | `/{id}/sub-workspaces` | **WO-2026-16 SW-1.** `WorkspaceListDto[]` by title: the sub-workspaces that are in the caller's workspace list, inactive ones included (`Workspaces.View`). 404 for a workspace outside that list, as for an unknown id |
| GET | `/{id}/inherited-people` | **WO-2026-16 SW-2.** `InheritedPersonDto[]` (`userId`, `userName`, `email`, `orgUnitName`, `role` = `admin` / `member`): the active people who reach this workspace through its division, admins first, then by name; empty without a parent. Read-only — they are changed on the division; the division is not named. `Workspaces.View`; 404 for a workspace outside the caller's workspace list, as for an unknown id |
| PUT | `/{id}/parent` | **SW-1.** `{ parentWorkspaceId }` puts the workspace under a parent or moves it to another. The Admin role only (403 for the workspace's own admins), `Workspaces.Edit`. Answers the `GET /{id}` response; the parent it already has changes nothing. 400 no parent or itself, 404 a parent the caller does not see, 409 the state of either workspace |
| DELETE | `/{id}/parent` | **SW-1.** Makes the workspace top-level; 204, also when it has no parent. The Admin role only |
| GET | `/org-units` | Org units for dropdown |
| GET | `/active-users` | Active users for the workspace admin picker — returns `{Id, DisplayName, Email, OrgUnitName}` (searchable across name, email, and org unit) |
| GET | `/strategic-plans` | Strategic plans for the workspace strategy dropdown |
| GET | `/{id}/assignable-users` | Active users eligible to be picked as action-item assignees in this workspace — union of admins, members, and project managers. Used by every workspace-context form that selects users (action-item, project, milestone, risk). Returns `AssignableUserDto[]` (`{ userId, userName, email, orgUnitName, sources[] }`) where `sources` is any of `"Admin" | "Member" | "ProjectManager"`. Sorted server-side by `userName`. |
| GET | `/{id}/members` | Regular (non-admin) members of a workspace |
| POST | `/{id}/members` | Add a regular member to a workspace (gated by `Workspaces.Edit`) |
| DELETE | `/{id}/members/{userId}` | Remove a regular member from a workspace |
| POST | `/{id}/members/from-org-unit` | Bulk-add every active user assigned to the given org unit (body `{ orgUnitId }`) as workspace members. Already-existing members are silently skipped. Returns `{ added, skippedAlreadyMembers, totalUsersInOrgUnit }`. Permission: `Workspaces.Edit` |
| GET | `/{id}/project-managers` | Users eligible to be picked as Project Manager in this workspace (SW-2b: also read by people on this list who are not in the workspace) |
| POST | `/{id}/project-managers` | Add a user to the workspace's PM list (gated by `Workspaces.Edit`). Side effect: auto-grants the user the `Project Manager` role if they don't already have it |
| DELETE | `/{id}/project-managers/{userId}` | Remove a user from the workspace's PM list |
| GET | `/{id}/strategic-project-approvers` | Ordered approval chain for strategic projects in this workspace |
| POST | `/{id}/strategic-project-approvers` | Append a user to the chain (gated by `Workspaces.Edit`) |
| DELETE | `/{id}/strategic-project-approvers/{userId}` | Remove an approver; remaining entries re-densify their `Order` |
| PUT | `/{id}/strategic-project-approvers/reorder` | Replace the chain in the given UserId order (must list every existing approver) |
| PUT | `/{id}/strategy` | **Deprecated (WO-2026-15 ST-1); no caller in the web app since ST-2 — housekeeping (status.md section 21):** `{ strategicPlanId: Guid? }` replaces the workspace's linked plans with this one plan or none, under the rules of `PUT /{id}/strategies`; answers the `GET /{id}` response (gated by `Workspaces.Edit`) |
| GET | `/{id}/strategies` | **WO-2026-15 ST-1.** `WorkspaceStrategicPlanDto[]` in link order (earliest linked, then name): `strategicPlanId`, `name`, `orgUnitId`, `orgUnitName`, `startYear`, `endYear`, `status` (C# name), `isArchived` (Q14: status Archived), `linkedAt`, `projectCount` (live projects of the workspace using one of its objectives). A link to a deleted plan is not listed. `Workspaces.View`; 404 for a workspace the caller cannot see at workspace level |
| PUT | `/{id}/strategies` | **WO-2026-15 ST-1.** `{ strategicPlanIds: Guid[] }` (required; `[]` removes every link) — the shown links become exactly this list, in one save. New links: unknown, deleted or revision copy 404; Archived 409 (Draft, Pending Approval, Approved accepted — Q13); a plan already linked is kept whatever its status. Removing a plan a live project of the workspace uses is 409 naming how many projects; a link to a deleted plan is never removed. A refusal changes nothing. Answers the GET's list. `Workspaces.Edit` + `[WorkspaceSettingsAccess]` |
| GET | `/calendars` | Active work calendars for the Workspace Settings "Working Calendar" dropdown — `{ id, name, description, timeZoneId, isDefault, days[7] }`, default first then by name (requires `Workspaces.View`; WO-2026-11 C-3) |
| GET | `/{id}/calendar?from=&to=` | The calendar that applies to the workspace (its own, or the default) for date forms: `{ workspaceId, workCalendarId (own setting, null = default), calendarId, calendarName, timeZoneId, isDefault, isInherited, from, to, days[7], exceptions overlapping from..to }`. Default window one year back to three years ahead; `to < from` or more than 3660 days = 400. No permission needed, but the workspace must be in the caller's workspace list, or the caller on its Project Managers list; 404 otherwise (C-3; SW-2b) |
| PUT | `/{id}/calendar` | Point the workspace at a calendar or back at the default — body `{ workCalendarId: Guid? }` (null = default). 404 when the caller cannot see the workspace (private filter + `IWorkspaceAccessResolver`); 400 for an unknown, deleted or inactive calendar. Returns the same shape as the GET. Dates saved afterwards follow the new calendar; existing records are not re-checked (requires `Workspaces.Edit`; C-3) |
| DELETE | `/{id}` | Soft delete (sets IsActive=false). 409 while it has active sub-workspaces, naming how many (SW-1) |
| PATCH | `/{id}/restore` | Restore deleted workspace. 409 for a sub-workspace whose parent is inactive (SW-1) |

**Who reads a workspace (WO-2026-16 SW-2b).** `[WorkspaceLevelAccess]` closes every GET that takes a workspace id: it answers only people who
have the workspace in their workspace list (`WorkspaceListAccess`, the same rule as `IWorkspaceAccessResolver` plus the private one).
Everyone else gets 404 `Workspace <id> not found.`, byte for byte the answer for an id that does not exist; on writes an unknown id gets the
same 404, before the body is looked at. **An exception is declared on the route:** `[ProjectManagersListMayRead]` lets people on the
workspace's Project Managers list read `/project-managers`, `/calendar`, `/project-classifications` and `strategic-objectives-for-workspace` of a
workspace that is not private. `WorkspaceReadAccessIntegrationTests` finds every route by reflection and fails for an undeclared one.
Somebody who works on a project or an action item without the workspace in their list reads what the forms need through the record:
`GET /api/projects/{id}/project-managers`, `/calendar`, `/assignable-users`, and `GET /api/action-items/{id}/calendar`, `/assignable-users`.
Project and action-item responses carry `inWorkspaceList: false` for them (left out for everyone else) — **a screen opens or asks a
workspace only when it is not false**.

**Workspace-level rule (WO-2026-11 P-2).** The controller carries `[WorkspaceLevelAccess("id")]` (the tag and classification controllers
and `strategic-objectives-for-workspace` carry it with `workspaceId`): a route that takes the id of a private workspace answers 404 to
anyone who is not one of its admins or members — also to project people of one of its projects, and also on `/members`,
`/project-managers`, `/strategic-project-approvers` and `/assignable-users`, which before P-2 answered anyone (decision D12). An unknown
workspace is answered the same way (SW-2b). The filter runs before model validation. `GET /`, `/summary` and `/by-admin` apply
`WhereWorkspaceLevelVisibleTo`, so a privileged user with a project role in a private workspace does not get that workspace listed or
counted. `WorkspaceRouteAccessTests` finds every route with a workspace id by reflection and fails when one answers anything but 404 to
a project-only person.

**The parent link (WO-2026-16 SW-1).** A division workspace can hold department sub-workspaces (`Workspace.ParentWorkspaceId`). The
people of the division reach its sub-workspaces through it (SW-2, next section). Rules: `WorkspaceHierarchyRules` (`Features/Workspaces`, pure).

| Rule | Refused with |
|------|--------------|
| Two levels: a sub-workspace is never a parent; a workspace with sub-workspaces (also inactive ones) gets no parent | 409 |
| A parent is active, not private and has an org unit that exists | 409 |
| The new sub-workspace is not private and its org unit is the parent's or lies under it | 400 (an existing workspace being placed: 409) |
| A workspace with a link cannot be made private | 409 |
| A linked workspace's org unit changed to none, or to one that breaks the link | 400 |
| A parent with active sub-workspaces deleted or deactivated | 409, naming how many |
| A sub-workspace reactivated while its parent is inactive (restore or PUT) | 409 |
| A parent outside the caller's workspace list | 404, the text of an id that does not exist |

Who: creating under a division = whoever may change the division's settings (`EnsureCanAddSubWorkspaceAsync`) with `Workspaces.Create`;
the parent of an existing workspace = the Admin role (`EnsureCanChangeParentAsync`). Every workspace response (lists, detail, POST, PUT)
carries `parentWorkspaceId` / `parentWorkspaceTitle` (left out when there is none or the caller does not see it), `subWorkspaceCount` (active
ones the caller sees; 0 for someone who opens the division by id without having it in their workspace list — SW-2), `orgUnitOutsideParent` (moving or deleting org units is never blocked and leaves the link; this flag says so and
refuses nothing), `canAddSubWorkspace` and `canChangeParent` (`GetWorkspaceParentRightsAsync` — flag = guard; the permission is needed on
top). Writes that touch the rules run in one transaction under `IWorkspaceHierarchyWriteLock` (`sp_getapplock`,
`ActionTracker.WorkspaceHierarchy`), so two at once cannot make a third level.
**Not the executive dashboards' sub-workspaces:** those are worked out from the org-unit tree (`IOfficeScopeService`: every workspace whose org unit lies under the office's), whether or not a parent is set; they do not read this link, and the link does not change them.

#### Who counts as admin or member of a workspace

**WO-2026-16 SW-2.** An admin of a division workspace is an admin of each of its sub-workspaces, with exactly the rights of a direct admin;
a member of the division **reads** each sub-workspace and writes nothing there. Downward only: a department's people get nothing in the
division or in another department. Nothing passes a link with a private side. Inactive sub-workspaces are inherited like active ones.
Role permissions are needed on top, as for everyone.

One rule, one place: `InheritedWorkspaceAccess` (`Features/Workspaces`), read in request code through
**`IAppDbContext.InheritedWorkspacesOf(userId)`** → `AdminOf` / `MemberOf` (an id is in one of them at most). One query per request for the
request user, read again after a save that touches a workspace, an admin or a member; so a removal or a move counts from the next request.

Every place that asks "is this person an admin or member of the workspace?" is one of three:

- **A — rights of an admin:** a direct admin or an admin of the division.
- **B — reading:** a direct admin or member, or one of the division.
- **C — direct only:** the workspace's own rows. It is a list of people, not a right: nobody gets onto it through the division.

| Place | Kind |
|-------|------|
| `WorkspaceAccessResolver.GetVisibleWorkspaceIdsAsync` and everything scoped by it: workspace list and summary, project list, action-item list, `sub-workspaces` and the parent-link fields, `inherited-people`, tags, classifications, health thresholds and office staff (reads), the calendar setting and a calendar's usage, project dependencies, every dashboard, widget, drill-down and preview, the portfolio source, the snapshot reader and probe, which offices a viewer may choose (`OfficeScopeService`) | B |
| `[WorkspaceSettingsAccess]` | A to pass; B decides between 403 and 404 |
| `ProjectAccessService.IsWorkspaceAdminAsync` / `WorkspaceAdminSetAsync` and every guard and flag built on them: managing projects, working on, deleting and directing items, settings (`EnsureCanManageWorkspaceAsync`, `GetManageableWorkspaceIdsAsync`), creating a sub-workspace | A |
| Creating projects and standalone items (`DecideCreateManyAsync`), the places of the Outlook add-in | A for admins; C for members and the Project Managers list |
| Changing the parent of an existing workspace | Neither: the Admin role only |
| Assignee pool (`GetAssignableUsersAsync`) and what uses it: a project's assignable users, sub-item assignees, meeting owners, the add-in's and the committee inbox's assignees (the inbox offers a place only to someone in its pool, so an inherited admin converts there only when they are also in it) | C |
| The admins on the workspace responses (`admins`, `adminUserNames`), `/{id}/members`, adding and removing members, replacing admins on `PUT /{id}`, `GET /by-admin/{userId}`, the Project Managers list, the strategic approver chain | C |
| Decision owner candidates (`DecisionPeople.OwnerCandidatesAsync`), office creators and office staff (`OfficeScopeService`, `WorkspaceOfficeSettingsService`), which workspaces belong to an office (the org-unit tree) | C |
| Notification recipients: `StatusUpdateRecipients.StillSeeProjectAsync`, `ActionItemWorkflowService.SendProjectRequestNotificationsAsync` | C |
| The private-workspace rule: every `AppDbContext` query filter, `WhereWorkspaceVisibleTo`, `WhereWorkspaceLevelVisibleTo`, `[WorkspaceLevelAccess]`, the project-role rule of P-2 | C (a private workspace has no link) |
| Reports, `/management`, escalation | No membership check |

`accessVia` on every workspace response: `direct` (a row of their own, whatever else they inherit), `parent` (only through the division), left
out for someone who is neither, such as an Admin. It explains; what a person may do is in the flags: for an inherited member
`canManageSettings`, `canCreateProjects` and `canCreateActionItems` are false (someone who is also on the workspace's own Project Managers
list may create projects there, as before); a direct member who is an admin of the division has an admin's flags.

**A new write path** asks `IProjectAccessService`; it never reads `WorkspaceAdmins` / `WorkspaceMembers` itself for a right. **A new list of
people, pool or notification** reads the direct rows and never `InheritedWorkspacesOf`. Add a new place to the table, and a new write route
to `SubWorkspaceAccessIntegrationTests` (it finds the routes by reflection and fails for one it does not know).

**Settings writes (WO-2026-11 P-2b).** Every write route that takes a workspace id — `PUT` / `DELETE /{id}`, `PATCH /{id}/restore`, the
three member routes, `PUT /{id}/strategy`, `PUT /{id}/strategies` (ST-1), `PUT` / `DELETE /{id}/parent` (SW-1; then the Admin role only), `PUT /{id}/calendar`, the two Project Managers routes, the three approver routes, and the four
classification writes (`WorkspaceProjectClassificationsController`) — carries `[WorkspaceSettingsAccess]`
(`API/Filters/WorkspaceSettingsAccessAttribute.cs`, runs after `[WorkspaceLevelAccess]`, before model validation): only **that
workspace's admins and the Admin role** (`IProjectAccessService.EnsureCanManageWorkspaceAsync`), on top of the `Workspaces.Edit` /
`Workspaces.Delete` policy. A caller who sees the workspace through `IWorkspaceAccessResolver` (Admin / PMO roles, its admins and members)
gets **403** with `message` = "Only this workspace's admins or an Admin can change its settings."; anyone else **404** (as the workspace
pages answer them). `WorkspaceSettingsAccessTests` finds every such route by reflection and fails when one lacks the attribute or answers
otherwise. `GET /`, `/by-admin/{id}` and `GET /{id}` carry **`canManageSettings`** (the same rule; the permission is needed on top);
`GET /{id}` also **`canCreateProjects`** / **`canCreateActionItems`** (P-2b step 2: the B2 create rule —
`IProjectAccessService.CanCreateInWorkspaceAsync` — for the workspace page's New Project / New Action).
`POST /{id}/project-managers` and `/strategic-project-approvers` (P-2b fix 5): `userId` required (`AddWorkspaceProjectManagerValidator` /
`AddWorkspaceStrategicProjectApproverValidator`, 400) and must be an existing active user (400 "The selected user does not exist or is
inactive."); an empty `userName` is filled from the user.

### ProjectsController (`/api/projects`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | Paginated, filtered projects (org-unit scoped). **`Projects.View`** (WO-2026-11 P-2, D11). P-2: also the projects where the caller is lead PM, sponsor or a project member (`RoleProjectIds` from the resolver); `mine=true` = only those (My Projects). Optional `strategicObjectiveIds` query param (repeated) returns only projects linked to one of those objectives — used by the strategy page's in-page Strategic Projects section. WO-2026-11 P-1: `internalClassificationId` (by id) and `unclassified=true` (projects without one) |

### StrategicObjectivesController (`/api/strategicobjectives`) — by-plan addition
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/by-plan/{planId}` | Returns all non-deleted strategic objectives that belong to the specified `StrategicPlan`. Used by the strategy page to scope objectives strictly to the currently-viewed plan; refuses to return data when the plan's owning org unit is outside the caller's role-based scope. |
| POST | `/` | Create objective. The DTO now accepts an optional `StrategicPlanId`: when supplied, the service validates the plan exists, isn't archived, isn't locked, and the request's `OrgUnitId` is inside the plan's subtree (via `IOrgUnitScopeResolver.GetDescendantOrgUnitIdsAsync`) — then attaches the objective to that plan directly. Lets the Strategy page create objectives in sub-units that don't have their own plan while keeping them linked to the parent plan. When `StrategicPlanId` is omitted (admin / legacy flow) the service falls back to auto-linking the new row to the org unit's newest non-archived plan, or `null` if none exists. |
| GET | `/{id}` | Single project. **`Projects.View`** (P-2). WO-2026-14 MM-5: also `meetingCount` — the project's live meetings the caller sees, counted through the `ProjectMeeting` query filter (`IProjectService.GetByIdWithMeetingCountAsync`); only on this route (lists, POST and PUT leave it out), every other field unchanged |
| POST | `/` | Create project (status=Draft). **`Projects.Create`** (P-2). The workspace must be one the caller sees at workspace level (404 otherwise, D12). P-2: `additionalManagerUserIds`, `viewerUserIds`, `teamMemberUserIds`; sponsors any active user. Planned start / end: Refused with 400 when a created or changed date is not a working day in the workspace calendar (WO-2026-11 C-3, see "Working-day rule" below). Optional `internalClassificationId` (WO-2026-11 P-1): an active, live classification of the project's workspace, else 400 |
| PUT | `/{id}` | Update project. **`Projects.Edit`** (P-2) and the manage right (403 for a sponsor, viewer or team member reaching it only through their role). P-2: the three people lists (missing keeps), sponsors as before (full list); a project-only PM cannot change the lead (403, checked before the PM-list rule). Changed planned start / end: Refused with 400 when a created or changed date is not a working day in the workspace calendar (WO-2026-11 C-3, see "Working-day rule" below); the actual start date is not checked. WO-2026-11 P-1: `internalClassificationId` sets the internal classification (the one the project already has is accepted even when inactive), `clearInternalClassification: true` removes it, leaving both out keeps it; both at once 400. Accepted in every status this update accepts — a label outside the date freeze and the approval workflows. **Actual end (2026-12-08):** `actualEndDate` — missing keeps the stored value; only on a project that is or becomes Completed in this save; not after today (the workspace calendar's time zone), not before the actual start; a move into Completed without it records today (`ProjectActualDates`, 400 `ProjectRuleViolationException` with the reason; see the Project entity) |
| GET | `/{id}/stats` | Project statistics (milestones, action items, rates). **`Projects.View`** (P-2). WO-2026-15 PC-1 step 2: `progress` = "Actions done" (`ProjectRules.Progress`, the dashboards' figure); `completionRate` (share of items Done) kept |
| GET | `/{id}/schedule-changes` | WO-2026-11 P-4b (AM-6 rule 6). **`Projects.View`**; 404 for a hidden project (read through the query filters — a private project's list follows the project's visibility). `ProjectScheduleChangesDto`: `hasBaseline`, the project's baseline dates and `changes` newest first (`ProjectScheduleChangeDto`: record type / id / code / name, `recordAvailable` — the record is still live and visible —, old / new start and end, `startShiftDays` / `endShiftDays`, `changedByUserId` / `changedByName`, `changedAt`, `cause` Direct / ApprovedRequest / FollowsProject / WidenedForItem / FollowsMilestone (WO-2026-11 P-3), `reason`, `workflowRequestId`) |
| GET | `/{id}/date-conflicts` | WO-2026-11 P-4 (rule 6). **`Projects.View`**; 404 for a hidden project. Read-only report (`ProjectDateConflictsDto`): the project's planned dates, `plannedDatesFrozen` (per caller since P-4b), `milestonesOutsideProject` (`startsBeforeProject` / `endsAfterProject`), `itemsOutsideMilestone` (the milestone's dates and which side: `startBeforeMilestone` / `startAfterMilestone` / `endBeforeMilestone` / `endAfterMilestone`), `itemsWithoutMilestone` (live project items with none), `conflictCount` (the first two lists). Changes nothing — legacy conflicts are only reported |
| GET | `/org-unit-options` | **WO-2026-12 F-6.** **`Projects.View`**. The project forms' "Owning org unit" list: every live org unit in tree order (`OrgUnitDropdownItemDto`: `id`, `name`, `code`, `level`) — the same list as `GET /api/workspaces/org-units`, which needs `Workspaces.View` (project managers hold `Projects.View`) |
| GET | `/strategic-objectives-for-workspace/{workspaceId}` | Objectives for workspace — since WO-2026-15 ST-1 those of every linked plan that is not archived, grouped by plan in link order, each with `strategicPlanId` / `strategicPlanName`. **`Projects.View`** (P-2); workspace-level (`[WorkspaceLevelAccess]`, 404 for project-only people) |
| DELETE | `/{id}` | Soft delete (cascades to milestones/items, and to the items' sub-items — WO-2026-11 A-2; to its dependencies — F-4; to its risks — WO-2026-12 AM-9) |
| PATCH | `/{id}/restore` | Restore project (its items' sub-items deleted with them come back too — A-2; the dependencies and risks deleted with it — F-4 / AM-9) |

`DELETE /{id}` (`Projects.Delete`) and `PATCH /{id}/restore` (`Projects.Edit`) also need the manage right (WO-2026-11 P-2;
since P-2b the restore checks it too — before, any `Projects.Edit` holder could restore any visible project); a deleted project grants
no project role, so only workspace-level callers can restore it. **Restore brings back only what was deleted with the project**
(P-2b fix 10): `DeleteAsync` marks the project, its milestones and items in one save and `AppDbContext.SaveChangesAsync` stamps every
modified row of a save with the same `UpdatedAt`, so restore picks the milestones / items whose `UpdatedAt` equals the project's; one
deleted on its own earlier stays deleted. No migration.

**Ownership rule (WO-2026-11 P-2b).** `POST /` needs the B2 create rule (`EnsureCanCreateInWorkspaceAsync(ws, project: true)`: an admin
or member of the workspace, someone on its Project Managers list, or the Admin / PMO Head / PMO Analyst role — 403
`CreateProjectMembersOnly`; a workspace not seen at workspace level stays 404). `PUT /{id}`, `DELETE`, restore, people, milestones,
risks, project / milestone / risk files and comments, and adding / deleting / moving the project's items need **the manage right**:
its lead and additional PMs, the admins of its workspace, the Admin and PMO Head roles (through a project role only: its PMs — P-2).
**Status on `PUT /{id}`** (fix 1, `Features/Projects/ProjectStatusRules.cs`; the UI offers the response's `allowedStatuses` —
there is no client copy): allowed = unchanged, Draft → Cancelled, Active ↔ On Hold, Active / On Hold → Completed / Cancelled; refused
(400 with the reason) = Draft → Active / On Hold / Completed ("use Submit for Approval"), anything → Pending Approval, Pending Approval →
anything, Active / On Hold → Draft, Completed / Cancelled → anything. Entering Completed needs every action item Done or Cancelled; since WO-2026-11 P-4
there is no phase or "every milestone has an item" check on entering Active / Completed any more.
Project responses add **`canSubmit`** (a PM of the project, or the Admin role where the project is seen at workspace level — B5; readiness
is `validate-submit`'s job) and **`allowedStatuses`** (the targets a plain edit may set, the current status included); `canManage`
follows the P-2b rule. The project e-mails (`Project.Created` / `StatusChanged` / `Completed`, `ProjectService.BuildProjectPlaceholders`)
HTML-encode every value (fix 7).

**Owning org unit (WO-2026-12 F-6, AM-1).** `ownerOrgUnitId` on POST and PUT: a live org unit (400 "The owning org unit does not exist or has been deleted." otherwise; an empty GUID = none). **PUT: missing or null keeps the stored one** (before F-6 a PUT without it cleared it — no screen sent it), `clearOwnerOrgUnit: true` removes it (both together 400); the one the project already has is kept even when its org unit was deleted since. A label like the classification — outside the planned-date freeze, the approvals and the schedule-change history. It places the project in an office's scope and department (`OfficeActionRules.ProjectInScope`, `PortfolioRules.DepartmentOf`).

**Status-update state (WO-2026-12 F-2).** Every project response (list, My Projects, by id, the POST / PUT answers) also carries
`lastStatusUpdateAt` (the latest submitted status update, null = none), `daysSinceStatusUpdate` (whole UTC calendar days since it; null
with none), **`isStale`** (`StatusUpdateRules.IsStale`, below) and `canRequestStatusUpdate` (`ProjectAccess.CanRequestStatusUpdate`) —
filled by one grouped query per page (`ProjectService.FillStatusUpdateStateAsync`). Drafts never count.

**Project people (WO-2026-11 P-2).** Every project response also carries `myRoles` (the caller's roles: `leadProjectManager`,
`projectManager`, `sponsor`, `viewer`, `teamMember`), `canManage` (may change the project, its people, milestones and risks) and
`canOpenWorkspace` (false = the caller reaches it only through a project role — the workspace's own pages are 404 for them).

**Project rules (WO-2026-11 P-4).** Every project response also carries **`canManageItems`** (`canManage` on a project that is Draft,
Active or On Hold — `ProjectAccess.CanManageItems`), **`itemsLockedReason`** (for a manager of a closed project: the reason the
server gives on a write, from `ProjectContentRules`) and **`plannedDatesFrozen`** (since P-4b per caller: `!ProjectAccess.CanChangePlannedDates`
— false in Draft for managers and on Active / On Hold for managers, true for everyone else and on every closed project).
`PUT /{id}` with changed planned dates: the General milestone follows in Draft (D5 — a bound that equalled the project's moves with it,
as far as its items allow), then 400 (`PlannedDatesOutsideException`) when a milestone that lay inside the old dates — or an item of General —
would lie outside the new ones, naming them (up to 10, then "and N more"). Milestones already outside are not refused (the report lists them).

**Baseline and schedule changes (WO-2026-11 P-4b, AM-6).** The baseline is taken by `ProjectBaseline.CaptureAsync` on the final
approval of a strategic project and on submit of an operational one (`ProjectWorkflowService`): the project's
`BaselinePlannedStartDate` / `BaselinePlannedEndDate` + `IsBaselined`, its live milestones' and items' baseline dates (through
`IgnoreQueryFilters`, so rows the approver cannot see are included); a project that has a baseline is never captured again and no edit
writes one. `PUT /{id}` changing a planned date on Active / On Hold needs the manage right (it already does) and on Pending Approval /
Completed / Cancelled is 409 (`ProjectContentRules.PlannedDatesClosedReason`). After the baseline, **`scheduleChangeReason`** (≤ 1,000) is
optional, **required when the planned end moves later than it was** (400, D3); the change is recorded (cause Direct) and so is General
following the project's dates (cause FollowsProject, D7 — in Draft as before, now also on Active / On Hold). A new planned end is
notified after the save (`IWorkflowNotificationHelper.NotifyProjectPlannedEndChangedAsync`, D4: lead PM, additional PMs, sponsors — never
the actor, inactive users skipped; in-app type Project / `PlannedEndChanged`, e-mail `Project.PlannedEndChanged`, HTML-encoded). No
re-approval. Project responses add `baselinePlannedStartDate`, `baselinePlannedEndDate`, `hasBaseline`,
`plannedStartBaselineVarianceDays`, `plannedEndBaselineVarianceDays`.

Every project response (list, single, create, update) carries `internalClassificationId`, `internalClassificationName`
and `internalClassificationIsActive` (WO-2026-11 P-1) — only for a live classification of the project's own workspace,
read through the classification's query filter, so a private workspace's names never reach a non-member. `ProjectType`
(Operational / Strategic) is unchanged; the UI labels it "Classification (global)".

### WorkspaceProjectClassificationsController (`/api/workspaces/{workspaceId}/project-classifications`) — WO-2026-11 P-1
Internal project classifications of a workspace. A project's classification is saved with the project (above).

| Method | Endpoint | Policy | Description |
|--------|----------|--------|-------------|
| GET | `/` | signed in, then `Projects.View` **or** `Workspaces.View` (evaluated in the controller; 403 with a message otherwise) | Live classifications by sort order, active and inactive: `{ id, workspaceId, name, sortOrder, isActive, projectCount, deletedProjectCount, canDelete }` |
| POST | `/` | `Workspaces.Edit` | `{ name }` — added at the end, active. 201 |
| PUT | `/reorder` | `Workspaces.Edit` | `{ classificationIds }` — every live classification exactly once (400 otherwise) |
| PUT | `/{classificationId}` | `Workspaces.Edit` | `{ name, isActive }` — rename and / or (de)activate |
| DELETE | `/{classificationId}` | `Workspaces.Edit` | Soft delete. 204 |

**Status codes:** 404 when the workspace is hidden — reads: private-workspace filter, then `IWorkspaceAccessResolver` **or**
the caller is on the workspace's Project Managers list (decision 2: project managers who are not members classify
their own projects); writes: private-workspace filter, then `IWorkspaceAccessResolver` — and for a classification that is
not a live one of that workspace; 400 for a broken name rule (FluentValidation and the service) or a bad reorder list;
409 for a name the workspace already has (any case) and for a delete while any project — soft-deleted ones included
(decision 3) — uses the classification (the message gives the number). No new permission area.

**Rules** (`ProjectClassificationService`, names in `ProjectClassificationRules`; client copy
`project-classification-rules.util.ts` — change both together): trimmed, runs of white space → one space, 1–100
characters, no control characters, unique per workspace among live rows without regard to case (`NormalizedName`,
filtered unique index — a clash between two requests at once also becomes the 409). A deactivated classification stays on
its projects and is accepted again when a save repeats it, but cannot be newly chosen. Usage counts read projects without
query filters on purpose (only numbers leave the service).

### WorkspaceOfficeSettingsController (`/api/workspaces/{workspaceId}`) — WO-2026-12 F-6
Two office settings of a workspace, both for the Workspace Settings page (UI in F-6 step 2). `[WorkspaceLevelAccess]` on the controller; the writes carry `[WorkspaceSettingsAccess]` — this workspace's admins and the Admin role (403 with the reason for others who see the workspace, 404 for those who do not). Service `IWorkspaceOfficeSettingsService` (`Features/WorkspaceOffice`).

| Method | Endpoint | Policy | Description |
|--------|----------|--------|-------------|
| GET | `/health-thresholds` | `Workspaces.View` | `WorkspaceHealthThresholdsDto`: `amberFromWorkingDays` / `redAboveWorkingDays` (the workspace's own; null = system defaults), `usesSystemDefaults`, `systemAmberFromWorkingDays` / `systemRedAboveWorkingDays`, `effectiveAmberFromWorkingDays` / `effectiveRedAboveWorkingDays` (what its projects are coloured by), `minWorkingDays` 0 / `maxWorkingDays` 365 |
| PUT | `/health-thresholds` | `Workspaces.Edit` + settings access | `{ amberFromWorkingDays, redAboveWorkingDays }` — both (each 0–365 working days, amber below red) or neither (= use the system defaults); 400 with the reason (`PortfolioRules.ThresholdProblem`) |
| GET | `/office-staff` | `Workspaces.View` | `WorkspaceOfficeStaffDto[]` by name: `userId`, `fullName`, `email`, `isActive`, `isAdminOrMember`, `counts` (= still an admin or member — their items count now), `addedAt`, `addedByName` |
| POST | `/office-staff` | `Workspaces.Edit` + settings access | `{ userId }` — an active admin or member of the workspace (400 otherwise), 404 unknown user, 409 already listed. 201 with the row. Notifies nobody |
| DELETE | `/office-staff/{userId}` | `Workspaces.Edit` + settings access | Removes the row (hard delete). 404 when not listed. 204 |

**Thresholds (AM-3):** a project's RAG uses **its own workspace's** pair, on every dashboard, else the system pair (`Portfolio:AmberFromWorkingDays` / `RedAboveWorkingDays`). **Office staff** (owner decision of 2026-12-08): office creators = holders of the VP role **and** the listed office staff, each only while an admin or member of the office workspace, read at each request (`OfficeScopeService`) — so `createdByOfficeOf` and the portfolio's office actions count items created by office staff. No permission area of its own.

### ProjectPeopleController (`/api/projects`) — WO-2026-11 P-2
People of a project: lead PM (`Projects.ProjectManagerUserId`), additional project managers, viewers and team members
(`ProjectMembers`), sponsors (`ProjectSponsors`). A hidden project is 404; a visible one whose people the caller may not change is 403.

| Method | Endpoint | Policy | Description |
|--------|----------|--------|-------------|
| GET | `/{projectId}/people` | `Projects.View` | `{ projectId, leadProjectManager, projectManagers[], sponsors[], viewers[], teamMembers[], canManage, canAddProjectManagers, myRoles }`; each person `{ userId, fullName, email, orgUnitName, isActive }` |
| POST | `/{projectId}/people` | `Projects.Edit` + manage right | `{ userId, role }` with role `projectManager` / `sponsor` / `viewer` / `teamMember`; notifies the person. 400 rule, 403 (a project-only caller adding a project manager — D4), 409 already has that role |
| DELETE | `/{projectId}/people/{role}/{userId}` | `Projects.Edit` + manage right | Removes that role; access through it ends on the next request. 400 for the last sponsor, 404 when they do not have it |
| GET | `/people-lookup?search=&take=` | `Projects.Edit` | Active users by name or e-mail (≤ 50) for the sponsor / viewer / team pickers (D13; the admin typeahead needs `Workspaces.View`, which Project Managers lack in production) |
| GET | `/{projectId}/assignable-users` | `Projects.View` | Assignee picker of the project's items and sub-items: the workspace's assignable users + the project's team members (source `ProjectTeam`); for a caller without workspace-level access only the lead PM, additional PMs and team members (D4) |
| GET | `/{projectId}/calendar?from=&to=` | `Projects.View` | The project's workspace calendar for the date forms (D6), same shape as `GET /api/workspaces/{id}/calendar` |
| GET | `/{projectId}/project-managers` | `Projects.Edit` | WO-2026-16 SW-2b. The workspace's Project Managers list for the project's edit forms, same shape as `GET /api/workspaces/{id}/project-managers`. For whoever may change the project's managers: they manage the project and see its workspace at workspace level (a private workspace reached through a project role: 403, D4); 404 for a project the caller cannot see |

**Rules** (`ProjectPeopleService`, `ProjectPeopleRules`): an additional PM is on the workspace's Project Managers list, active and not
the lead (400); sponsors, viewers and team members any active user (400 otherwise); a person may hold several roles; at least one sponsor;
people can change in every project status (D9). A caller without workspace-level access cannot add project managers or change the lead
(403 — both need the workspace's PM list). A new lead PM loses their additional-PM row. Notifications in the background through
`IWorkflowNotificationHelper.NotifyProjectPeopleAddedAsync` (template `Project.PersonAdded`, values HTML-encoded, never the actor, inactive
users skipped) for people added here, on project create (not the lead, who gets `Project.Created`) and on project edit (a new lead PM too — D10).

**Access model (WO-2026-11 P-2)** — see "Project people" under `ICurrentUserService` below for the filters:
- **Workspace-level** = the rule before P-2: a public workspace, or a private one the caller is an admin or member of. It keeps every right
  exactly as before, and decides every read of a workspace's own data (`[WorkspaceLevelAccess]`, `WhereWorkspaceLevelVisibleTo`).
- **Project role** (lead PM, additional PM, sponsor, viewer, team member) adds visibility of that project and everything under it, also in a
  private workspace, and — only where the role is the way in — these rights (`IProjectAccessService`): PMs `CanManage` (project, people,
  milestones, risks, project / milestone / risk files and comments, add / delete / restore action items, submit); team members
  `CanWorkOnItem` on items assigned to them (and on sub-items assigned to them: tick, updates, files); viewers and sponsors read only. Through a
  role an item cannot move (403) and its tags are read-only (403, D5). The existing permission policies always apply on top (D1).
- **Ownership rule (WO-2026-11 P-2b, decisions B1–B6)** — seeing a record no longer means changing it, in any workspace. For callers
  who see the workspace at workspace level:
  | Write | Who |
  |-------|-----|
  | Manage a project (fields, people, delete, restore, milestones, risks, project / milestone / risk files and comments, add / delete / move its items) | lead PM, additional PMs, admins of the project's workspace, Admin, PMO Head (`ProjectAccess.CanManage`) |
  | Work on a project item (edit, status, sub-items, updates, files, date / status requests, escalate) | whoever manages its project, the item's creator and assignees; a sub-item's assignees for tick / updates / files of that sub-item |
  | Work on a standalone item | creator, assignees, admins of the item's workspace, Admin (not PMO Head); sub-item assignees as above |
  | Delete / restore an item | project item: the manage right, on a Draft, Active or On Hold project (WO-2026-11 P-4; before: Draft only); standalone: creator, workspace admins, Admin — not assignees (B3) |
  | Give direction (escalated items only, else 409) | creator, a line manager (HR supervisor) of an assignee, whoever manages its project; standalone: creator, line manager, workspace admins, Admin — never as assignee (B4) |
  | Comments on project / milestone / risk | post: the manage right; edit / delete: the author (through a project role only also a manager) (B6) |
  | Files on project / milestone / risk | upload: the manage right; delete: the uploader or a manager (through a project role only the uploader must be a manager) (B6) |
  | Create | standalone item: admins and members of the workspace, Admin / PMO Head / PMO Analyst; project: also the Project Managers list (B2) |
  | Move an item | out of a project: manage right on it; into a project: manage right on it; into another workspace: the create rule there |
  | Submit for Approval | lead / additional PM, Admin (B5); routing, reviewers, notifications and the operational self-approval unchanged |
  | Workspace settings | that workspace's admins, Admin (`[WorkspaceSettingsAccess]`) |

  Everyone else who sees the record reads it (403 with the reason on a write: `ProjectAccessDeniedException` constants
  `ManagersOnly`, `ItemWorkersOnly`, `StandaloneWorkersOnly`, `StandaloneDeleteOnly`, `DirectionOnly`, `StandaloneDirectionOnly`,
  `WorkspaceAdminsOnly`, `CreateItemMembersOnly`, `CreateProjectMembersOnly`, `FileDeleteOnly`). Callers who get in only through a project
  role keep exactly the P-2 rights (the P-2 decision is the ceiling), so private workspaces do not loosen. System roles come from the
  database once per request (`IAppDbContext.CurrentUserRoles`). No switch to turn the rule off (B9). The organisation-wide Reports CSV and
  management dashboard are unchanged.

### MilestonesController (`/api/projects/{projectId}/milestones`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | All milestones for project (ordered by sequence). **`Milestones.View`** (WO-2026-11 P-2, D11) |
| GET | `/{milestoneId}` | Single milestone. **`Milestones.View`** (P-2) |
| POST | `/` | Create milestone (auto-generates MS-YYYY-001). **`Milestones.Create`** (P-2; every holder of the UI gate `Projects.Create` has it) and the manage right. Planned start / due: Refused with 400 when a created or changed date is not a working day in the workspace calendar (WO-2026-11 C-3, see "Working-day rule" below). WO-2026-11 P-4: the project must be Draft, Active or On Hold (409 with the reason); `phase` optional (null / missing = no phase; an undefined value 400); end ≥ start and both inside the project's planned dates (400 naming them) |
| PUT | `/{milestoneId}` | Update milestone. **No policy, on purpose** (P-2, D11): the milestone detail page offers Edit to every user and 1,673 active users (Team Member) lack `Milestones.Edit` in production. Manage right (P-2). Changed planned start / due: Refused with 400 when a created or changed date is not a working day in the workspace calendar (WO-2026-11 C-3, see "Working-day rule" below); the actual completion date is not checked. WO-2026-11 P-2b (fix 2): the manage right now follows the ownership rule (lead / additional PMs, workspace admins, Admin, PMO Head) — so the missing policy no longer opens it to every user. WO-2026-11 P-4: the project must be Draft, Active or On Hold (409); `phase` null / missing = no phase (the update replaces every field); changed planned dates stay inside the project's and must still hold every item they held (400 naming the items). WO-2026-11 P-4b: changed planned dates are accepted on Draft, Active and On Hold for whoever manages the project (the PUT's manage right); after the baseline the change is recorded with the optional `scheduleChangeReason` (≤ 1,000). WO-2026-11 P-3: `moveActionItems: true` moves the milestone's action items and sub-items with it (needs `ActionItems.Edit`; see "Moving a milestone with its action items" below) |
| DELETE | `/{milestoneId}` | Soft delete. **`Milestones.Delete`** (P-2; every holder of the UI gate `Projects.Delete` has it) and the manage right. WO-2026-11 P-4: the project must be Draft, Active or On Hold (409), and 409 (`MilestoneHasItemsException`, D7) while it holds live action items, naming them |
| GET | `/{milestoneId}/stats` | Action-item stats for milestone. **`Milestones.View`** (P-2) |


`POST /baseline` (API only, never called by the UI) was **removed** in WO-2026-11 P-4b (D6): the baseline is taken at approval and
re-baselining is out of scope.

Milestone responses (WO-2026-11 P-4) carry `phase` (left out when there is none), `phaseLabel` ("No phase" then), **`isGeneral`**
(the project's General milestone — set by the server only) and **`canDelete`** (`canManageItems` and no live action item). P-4b adds
`baselinePlannedStartDate` / `baselinePlannedDueDate` (existing columns), **`addedAfterBaseline`** (the project has a baseline, the
milestone none), `plannedStartBaselineVarianceDays`, `plannedEndBaselineVarianceDays`, `actualEndBaselineVarianceDays`; `plannedDatesFrozen` follows the caller.

**Gate and key-milestone flags (WO-2026-12 F-1).** Responses carry **`isGate`** and **`isKeyMilestone`** (always written). POST takes
both (missing = false); PUT takes both as **nullable — missing keeps the stored flag** (unlike the other fields, which the PUT replaces), so
an edit screen or older client that does not know them never clears them. Who and when are the PUT's own rule: the manage right (403
`ProjectAccessDeniedException` with the reason for a viewer, sponsor, team member or workspace member; 404 for someone who does not see
the project) and a Draft / Active / On Hold project (409 `ProjectClosedForChangesException` otherwise). **The General milestone is never a
gate or a key milestone:** a PUT that would set either on it is 400 `ProjectRuleViolationException` "The General milestone cannot be a gate or
a key milestone." (`MilestoneFlagRules` in `Features/Milestones`; the milestone form repeats it — `GENERAL_MILESTONE_FLAGS_MESSAGE`, change
both together); false is accepted. The flags are outside the baseline (`ProjectBaseline` copies dates only) and the schedule-change history
(nothing is recorded for them). The dashboards do not read them yet (F-6 / W-1). Tests: `MilestoneFlagsTests` (unit, 10 personas and
every status), `MilestoneGatesRiskKindIntegrationTests` (403 with the reason, JSON shape, the General 400).

**Moving a milestone with its action items (WO-2026-11 P-3, item 7).** `PUT /{milestoneId}` with **`moveActionItems: true`** (`MilestoneUpdateDto.MoveActionItems`, default false — the rule as before): accepted only when both planned dates move by the same number N of working days of the workspace calendar (400 `MilestoneService.MoveNotAShift`); everything the PUT checks still applies (manage right, open project, working days, inside the project). The controller requires **`ActionItems.Edit`** for it (the policy of an item's own PUT; 403 `MoveItemsNeedsEdit`, evaluated with `IAuthorizationService` as in `DocumentsController`) — the PUT without the option still has no policy. 409 when the milestone holds a live item the caller cannot see (`MoveHiddenItems`). Every live item whose planned dates this caller could change with a PUT (`!ItemRights.PlannedDatesFrozen` — for a manager all but Done items) moves N working days (start if set, and end) after `EnsureCanChangeItemPlannedDatesAsync` and the working-day rule; the others stay, and items that lay inside the old dates must lie inside the new ones at their final dates (400 naming them — e.g. a Done item the move would leave outside); items already outside are moved and not refused. Live sub-items of moved items move N working days too, except under a Cancelled parent (locked, A-2); sub-items are not recorded. After the baseline each moved item is recorded under schedule changes with cause **FollowsMilestone** and the milestone's reason; the milestone itself as Direct. One `SaveChanges`: a refusal changes nothing. No notification (as for other milestone / item changes). Tests: `MilestoneMoveTests` (12 unit), `MilestoneMoveIntegrationTests` (3 over HTTP, incl. the 403, the `followsMilestone` JSON value and Swagger).

### ProjectRisksController (`/api/projects/{projectId}/risks`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | Paginated risks for project; filters `status`, `rating`, `category` (unknown values ignored, as before) and **`kind`** (WO-2026-12 F-1: `Risk` / `Issue`, any case; any other value **400** "Kind must be Risk or Issue."). Each row carries `kind`. **`Projects.View`** |
| GET | `/{riskId}` | Single risk. **`Projects.View`** |
| POST | `/` | Create risk (auto-generates RISK-001 per project). **`Projects.Edit`** + the manage right |
| PUT | `/{riskId}` | Update risk. **`Projects.Edit`** + the manage right |
| DELETE | `/{riskId}` | Soft delete. **`Projects.Delete`** + the manage right |
| PATCH | `/{riskId}/restore` | Restore soft-deleted risk. **`Projects.Edit`** + the manage right; only under a live project the caller sees (AM-9 — a risk deleted with its project comes back with the project) |
| GET | `/stats` | Risk stats summary for project (`totalRisks`, `openRisks` = status Open only, counts per rating, `closedCount`, `overdueCount`; WO-2026-12 F-1: `riskCount` / `issueCount` — live rows of each kind, their sum = `totalRisks`). **`Projects.View`** |

**The route's project (WO-2026-12 AM-9, 2026-12-08).** Every route above works under the route's `projectId` only: a deleted project, or one the caller cannot see (the `Project` query filter: soft delete, private workspace, project roles), is **404** on all seven — list and stats included, which answered 200 with nothing before — and a `riskId` of another project is **404** on the single-risk routes (before, a risk could be reached through any project's route). Checked in `ProjectRiskService` before anything else; nothing is changed by a refused call. **Cascade** (`ProjectRiskCascade`, `Application/Features/ProjectRisks`, called in the same save): `ProjectService.DeleteAsync` soft-deletes the project's live risks — past the query filter — and `ProjectService.RestoreAsync` brings back exactly those with the project's delete stamp (`UpdatedAt`); a risk deleted on its own keeps its stamp and stays deleted. **Code that soft-deletes or restores a project must call it.**

Written out 2026-12-01 (WO-2026-11 P-5, no code change): the **`Risks.*` permissions** (`PermissionPolicies.RisksView` … `RisksExport`)
exist in the catalogue but **no endpoint checks them** — the risk endpoints use the `Projects.*` policies above, and the UI's risk controls
follow the same ones (`canManage` + `Projects.Edit` / `Projects.Delete`). The manage right is `IProjectAccessService.EnsureCanManageAsync`
(`ProjectAccess.CanManage`, independent of the project's status): **risks have no open-project rule** — unlike milestones and project
items (`ProjectContentRules`), risk writes are accepted on Pending Approval, Completed and Cancelled projects too. Rules the UI copies
(`shared/utils/risk-form.util.ts` — change both together): `CreateProjectRiskDtoValidator` refuses a `DueDate` not after `DateTime.UtcNow`
(a plain date is read as midnight UTC, so today and earlier are 400; `UpdateProjectRiskDtoValidator` has no such rule);
`ProjectRiskService.UpdateAsync` copies the request's `ClosedDate` onto the risk and only sets / clears it when the status enters / leaves
Closed — a PUT without it wipes the closed date of a risk that stays Closed, so the edit form sends the stored value back.

**Risk kind (WO-2026-12 F-1).** `kind` = `"Risk"` (may happen) or `"Issue"` (has happened), the C# name as for `status` / `riskRating`;
rows from before F-1 are Risks. POST: missing = Risk; PUT: missing = **keep** (every other field is replaced). Any other value — a number,
an empty string, another word — is 400 from both validators (`ProjectRiskKinds.IsMissingOrKnown`, message `ProjectRiskKinds.Message`) and
again from the service; `ProjectRiskKinds.TryParse` is the one parser (names only, any case). Editable like any risk field: same policies,
same manage right, no open-project rule. The dashboard risk widgets (`RiskRules`, `ActiveRisksAsync`) do not read it: an Issue still counts
in "Active risks" as before (the 38 existing widgets are unchanged by WO-2026-12; W-3 brings kinds to the dashboards). Tests:
`ProjectRiskKindTests` (parser, validators, create / update / keep, filter, stats = filtered lists, a hidden project counted nowhere),
`MilestoneGatesRiskKindIntegrationTests`.

### ProjectStatusUpdatesController (`/api/projects/{projectId}/status-updates`) — WO-2026-12 F-2
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | The caller's own draft first, then every submitted update, newest submitted first (`ProjectStatusUpdateListDto`: `items`, `submittedCount`, `draftCount` and the project's state — `lastStatusUpdateAt`, `daysSinceStatusUpdate`, `isStale`, `staleAfterDays`, `lastRequest` {`requestedAt`, `requestedByUserId`, `requestedByName`}, `nextRequestAllowedAt`, `canWrite`, `canRequestStatusUpdate`). **`Projects.View`**; 404 for a hidden project |
| GET | `/latest` | The latest submitted update (`latest` missing when there is none) with the same state (`ProjectStatusUpdateLatestDto`). **`Projects.View`**; 404 for a hidden project |
| POST | `/` | Saves the caller's draft, or a submitted update with `submit: true` (`reportDate`, `done`, `next`, `blockers`, `headlineIssue`, `askOfSponsor`). 201. **`Projects.Edit`** + the manage right (`EnsureCanManageAsync`, 403 with the reason); 409 for a second draft of the same author on the project |
| PUT | `/{updateId}` | Edits the caller's own draft (every field replaced). **`Projects.Edit`** + the manage right; 404 for someone else's draft; 409 once submitted |
| POST | `/{updateId}/submit` | Submits the caller's own draft — one-way. Same rights; 409 once submitted |
| DELETE | `/{updateId}` | Soft-deletes the caller's own draft. 204. Same rights; 409 for a submitted update |
| POST | `/request` | "Request status update" (Q8): records the request, notifies the lead and additional PMs and returns the state (`ProjectStatusUpdateStateDto`). **`Projects.View`** + `ProjectAccess.CanRequestStatusUpdate` — a sponsor or viewer of the project, or whoever manages it (403 otherwise) — on an Active / On Hold project (409 otherwise). **409 within 24 hours of the project's last request, by anyone, naming its time — nothing is recorded or sent**; 409 when nobody active is left to ask |

**Rules.** Text: at least one of the five fields after trimming; `done` / `next` / `blockers` ≤ 4,000 characters, `headlineIssue` /
`askOfSponsor` ≤ 200 (`ProjectStatusUpdateFieldRules`, `Validators/ProjectStatusUpdateValidators.cs` — the validators and the service use
the same rules; client copy `shared/utils/project-status-update-rules.util.ts` — **change both together**); stored trimmed, empty = null.
`reportDate` is required and may not be after today in the workspace calendar's time zone (`ActionItemActualDates.TodayForWorkspaceAsync`,
like actual dates); it is stored as the day. Writes follow the manage right on every project status (no open-project rule, like risks);
an author who no longer manages the project still sees their draft (`canEdit` false) and gets 403 on writes.

**Files (2026-12-08).** Through `/api/documents` with `entityType=ProjectStatusUpdate` (see DocumentsController): the author adds and
removes them while the update is a draft (the update's `canEdit`), read-only for everyone once submitted (409); 10 per update. Every
update in the list, `latest` and the write answers carries **`documentCount`** (one grouped query). A new update with files is saved as
a draft, the files uploaded, then submitted — the client does that; the routes are unchanged.

**Drafts and submitted updates (as action updates, A-3).** A draft is visible to its author only — **in the `ProjectStatusUpdate` query
filter** (`Status == Submitted || AuthorUserId == CurrentUserId`; null user = system context), so every route answers 404 for someone else's
draft, Admin included; do not reach the table with `IgnoreQueryFilters()` in request code. One live draft per author and project (filtered
unique index `IX_ProjectStatusUpdates_OneDraftPerAuthor`; a concurrent duplicate's SQL 2601 → 409). **A submitted update is immutable for
every role** — edit, submit and delete answer 409 (`ProjectStatusUpdateLockedException`). The private-workspace clause follows the project
(`!Project.IsDeleted` + the project-role parameters), so a project-only viewer of a private workspace reads the updates and a non-member
gets 404.

**Stale rule (Q6; owner's F-2 go-ahead)** — `StatusUpdateRules` in `Features/Dashboard/DashboardRules.cs`: only Active and On Hold
projects are watched (`IsWatched`); the reference moment is the last submitted update, with none yet the project's `ActualStartDate` (set at
operational submit / final approval; also a free field of the project edit forms), else `CreatedAt` (`StaleReference`); stale when it lies
**more than** `Portfolio:StaleAfterDays` (default 14) whole UTC calendar days back — 14 is not stale, 15 is. The existing dashboard widgets
do not read it (F-6 / W-1 will).

**Request (Q8).** One per project in 24 hours (`StatusUpdateRules.RequestWindow`), whoever asked. Recorded by `IStatusUpdateRequestRecorder`
(Infrastructure `StatusUpdateRequestRecorder`): one conditional `INSERT … WHERE NOT EXISTS` under `UPDLOCK, HOLDLOCK`, so of simultaneous
requests exactly one is recorded (LocalDB: 20 parallel → 1); InMemory checks, then inserts.

**Notifications** (`IWorkflowNotificationHelper`; recipients from `StatusUpdateRecipients`; never the person who acted, active users only):
a request → the lead PM and the additional PMs, in-app (type Project, action `StatusUpdateRequested`, link `/projects/{id}?view=updates`) and
e-mail `Project.StatusUpdateRequested` (every placeholder HTML-encoded, `BuildStatusUpdateRequestedPlaceholders`); a submit → **in-app
only** (action `StatusUpdateSubmitted`) to the project's sponsors and to everyone who requested an update after the previous submitted one
and still sees the project. Both are sent after the save on a background task started under `ExecutionContext.SuppressFlow()`
(`ProjectStatusUpdateService.QueueNotification`), so they run in the system context and never read the ending request's user. Tests:
`StatusUpdateRulesTests`, `ProjectStatusUpdateServiceTests`, `OwnershipRuleTests` (`canRequestStatusUpdate` = guard per persona and status),
`ProjectStatusUpdatesIntegrationTests` (routes, policies, 401 / 403 / 404, hidden project, recipients).

### ProjectDecisionsController (`/api/projects/{projectId}/decisions`) and DecisionsController (`/api/decisions`) — WO-2026-12 F-3
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | The project's live decisions, pending first (needed-by date, then raised), then decided and withdrawn, newest first (`ProjectDecisionListDto`: `items`, `canRaise`, `closedReason` — only for a caller who manages the project while it is closed —, `oldAfterDays`). `?status=Pending|Decided|Withdrawn` (exactly one name, any case; anything else 400). `?deleted=true` = the deleted ones instead, for those who manage the project (403 otherwise). **`Projects.View`**; 404 for a hidden project |
| GET | `/stats` | `total`, `pending`, `decided`, `withdrawn`, `oldPending`, `overduePending`, `oldAfterDays` (`ProjectDecisionStatsDto`) — counted with `DecisionRules`' predicates, equal to the list's rows for the same caller. **`Projects.View`** |
| GET | `/owner-candidates` | Who may be chosen as decision owner (Q7), each with their links to the project (`DecisionOwnerOptionDto`: `userId`, `fullName`, `email`, `links` — "Lead project manager", "Project manager", "Sponsor", "Viewer", "Team member", "Workspace admin", "Workspace member"); active users only. **`Projects.Edit`** + the manage right |
| GET | `/{decisionId}` | One decision with the caller's flags. **`Projects.View`**; 404 for a hidden project or decision |
| POST | `/` | Raises a decision (`title`, `description`, `impactIfLate`, `neededByDate`, `milestoneId`, `decisionOwnerUserId`) — DEC-NNN. 201. **`Projects.Edit`** + the manage right (403 with the reason); 409 on a closed project; 400 for a field rule, an owner who does not see the project, a milestone of another project or a non-working needed-by date |
| PUT | `/{decisionId}` | Edits a pending decision (every field replaced; a missing optional field is cleared). A new owner is checked and told; an unchanged needed-by date is never checked. Same rights; 409 on a closed project or once decided / withdrawn |
| POST | `/{decisionId}/withdraw` | Withdraws a pending decision — **any project status**. **`Projects.Edit`** + the manage right; 409 once decided / withdrawn |
| POST | `/{decisionId}/decide` | Records the decision (`decisionText`, required, ≤ 4,000) — **any project status**. **`Projects.View`** + `EnsureCanDecideAsync`: the decision owner, a sponsor of the project or the Admin role seen at workspace level (403 `DecidersOnly` otherwise); 409 once decided / withdrawn |
| DELETE | `/{decisionId}` | Soft-deletes a pending decision (its code is never reused). 204. **`Projects.Edit`** + the manage right; 409 on a closed project or once decided / withdrawn |
| PATCH | `/{decisionId}/restore` | Restores a deleted decision. **`Projects.Edit`** + the manage right; 409 on a closed project |
| GET | `/api/decisions/mine` | The caller's pending decisions as decision owner over the projects they see (My Approvals → Decisions), needed-by date first. **`Projects.View`** |

**Rules** (`Features/ProjectDecisions`). Fields after trimming: `title` required, ≤ 255; `description` ≤ 4,000; `impactIfLate` ≤ 500;
`decisionOwnerUserId` required; `decisionText` required to decide, ≤ 4,000 (`ProjectDecisionFieldRules`; `Validators/ProjectDecisionValidators.cs`
use the same rules; client copy `shared/utils/project-decision-rules.util.ts` — **change both together**); stored trimmed, empty = null.
`neededByDate` is optional and stored as the day; when set or changed it must be a working day of the workspace's calendar
(`EnsureWorkingDaysAsync`, C-3). `milestoneId` optional, a live milestone of the same project. **Owner (Q7):** someone who already sees the
project — `DecisionPeople.OwnerCandidatesAsync` is both the picker and the server's check; a caller who reaches the project only through a
project role (P-2, D4) gets the project's own people only and the check accepts nobody else, so it cannot be used to probe the workspace.
**Open project (owner's F-3 go-ahead):** raise, edit, delete and restore need Draft / Active / On Hold (`ProjectDecisionRules.EnsureOpen` →
`ProjectContentRules.IsOpen`, the milestones' rule; 409 `ProjectClosedForChangesException` naming the status); withdraw and decide are
allowed in every project status; risks unchanged. **Decided and withdrawn decisions are read-only for every role, Admin included** (409
`ProjectDecisionLockedException`). `Status` and `IsDeleted` are **concurrency tokens**: when two people act on the same pending decision,
one write wins and the other gets that decision's current state (409, or 404 once deleted) — nothing is overwritten. DEC-NNN = the
highest number of the project's rows (deleted ones included) + 1; two raises at the same moment: the unique index refuses one, which takes
the next number (LocalDB: 5 parallel raises → 5 codes).

**Rights and flags** (`IProjectAccessService`; `ProjectDecisionRules.RightsOf`; `OwnershipRuleTests` checks flag = guard per persona and
project status): each decision carries `canManage` (edit and delete succeed), `canWithdraw`, `canDecide`, `canRestore` (on a deleted one)
from `GetDecisionRightsAsync`; the list carries `canRaise`. Plus `isOld`, `isOverdue`, `daysPending`, and since 2026-12-08
**`documentCount`** (one grouped query, also on `/api/decisions/mine`).

**Files (2026-12-08).** Through `/api/documents` with `entityType=ProjectDecision` (see DocumentsController): whoever manages the
project adds and removes them while the decision is pending and the project open — the decision's `canManage`; read-only for everyone
once decided or withdrawn and while the project is Pending Approval / Completed / Cancelled (409); 10 per decision. The decision owner
and the sponsors read them (the Decide dialog lists them).

**Old and overdue** — `DecisionRules` in `Features/Dashboard/DashboardRules.cs` (function + predicate, **change both together**;
`DecisionRulesTests` holds them equal over a status × date matrix): **old** = pending for more than `Portfolio:DecisionOldAfterDays`
(default 10) whole UTC days — 10 is not old, 11 is; **overdue** = pending **with** a needed-by date before today — without a date never
overdue. The existing dashboard widgets do not read decisions (F-6 / W-1 will).

**Visibility.** The `ProjectDecision` query filter follows the project (`!IsDeleted`, `!Project.IsDeleted`, the private-workspace clause
with the project-role parameters): a hidden project → 404 on every route, a project-only viewer of a private workspace reads, a deleted
project's decisions are hidden and come back with it. `WhereWorkspaceVisibleTo(_db)` has a `ProjectDecision` overload (used after
`IgnoreQueryFilters()` for the deleted list and the code count).

**Notifications** (`IWorkflowNotificationHelper`; recipients from `DecisionPeople` — active users who still see the project, never the
person who acted; queued after the save under `ExecutionContext.SuppressFlow()` like F-2): raised, or given a new owner → the owner, in-app
(type Project, action `DecisionRaised`) and e-mail `Project.DecisionRaised`; decided → the person who raised it, the lead PM and the
additional PMs, in-app (`DecisionDecided`) and e-mail `Project.DecisionDecided`; withdrawn → the owner, **in-app only** (`DecisionWithdrawn`).
Links `/projects/{id}?view=decisions`; every e-mail placeholder HTML-encoded (`BuildDecisionRaisedPlaceholders` /
`BuildDecisionDecidedPlaceholders`). Tests: `DecisionRulesTests`, `ProjectDecisionServiceTests`, `ProjectDecisionsControllerPolicyTests`
(every action's policy, nothing anonymous), `OwnershipRuleTests` (decision flags = guards), `ProjectDecisionsIntegrationTests` (HTTP:
the four acceptance points — an owner who does not see the project refused, a team member cannot raise, a sponsor decides, stats =
the list's rows — plus a private project 404 on every route, the working-day rule, the open-project rule, the notifications, 401 / 403,
"mine", Swagger).

### ProjectDependenciesController (`/api/projects/{projectId}/dependencies`) — WO-2026-12 F-4
Cross-project dependencies, **display only**: a dependency never moves, checks or refuses a date.

| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | The project's dependencies that the caller sees at **both** ends (`ProjectDependencyListDto`: `needs` — this project or one of its milestones is the successor, the other end another project; `neededBy` — the other way round; `inside` — milestone to milestone within this project; `canAdd`; `closedReason` — only for a caller who manages the project while it is closed). Each row (`ProjectDependencyDto`): `predecessor` / `successor` (`DependencyEndDto`: project id / code / name / status, milestone id / code / name / gate / key when the end is a milestone, `date` — the predecessor's planned finish or the successor's planned start), `note`, `slackWorkingDays`, `isConflict`, `createdByUserId` / `createdByName` / `createdAt`, `canDelete`. **`Projects.View`**; 404 for a hidden project |
| GET | `/candidates?search=` | The projects a dependency can point at — the caller's project list (workspace membership plus project roles; every project for the privileged roles), code or name containing `search` (any case), this project first (`isThisProject`), then by code, at most 50 others (`hasMore`), each with its live milestones except the General one. **`Projects.Edit`** + the manage right |
| POST | `/` | Adds a dependency whose successor is this project (`predecessorProjectId`, `predecessorMilestoneId?`, `successorMilestoneId?`, `note?` ≤ 500). 201 with the row. **`Projects.Edit`** + the manage right on this project (403 with the reason) while it is **Draft / Active / On Hold** (409 with the reason otherwise); 404 for a hidden project; 400 for the values (note, no predecessor, a self-link, a predecessor project the caller cannot see — answered like one that does not exist —, a milestone of another project, a General milestone); 409 for a duplicate or a loop (the message names it) |
| DELETE | `/{dependencyId}` | Soft-deletes a dependency of this project (either end). 204. **`Projects.Edit`** + the manage right on the **successor's** project while it is open (403 / 409 as above); 404 for a hidden project or dependency, and when someone else deleted it first (`IsDeleted` is a concurrency token) |

**Rules** (`Features/ProjectDependencies/ProjectDependencyRules.cs`; client copy of the field rules and messages
`shared/utils/project-dependency.util.ts` — **change both together**). The ends differ: inside one project only one milestone to another
(a project to itself or to one of its own milestones is refused); the General milestone is never an end. No duplicate (one live row per
pair of ends — also the filtered unique index `IX_ProjectDependencies_Ends_Live`). **No loop** (`FindCycle`): worked on start / finish
events — a dependency means the predecessor finishes before the successor starts, and every milestone lies inside its project — so A → B → A
is a loop, and so is A → B plus B's milestone → A; interleaved hand-offs (A.m1 → B.m1 and B.m2 → A.m2) are not. The check runs over what
the caller sees (the query filter): a loop through a project they cannot see is not found, so a refusal never hints at it (Section 6.4); a
two-project loop is always found. The loop check and the insert see the same graph: `IProjectDependencyWriteLock`
(Infrastructure `ProjectDependencyWriteLock`) opens the create's transaction and takes `sp_getapplock` on
`ActionTracker.ProjectDependencies` (exclusive, transaction-owned, 15 s) on SQL Server; InMemory does nothing. Order of the answers on a
create: 404 → 403 → 409 closed → 400 values → 409 duplicate / loop.

**Slack** (`DependencyRules` in `Features/Dashboard/DashboardRules.cs`, the successor's workspace calendar): predecessor date = its
milestone's planned due day, else the project's planned end; successor date = its milestone's planned start, else the project's planned
start; the successor later → the working days strictly between (Mon → Tue = 0); on or before → minus the working days from the
successor's day through the predecessor's, at least −1. **Conflict = negative slack** = the successor starts on or before the day the
predecessor finishes. Nothing reads it but these responses (the dashboards do not yet — W-2 / W-5).

**Rights** (`IProjectAccessService.EnsureCanManageDependencyAsync(successorProjectId)`: the manage right + `ProjectDependencyRules.EnsureOpen`;
the flags `canAdd` / `canDelete` = `ProjectDependencyRules.CanChange(successorAccess)`; `OwnershipRuleTests` checks flag = guard).

**Visibility.** The `ProjectDependency` query filter needs **both ends** live and visible (`!IsDeleted`, both projects not deleted, a
milestone end not deleted, the private-workspace clause of each project with the project-role parameters — written out per end, Project →
Workspace only): a dependency with a hidden or deleted end is not found by any query — no placeholder, no count. **Cascade**
(`ProjectDependencyCascade`, called in the same save): `ProjectService.DeleteAsync` soft-deletes every live dependency touching the project,
`MilestoneService.DeleteAsync` those touching the milestone — past the query filter, also those whose other end the caller cannot see —;
`ProjectService.RestoreAsync` brings back exactly those with the project's delete stamp (`UpdatedAt`, stamped by the save). **Code that
soft-deletes or restores projects or milestones must call it.** No notification (none in F-4). Tests: `DependencyRulesTests`,
`ProjectDependencyServiceTests`, `ProjectDependenciesControllerPolicyTests` (every action's policy, nothing anonymous), `OwnershipRuleTests`,
`ProjectDependenciesIntegrationTests` (HTTP: A → B → A refused naming the loop; a user who cannot see B gets no sign of A → B from any
route in a private workspace; rights / closed / values; project and milestone delete / restore; 401; Swagger).

### PlanningPeriodsController (`/api/planning-periods`) and ProjectPlanningPeriodsController (`/api/projects/{projectId}/planning-periods`) — WO-2026-12 F-4
Named periods of the planning calendar — a **Freeze**, or for **Information** (`PlanningPeriodKind`, JSON `"freeze"` / `"information"`).
**They change no working-day maths** (working days stay with the calendar's week and exceptions) and their own dates are not held to the
working-day rule.

| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/api/planning-periods?from=&to=&includeDeleted=` | Every period (with `includeDeleted` the deleted ones too), optionally those overlapping the window; `PlanningPeriodDto` (`id`, `name`, `startDate`, `endDate`, `kind`, `workCalendarId`, `workCalendarName`, `workCalendarDeleted`, `isActive`, `isDeleted`, audit). **`Calendars.View`** |
| GET | `/api/planning-periods/{id}` | One period. **`Calendars.View`**; 404 |
| POST | `/api/planning-periods` | Creates one (`name` ≤ 100 required, `startDate`, `endDate` ≥ start, `kind`, `workCalendarId?` — a live calendar, null = every calendar —, `isActive`). 201. **`Calendars.Create`**; 400 with the reason |
| PUT | `/api/planning-periods/{id}` | Replaces the fields (the calendar it already has is kept even if deleted since; another must be live). **`Calendars.Edit`** |
| DELETE | `/api/planning-periods/{id}` | Soft delete. 204. **`Calendars.Delete`** |
| PATCH | `/api/planning-periods/{id}/restore` | Restores. **`Calendars.Edit`** |
| GET | `/api/projects/{projectId}/planning-periods?from=&to=` | The **active** periods of the project's calendar (its workspace's, else the default) or of every calendar that overlap the window — the window and its limits are those of `GET /api/projects/{id}/calendar`; `ProjectPlanningPeriodDto` (`id`, `name`, `startDate`, `endDate`, `kind`). **`Projects.View`**; 404 for a hidden project — a project-only user never needs a workspace route |

Rules: `Features/PlanningPeriods/PlanningPeriodRules.cs` (`EnsureValid`, `Overlaps` / `OverlapsPredicate`, `AppliesTo` /
`AppliesToPredicate` — function + predicate, change both together); client copy of the field rules `shared/utils/planning-period-rules.util.ts`
(**change both together**). Service `IPlanningPeriodService` / `PlanningPeriodService`. Tests: `PlanningPeriodServiceTests`,
`ProjectDependenciesControllerPolicyTests`, `ProjectDependenciesIntegrationTests` (managed under Calendars, read through the project).

### OutlookAddinController (`/api/outlook-addin`) — WO-2026-13 O-1 (reads), O-2 (conversions), O-6 (hardening)
The Outlook add-in's routes. **Every route needs `OutlookAddin.Use`** (class policy: 401 not signed in, 403 without it). The reads
are O-1; the two convert routes (O-2, table below) are the only writes. What a person may do inside the add-in is still decided by `ActionItems.Create` / `Projects.Create`
(evaluated in the controller with the web routes' policies, passed as `CreatePermissions`) and the ownership rule: the places come from
`IProjectAccessService`'s batch methods — `GetCreatableWorkspaceIdsAsync` (new; the B2 create rule for many workspaces, the only copy —
`CanCreateInWorkspaceAsync` / `EnsureCanCreateInWorkspaceAsync` use it too) and `GetManyAsync` (`ProjectAccess.CanManageItems`).

| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/context` | `user` (`userId`, `name`, `email`); `canCreateActionItem`, `canCreateProject`, `canAddToProject` — each true only when the matching target list below is not empty; `documents` — `maxFileSizeBytes`, `allowedExtensions`, `allowedContentTypes`, `actionItem` / `project` (`acceptsFiles`, `maxFiles`) read from `DocumentService`'s own rules (`MaxFileSizeBytes`, `AllowedFileExtensions`, `AllowedFileContentTypes`, `MaxFilesPerRecord`, `AcceptsNewFiles` — read-only views, no copy; project files: `acceptsFiles` false since 2026-12-08); `webAppBaseUrl` (`AppSettings:FrontendBaseUrl`, no trailing `/`) |
| GET | `/targets/workspaces?for=actionItem\|project` | The **active** workspaces where the create would be accepted (`WorkspaceTargetDto`: `workspaceId`, `title`, `isPrivate`; for `project` also `isOnProjectManagersList` and `canCreateStrategicProject` = a linked plan that is not archived offers an objective — WO-2026-15 ST-1). `project` leaves out a workspace whose Project Managers list is empty (the lead PM must come from it). Empty without the create permission. `for` missing or unknown → 400 "'for' must be actionItem or project." |
| GET | `/targets/projects?search=&page=&pageSize=` | The projects the caller may add an action item to now — manages it and it is Draft / Active / On Hold, in an active workspace (`ProjectTargetDto`: `projectId`, `projectCode`, `name`, `workspaceId`, `workspaceTitle`, `status`, `statusLabel`, `canOpenWorkspace` — false = reached only through a project role: use project routes only —, planned dates). `search` on code or name, any case, ≤ 100 (400); by name, then code; `pageSize` default 20, at most 50; `totalCount` |
| GET | `/targets/projects/{projectId}/milestones` | A project target's live milestones (`milestoneId`, `milestoneCode`, `name`, planned start / due, `isGeneral`, `status`, `statusLabel`), the General milestone first; `hasGeneralMilestone`, the project's planned dates. 404 "Project {id} is not a project you can add an action item to." for every other id — hidden, closed, no right, unknown alike |
| POST | `/targets/assignees` (body `{ "workspaceId" \| "projectId": "…", "emails": ["…"] }`, `AssigneeTargetsQueryDto`, `application/json` only — 415 otherwise) | **O-6-02 (owner decision): a read sent as a POST, so the e-mail's addresses are never in an address** — GET answers 405 and a query value is never read; writes nothing. The assignee pool of one target — the workspace's (`IWorkspaceService.GetAssignableUsersAsync`, as `/api/workspaces/{id}/assignable-users`) or the project's (`IProjectPeopleService.GetAssignableUsersAsync`, as `/api/projects/{id}/assignable-users`) — and per given address (`emails` entries or `,` / `;` lists inside them, trimmed, repeats dropped in any case, **at most 50**) `assignable` with `userId` / `userName` when in the pool. **An address outside the pool is answered `{ "email", "assignable": false }` only** — the same for an existing person and a made-up address. 400 for neither / both / more than 50; 404 "Workspace {id} is not a workspace where you can create an action item." (or the project text) for any place that is not a target. The workspace id is a body value, checked here (the `[WorkspaceLevelAccess]` filter reads route values only) — the target rule includes the workspace-level rule |
| POST | `/links` (body `{ "internetMessageId": "…" }`, `EmailLinksQueryDto`) | **O-6 (owner decision 1): a read sent as a POST, so the message id is never in an address** (server and proxy logs) — GET answers 405 and a query value is never read; writes nothing. The records created from this e-mail that the caller may see, newest first, one per record (`EmailLinkRecordDto`: `entityType`, `entityId`, `code`, `title`, `status` (camelCase), `statusLabel`, `url` — `{webAppBaseUrl}/actions/{id}/view` or `/projects/{id}` —, `linkedAt`). Each record is loaded **through its own query filters** (a private workspace's record only for its admins, members and the project's people; deleted ones never) and only with `ActionItems.View` / `Projects.View`. 400 when the body or the id is missing or the id is longer than 500 |

**Conversions (O-2, AM-3).** Both routes are `multipart/form-data` (415 otherwise; at most `MaxConvertRequestBytes` = 64 MB per request): a part
`payload` — the web route's create body as JSON, read with MVC's own JSON options, with `email` { `internetMessageId` (required, ≤ 500),
`conversationId` (≤ 500), `subject`, `senderName`, `senderEmail` (≤ 320), `receivedAt`, `bodyText` } beside its fields — and file parts of any
name. Each needs **`OutlookAddin.Use` and the web route's policy** (method-level `ActionItems.Create` / `Projects.Create`). The route builds
the web create DTO, cleans and cuts its description (`IEmailConversionService.PrepareDescription`), runs the web route's model validation
(`TryValidateModel`: data annotations + FluentValidation, `ValidationProblem` as the automatic 400) and calls `IEmailConversionService`, which
calls **the same service** (`IActionItemService.CreateAsync` / `IProjectService.CreateAsync`) and saves the `EmailLink` **in one SQL Server
transaction** with the record; files follow, one by one through `IDocumentService.UploadAsync` with the caller as `DocumentsController` builds
it. A refusal carries the web route's status and body: the action-item route answers the same exceptions as `ActionItemsController.Create`
(400 `NonWorkingDateException` / `TagRuleException` / `ActionSourceRuleException`, 503 `TagsUnavailableException`, the rest through the
middleware), the project route those of `ProjectsController.Create` (400 `ArgumentException`).

| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/action-items` | An action item from an e-mail. Source **Email**, reference "&lt;sender name, else address&gt;, &lt;received day&gt;" (≤ 200), source date = the day `receivedAt` falls on in the workspace calendar's time zone (after today → 400, the source rule). 201 (`Location` = `/api/action-items/{id}`) with `EmailActionItemResultDto`: `actionItem` (as the web route answers it), `emailLinkId`, `descriptionCut`, `emailTextCut`, `files[]` (`fileName`, `size`, `status` `attached` / `skipped`, `reason`, `documentId`) |
| POST | `/projects` | A project from an e-mail (no source column; the link carries the origin). The project-created notifications go out after the commit, as from the web route. **A project takes no files (AM-3):** each file is reported skipped with the upload route's reason. 201 with `EmailProjectResultDto` (`project`, the same other fields) |

400s of their own (`ApiResponse.Fail`): `PayloadRequired` (no or empty `payload`, or `null`), `EmailRequired`, the message-id / conversation-id
/ sender-address length texts (`EmailConversionRules`, `EmailConversionRuleException` — shown in every environment); a payload that is not
JSON → `ValidationProblem` with `PayloadNotJson` under the JSON path. Rules: `EmailConversionRules` (`Check` → `EmailOrigin`, `Description`,
`SourceReference`) and `EmailText` (`Clean`: script / style / comments with their content and every other tag removed, references decoded
only when markup was removed, line breaks `\n`, control characters dropped, more than one empty line → one, trimmed; `Cut` never splits a
surrogate pair). A file that fails for a reason other than a rule is logged (type only) and reported with `EmailConversionService.FileNotSaved`.
Known limit: when the link cannot be saved after the item was, the item is rolled back but `ActionItemService` has already queued its e-mails.

**Hardening (O-6).** *Rate limit* (owner decision 2) — `OutlookAddinRateLimiting` (API `Extensions`, `AddOutlookAddinRateLimiting()` +
`UseRateLimiter()` in `Program.cs`, **after `UsePermissionEnforcement`**, so requests refused by sign-in or a policy are not counted): policy
`ConvertPolicy` on the two convert routes only (`[EnableRateLimiting]`), **30 requests per signed-in user in any 10 minutes, both routes
together** — ASP.NET Core's `SlidingWindowRateLimiter` (ten one-minute segments, no queue, partition = the token's user id). The 31st is
answered **429** with `Retry-After` (seconds) and `{ success: false, message: TooManyMessage }` (the API's JSON options); nothing is created; a
request the route itself refuses (400 / 403 / 404) counts. The counts live in the API process's memory (a restart or a second instance starts
its own). *Log line* — each conversion writes one Information line, `ConversionLogRules.Template`: user id, record type, record id, files
attached, files skipped, client (`ConversionLogRules.Client`: the pane's `client` field — one of Office's platforms `PC` / `OfficeOnline` /
`Mac` / `Universal` / `iOS` / `Android`, else `unknown`); a 429 writes one Warning with the user id only. **Nothing of the e-mail (subject, text,
address, message id, file name) goes into any log line.** Tests: `OutlookAddinHardeningTests` (reflection: every route needs `OutlookAddin.Use`
and none is `[AllowAnonymous]`; the convert routes carry their web create policy and the rate limit, no other route does; `links` and (O-6-02)
`targets/assignees` are POSTs bound from the body only, and no route reads from the address more than the place filters; the limiter's options; the log template's six values) and `OutlookAddinHardeningIntegrationTests` (the 31st request
across both routes is a 429 with `Retry-After` and creates nothing, another user is not limited; 403s are not counted; the Serilog events of a
conversion carry none of the e-mail's values — in a non-parallel collection, Serilog's static logger being shared).

Services `ICreateTargetsService` / `CreateTargetsService` (`Features/CreateTargets` — **the shared "where may this person create" service; CM-1
reuses it**), `IOutlookAddinService` / `OutlookAddinService` and `IEmailConversionService` / `EmailConversionService` (`Features/OutlookAddin`).
O-2 tests: `OutlookAddinConversionIntegrationTests` (parity of response, e-mails and in-app notifications with the web route — also a strategic
project's approver chain; refusals case by case; a private workspace answered as a made-up id; files; description cut; kept text; the read
route), `EmailConversionRulesTests`. Tests: `OutlookAddinIntegrationTests` (every route 401 /
403 — also with only `OutlookAddin.Use` revoked —, each listed target followed by the real create for seven kinds of caller, links privacy,
assignees, 404 texts, 400s, paging), `OutlookAddinPermissionSeedTests`, `OwnershipRuleTests.The_create_batch_equals_the_guard_for_every_person_and_workspace`.

### CommitteeInboxController (`/api/committee-inbox`, `/api/action-items/{id}/committee-origin`) — WO-2026-15 CM-1
The committee inbox: the committee actions the committees management system has sent to the caller (its table `dbo.CMT_ActionsInbox`,
entity `CommitteeInboxRow` below), turned into action items or dismissed. **Every inbox route needs `ActionItems.Create`**, the origin route
`ActionItems.View` (401 not signed in, 403 without the permission). **A row is the caller's own or it does not exist:** its `UserEmail` is the
caller's account e-mail (trimmed, any case), else its `EmpNo` is the caller's employee number in `ku_employee_info` (found by the caller's
e-mail) and its e-mail belongs to no active account (Q2) — `CommitteeInboxRules.AddressedTo` (query) / `IsAddressedTo` (function), **change
both together**. Nobody else sees a row, **the Admin included**; another person's row and a made-up id get the same 404 (`RowNotFound`).
**Open** = unread and no KUMMAND line in its notes (`Open` / `IsOpen`, change both together; the writer's `OpenCondition` is the same rule in
SQL): a converted or dismissed row is never offered or converted again, even when the committees system resets its read flag.

| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/api/committee-inbox?page=&pageSize=` | The caller's open rows, newest first (`SentDate`, then `InboxId`), 20 a page, at most 50 (`CommitteeInboxPageDto`: `items`, `totalCount`, `page`, `pageSize`, `available`). Each `CommitteeInboxItemDto`: `inboxId`, `committeeActionId`, `committeeCode`, `committeeName`, `meetingNumber`, `meetingDate`, `actionNumber`, `actionOwner`, `statusName`, `priority` (their word), `dueDate`, `receivedDate`, `text` (plain, line breaks `\n`), and the form's suggestions: `suggestedTitle` (the text's first line, cut at a word with "…" above 255; "Committee action &lt;n&gt;" when empty), `suggestedDescription` (cut so that it and "[n more characters are in the committees system.]" fit 5,000; `descriptionCut`), `suggestedPriority` (their word when it is one of ours, any case; else none), `sourceReference` |
| GET | `/api/committee-inbox/count` | `{ count, available }` — the open rows |
| GET | `/api/committee-inbox/targets/workspaces` | The workspaces where the caller may create a standalone action item **and** is in the assignee pool (Q3) — `ICreateTargetsService.GetWorkspaceTargetsAsync(ActionItem, …, CreateTargetAssignee.Caller)` |
| GET | `/api/committee-inbox/targets/projects?search=&page=&pageSize=` | The projects likewise (the pool of the project's own assignee list); 400 for a too-long search |
| GET | `/api/committee-inbox/targets/projects/{projectId}/milestones` | A project target's milestones; 404 with the targets service's text for any other project |
| GET | `/api/committee-inbox/targets/assignees?workspaceId=\|projectId=` | The place's assignee pool (`AssignableUserDto[]`); 400 neither / both, 404 a place that is not a target |
| POST | `/api/committee-inbox/{inboxId}/convert` | Body `CommitteeInboxConvertDto`: `workspaceId` or `projectId` (+ `milestoneId`), `title` (required, ≤ 255), `description` (≤ 5,000), `startDate`, `dueDate` (required), `priority` (required), `assigneeIds`, `tags`. **The caller is always an assignee**; the others must be in the place's pool (400 `AssigneeNotInPool`). `PrepareConversionAsync` builds **the web route's `ActionItemCreateDto`** — source **Meeting** (Q6), reference "&lt;committee code&gt;, Meeting &lt;n&gt;, Action &lt;n&gt;" (≤ 200), source date = the meeting date unless it is after today in the workspace calendar's time zone — and the controller runs the web route's model validation on it (`TryValidateModel`); `ConvertAsync` then, **in one SQL Server transaction**: claims the row (`IsRead` = 1, `ReadDate` = `SYSDATETIME()`, only while open), calls **`IActionItemService.CreateAsync`** (the web route's create, as the caller), appends `KUMMAND_ACTION_ID=<item id>;CODE=<ACT-…>;BY=<user id>;AT=<yyyy-MM-ddTHH:mm:ssZ>`. 201 (`Location` = the action item) with `{ inboxId, actionItem }` (the web route's `ActionItemResponseDto`). A refusal carries the web route's status and body — 400 `NonWorkingDateException` / `TagRuleException` / `ActionSourceRuleException` (`ApiResponse.Fail`), 503 `TagsUnavailableException`, the rest through the middleware — and **leaves the row exactly as it was** (the claim rolls back). 404 not the caller's row, **409** already converted / dismissed / read (`CommitteeInboxHandledException`, with the reason), 503 the table cannot be read |
| POST | `/api/committee-inbox/{inboxId}/dismiss` | Optional body `{ reason }` (≤ 200; one line: line breaks and control characters removed, spaces collapsed). One UPDATE: `IsRead`, `ReadDate`, the line `KUMMAND_DISMISSED;BY=<user id>;AT=<UTC>;REASON=<reason>`. 204; 404 / 409 / 503 as above; 400 a longer reason |
| GET | `/api/action-items/{id}/committee-origin` | `ActionItems.View`. For an item converted from the inbox: `CommitteeOriginDto` (`actionItemId`, `committeeActionId`, `committeeCode`, `committeeName`, `meetingNumber`, `meetingDate`, `actionNumber`). The item is read through its own query filters; the row is found by the converted line in the notes (a scan — section 21 of status.md). **One 404** (`NoOrigin`) for every other case: a manual item, a Meeting item made on the web, an unknown or hidden id, the table unreadable |

**Their table, our writes.** The entity is mapped **excluded from migrations**; the application reads it through
`IAppDbContext.CommitteeInbox` (no tracking) and writes to it **only through `ICommitteeInboxWriter`** (Infrastructure
`CommitteeInboxWriter`, scoped): `TryClaimAsync` (`ClaimSql`), `CompleteConversionAsync` (`CompleteSql`), `TryDismissAsync` (`DismissSql`) —
three UPDATE statements that set `IsRead`, `ReadDate` (`SYSDATETIME()`: the server's local time, as their `SentDate`) and `Notes` (the line
appended after CRLF; earlier notes kept), each `WHERE [InboxId] = @id` and the open condition; no INSERT, DELETE or other column. Of two
converts or dismisses of the same row exactly one passes the claim; the other gets 409 and creates nothing. On the InMemory test provider the
writer checks and writes through the tracked entity. **`ICommitteeInboxSchemaState`** (Infrastructure `CommitteeInboxSchemaState`,
singleton) asks `INFORMATION_SCHEMA` whether the table and every mapped column exist, kept for one minute either way (their table can
change without us); while it answers no: the list is empty with `available: false`, the count 0, convert and dismiss 503 (`Unavailable`),
the origin 404, the targets work; a warning names what is missing. Log lines: the row id, the item id and the user id — nothing of the
committee's text. No notification of its own (the create sends the web route's).

**`ICreateTargetsService` (O-1) and CM-1.** The places come from O-1's service, not a copy: the new optional parameter
`CreateTargetAssignee` (`Anyone` = O-1's answer, the default the add-in uses; `Caller` = only places whose assignee pool — the list the web
forms offer — holds the caller, action items only: 400 `CallerAssigneeActionItemsOnly` for a project target list) on its four methods; a place
left out is answered like any other place that is not a target (the same 404 text). The add-in's answers are unchanged byte for byte (live
comparison of the CM-1 API with the HEAD API, see status.md).

Rules: `CommitteeInboxRules` (`Features/CommitteeInbox`: whose row, open, the notes lines, `AppendNotes`, `CleanReason`, `CleanText`,
`SuggestedTitle`, `SuggestedDescription`, `SuggestedPriority`, `SourceReference`, `SourceDate`, the texts); services `ICommitteeInboxService` /
`CommitteeInboxService` (`GetMineAsync`, `CountMineAsync`, `GetOriginAsync`, `PrepareConversionAsync`, `ConvertAsync`, `DismissAsync`).
Tests: `CommitteeInboxRulesTests` (each rule, the query / function twins on the same rows, the limits equal the DTOs' and the source rule's,
the writer's SQL), `CommitteeInboxSchemaTests` (table, key, column types, no FK, excluded from migrations, no pending model change, neither the
create script nor the migrations script names the table), `CommitteeInboxIntegrationTests` (whose rows; the item equals the web route's;
second convert / dismiss 409 with one item; refusals leave the row; places ⊆ the add-in's; a private or closed project answered as a made-up
id; dismiss; origin; 401 / 403), `CommitteeInboxUnavailableIntegrationTests` (the table missing), `CommitteeInboxLocalDbTests` (WO-2026-15 HK-2; LocalDB at
compatibility level 130 like `ChatbotViewsTests`, on a copy of their table's definition — CM-1's checks the InMemory host cannot
make: the claim's answer (a row that is not open is refused and nothing is created), the transaction (a refused create rolls the
claim and its own write back; two converts at once — the second waits, then 409, one item), the writer's lines and `ReadDate`, and
`CommitteeInboxSchemaState` on SQL Server (table, a missing column, rechecked once a minute)).

### DashboardController (`/api/dashboard`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/kpis` | High-level KPI metrics, organisation-wide. `overdueCount` = `ActionItemRules.IsOverdue` (2026-12-06; was: stored status Overdue). Policy **`Reports.View`** (the Reports page calls it; WO-2026-11 D-1 step 2 — was `Dashboard.View`) |
| GET | `/management` | Full management dashboard (KPIs, status, workload, at-risk, activity), organisation-wide. Overdue figures follow `ActionItemRules`; the at-risk list holds open items only (2026-12-06; was: anything not Done). Policy **`ManagementDashboard.View`** (the `/management` page; D-1 step 2 — was `Dashboard.View`) |
| GET | `/team-workload` | Per-user workload stats, organisation-wide; `overdueCount` per person = `ActionItemRules.OverduePredicate` (2026-12-06). Policy **`ManagementDashboard.View`** (no screen calls it; D-1 step 2 — had none) |
| GET | `/status-breakdown` | Action items grouped by status, organisation-wide. Policy **`Reports.View`** (the Reports page; D-1 step 2 — had none) |
| GET | `/my-actions` | Caller's own assignments for the Overview charts: totals plus slices by status, by priority (open only) and by due window (open only). Policy `Dashboard.View` |
| GET | `/team-activity` | Per-person action-item counts (total, open, in progress, completed, overdue) across visible workspaces, busiest first. Policy `Dashboard.View` |
| GET | `/action-items` | Action-item performance: totals, completion / on-time rates, slices by status / priority / due window / age, 8-week created-vs-completed trend, top workspaces, team. Policy `Dashboard.View` |
| GET | `/projects` | Every visible project as a row with progress, health, action-item and milestone counts, plus portfolio totals and late / upcoming milestones. Policy `Dashboard.View` |
| GET | `/strategy?year=` | Plans, objectives and KPIs in strategic scope with KPI achievement for the year (default: current), rolled up to objectives and plans, plus linked strategic projects. Policy `StrategicPlans.View` |

Since WO-2026-11 D-3 step 2 the app's dashboard pages read `/api/dashboards/{id}/data`; `/my-actions`, `/team-activity`, `/action-items`, `/projects` and `/strategy` stay as they are — the widget parity tests compare every widget with them — but no screen calls them.

WO-2026-11 P-2: the analytics endpoints also count the projects where the caller is lead PM, sponsor or a project member (and their action items) — nothing else of those projects' workspaces; `DashboardRules` is unchanged. The filter-only endpoints follow the query filters, which let those projects through. The first four endpoints rely only on the global query filters (organisation-wide), so since WO-2026-11 D-1 step 2 each needs the permission of the screen that calls it (production 2026-12-02: nobody holds `ManagementDashboard.View`; `Reports.View` is held by the Workspace Admin role, 2 active users; no user overrides). `DashboardOrganisationEndpointsPolicyTests` pins the four policies. The five analytics endpoints (`IDashboardAnalyticsService`) are additionally scoped to the caller: action items and projects by `IWorkspaceAccessResolver`, strategy by `IStrategicScopeService`; `/my-actions` is everything assigned to the caller regardless of workspace. Archived plans are excluded from `/strategy`. Each query is a plain filter + column projection, aggregated in memory with the rules in `Features/Dashboard/DashboardRules.cs`:

- `ActionItemRules` (WO-2026-12 F-5 added members only) — `DaysOverdue(status, due, today)` (whole days past the planned end of an overdue item, else 0), `IsOverdueByAtLeast(…, days)`, `DaysToClose(status, createdAt, actualEnd, reliableFrom)` (Done, judged as on-time / late: creation → actual end, never below 0) with `CountsForDaysToClose`, the office ageing windows `OfficeAgeBucket` (open items by days since creation: `0-7` / `8-30` / `31-60` / `60+`; the existing age windows unchanged) and `IsExtensionRequest` (a pending, live date-change request to a later planned end) — each also as a predicate (`OverdueByAtLeastPredicate`, `DaysToClosePredicate`, `OfficeAgeBucketPredicate`, `ExtensionRequestPredicate` / `HasExtensionRequestPredicate`); `F5ActionItemRulesTests` compares each pair over a status × date matrix. Nothing reads them yet (F-6 / W-1). `OfficeActionRules` + the `OfficeScope` record (F-5) — see "Office actions" under ActionItemsController.
- `ActionItemRules` — *open* (To Do / In Progress / In Review / Overdue), *overdue* (open and flagged Overdue **or** past its due date), due windows (`overdue` / `next7` / `next30` / `later`) and age windows (`0-7` / `8-30` / `31-90` / `90+`). Each rule exists as an in-memory function and as an `Expression` used by the list filter — `DashboardAnalyticsServiceTests` asserts they agree.
- `ProjectRules` — progress (share of action items done; falls back to mean milestone completion; Completed = 100) and health (Delayed = active past planned end; At risk = active with overdue action items or late milestones; else On track).
- `ProjectRules.TimeCompletion` (WO-2026-15 PC-1) — **Completion**: the share of the planned window (planned start … planned end) that has passed, in working days of the project's own workspace calendar, up to and including yesterday (today's UTC date; `PortfolioRules.WindowPercent` — not a second copy), 0 before the start, 100 after the end; Completed = 100, Draft / Pending Approval = 0, On Hold / Cancelled = the formula; one decimal. It measures time, not work: screens show it beside **Actions done** = `Progress` / the stats' `completionRate` (names and values unchanged). `ProjectTimeCompletion` (`Features/Projects`) works it out for a list, each workspace's calendar resolved once. Fields: `timeCompletion` on every project response (`ProjectService.GetAllAsync` / `GetByIdAsync`, so also POST / PUT answers), on the dashboards' `ProjectRowDto` and on the portfolio's `PortfolioProjectRow.TimeCompletion`. Not used by RAG, variance or planned %, never compared with planned % (WO-2026-12 AM-11), not recorded in `ProjectSnapshots`
- `KpiAchievement` — direction-aware achievement % (now also used by `KpiActualService`) and health bands (≥ 90 on track, ≥ 60 at risk, below off track, none = no data).
- `RiskRules` (WO-2026-11 D-2) — *active* risk = every status but Closed (in memory and as a predicate), the rating order Critical → Low, *overdue* = active and past its due date. Used only by the risk widgets.
- `BaselineRules` (WO-2026-11 D-2) — the behind-baseline widget: *under way* = Active or On Hold, *open milestone* = not Completed / Cancelled, *slip* = calendar days the planned end lies after the baseline end (`ProjectBaseline.VarianceDays`), *behind* = slip > 0.
- `KpiCountRules` (WO-2026-11 D-5) — the two rules `GetStrategyAsync` already counted by, named so the KPI drill level lists the same rows: a target of the year counts when it has a value; an actual counts when Approved and its achievement can be worked out. No figure changed.
- `StaffPerformanceRules` (WO-2026-11 D-5) — the staff widgets, per person over the items they are assigned to (`ActionItemAssignees`; a shared item counts in full for each, sub-item assignments not at all) inside the widget's scope. *Period* = the last N UTC days ending today (from = today − (N − 1)). *Assigned* = planned end in the period, Deferred and Cancelled left out. *Completed* = Done with an actual end on or after the period's first day (no upper bound — an actual end is never after today); Done without an actual end is in no period (`noActualEndItems`). *Judged* = completed with an actual end on or after `Dashboards:StaffPerformance:ActualDatesReliableFrom` — earlier ones are the A-1 backfill (last-edited day), counted as completed but not judged (`notJudged`). *On time* / *late* = judged, actual end not after / after the planned end **by date** (the due day is on time). *On-time %* = on time ÷ judged (null without any), *average days late* over the late ones, *overdue now* = `ActionItemRules.IsOverdue`, *open* = `ActionItemRules.IsOpen` (no period). Each rule exists as a function and as a predicate (`MeasurePredicate`, items with an assignee); the drill-down lists use the predicates.
- `PortfolioWidgetRules` (WO-2026-12 W-1) — the portfolio widgets' own rules over the F-6 rows: the `portfolio.stats` tile values; milestones on time against the **baseline** due day in the period (`IsBaselineDueIn`, `IsOnTimeAgainstBaseline`; no baseline = not counted); **`DoneVsPlan` (AM-11): Actions done (`ProjectRules.Progress`) against the planned % over the projects with a baseline — never `TimeCompletion`**; `IsBehindSchedule` / `DaysBehind` (variance > 0); `HighRisks` (High + Critical); attention — `NeedsAttention`, `AttentionOrder` (Red first, then most behind), `RuleWords` / `Issue` / `Ask` with their sources; `IsUpcomingGate` (gate or key, never General, open, overdue until done or before today + days ahead); office actions — `IsDueThisWeek` (= `DueNext7`), `IsClosedOnTime` / `IsClosedLate` (the D-5 `onTime` / `late` measures, so the drill-down lists the same rows); `DepartmentTrend` / `TrendLabel` (worse when red projects or working days behind grew since the previous snapshot, none without one). Tests `PortfolioWidgetRulesTests`
- `DepartmentViewRules` (WO-2026-12 W-2) — the department view widgets' rules over the same F-6 rows: `IsListed` (the project table: a RAG status — Active, On Hold — and Draft / Pending Approval only with `includeDraft`; Completed and Cancelled never), `RagRank` and `Sort` (`sortBy` `rag` — Red, Amber, Green, none, then most working days behind —, `variance` (no baseline last), `plannedEnd`, `lastUpdate` (never updated first), `code`, `name`; ties by code, then id — one order on every request; `variance` is also the chart's order), `PageSize*`, `MonthRange` (the first day `monthsBack` months before today's month … the last day `monthsAhead` months after it), `IsPastBaseline` (planned end a later day than the baseline end; no baseline = false), `Overlaps`, `MostUrgentFirst` (open office actions, most days overdue first — `ActionItemRules.DaysOverdue` —, then planned end, creation, id). **AM-11:** "Actions done / plan" compares Actions done with the planned %; `TimeCompletion` is only the table's own column. Tests `DepartmentViewRulesTests`
- `ProjectWidgetRules` (WO-2026-12 W-3, `Features/Dashboard/ProjectWidgetRules.cs`) — the project drill-down widgets' own rules: which project (`ProjectState`: `Shown`, `ChooseProject` — no `projectId` —, `ProjectUnavailable` — not in the office's rows the viewer sees, one answer for hidden, outside the office and made-up, "This project is not available to you."); `Forecast` (the forecast finish against the baseline in working days — **a Completed project's actual end**, AM-8); `IsListed` (milestones, `keyOnly` = gates and key milestones); `WeekEndings` / `HistoryStartsNote` (the history's weeks, the F-7 week ending; "History starts <date>" when the first recorded week is later than the window's start or nothing is recorded); `IsMine` (decision owner); `KindListed` (risk kinds); `StaleDays` (the F-2 stale rule's reference). The setting option values (`Button*`, `Tile*`, `Kind*`, `Lines*`). Tests `ProjectWidgetRulesTests`
- `OfficeTrackerRules` (WO-2026-12 W-4, `Features/Dashboard/OfficeTrackerRules.cs`) — the office action tracker widgets' own rules; **which items are office actions is never restated here** (`IOfficeScopeService` / `OfficeActionRules`, AM-2, AM-9): the tiles and their targets (`OnTimeTarget*` 0–100, default 80; `DaysTarget*` 1–365, default 14; `AverageDaysToClose`, `MeetsOnTimeTarget` — at least the target —, `MeetsDaysTarget` — at most), the source order (`SourceOrder`: Meeting, E-mail, Manual, Project milestone) and `CountsForSource` (`count` open / created in the period), the weeks of closed per week (`WeekStart` — Monday, UTC —, `WeekStarts`, `IsInWeek`, `ClosureOf`: on time / late by the D-5 measures through `PortfolioWidgetRules.IsClosedOnTime` / `IsClosedLate`, else `IsNotJudgedClosure`), `OwnersFirst` (most open, most overdue, name, id), the tracker's views, page size and `BoardStatuses`, and the list measures `extensionRequest` / `daysToClose` / `created` (`MeasurePredicate` — each the predicate of the function named on its constant; change both together). Tests `OfficeTrackerRulesTests`
- `RoadmapRules` (WO-2026-12 W-5, `Features/Dashboard/RoadmapRules.cs`) — the roadmap widgets' rules over the same F-6 rows: `IsOnRoadmap` (a RAG status — Active, On Hold), `InPlanOrder` (planned start, end, code, id), `IsMarked` (a gate or key milestone, never the General one, not Cancelled, due in the range), `GroupOf` / `Ordered` (department in the office's order, "Other" last; type Strategic first; workspace; none), `Threshold` (the widget's own from 1, else the system's) / `IsOver` (more than it) / `CountsForLoad` / `LoadCells` (a cell's ids = its figure). The watch-list's rules, each returning structured `Finding`s (rule, severity, day, department, from / to, count, limit, project and milestone ids, period, dependency, slack): `PeakMonths` (a department month above the threshold, with a Freeze period starting within 14 days after), `TightDependencies` (`IsLive` predecessor, successor from today to the horizon, `IsTight` = slack under `slackDays`; a conflict High), `GateClusters` (`IsWatchedGate`; two or more gates of a department within 14 days), `DepartmentLoad` (`CountsForDepartmentLoad` = Active; more than `maxProjects` under way in a quarter, `QuartersOf`), `GatesInFreeze` (High), `Ordered` (High first, day, rule, department, first record). The setting option values (`Zoom*`, `Group*`, `Rule*`). Tests `RoadmapRulesTests`
- `RoadmapScenarioRules` (WO-2026-12 W-7, `Features/Dashboard/RoadmapScenarioRules.cs`) — the scenario's rules: `GanttKey` (the one widget that runs it), `KeyPrefix` (the widgets an answer recomputes), `MaxMoves` 200, `Validate` (one record per move, a date, each record once), `CanMoveProject` (on the roadmap: Active, On Hold), `CanMoveMilestone` (a gate or key milestone, not General, not Cancelled), `Place` (the requested day inside the roadmap's months on a working day — the nearest earlier one, else the next; client copy `roadmap-scenario.util.ts` — change both together), `SignedWorkingDays` (how far a milestone's due day moved, so its start follows)
- `PortfolioScenario` (WO-2026-12 W-7, `Features/Dashboards/Portfolio/PortfolioScenario.cs`) — `Apply(live, moves, calendars, range)` returns a **copy** of the request's `PortfolioData` with the moves applied; the live rows are never changed. A moved project's end → variance, finish variance, health, RAG, Completion; a moved milestone → its dates, variance and forecast, and its project's milestone counts, next milestone, health and RAG — by the rules the source uses (`PortfolioRules`, `ProjectRules`, the project's own calendar, the day the figures describe). The department roll-up and the project picker keep live figures. Nothing is kept, cached, snapshotted or written. **`PortfolioData`, `PortfolioProjectRow` and `PortfolioMilestoneRow` are records only for `with`: `Equals` / `GetHashCode` / `ToString` are a class's (by reference), so nothing that compares, groups or keys by them changed** — keep it so

The dashboard scope is written once, in `Features/Dashboard/DashboardNarrowing.cs` (WO-2026-11 D-2): `InDashboardScope(workspaceIds, roleProjectIds)` is today's rule (resolver workspaces, null = no restriction, plus project-role projects) and `NarrowedTo(DashboardNarrowing?)` applies a dashboard link on top (null = nothing changes). Every `IDashboardAnalyticsService` method now has an overload taking a `DashboardNarrowing` (`GetActionItemsAsync` also the trend's length); the methods the endpoints call delegate to it with none, so the endpoints run the same code as before (`DashboardAnalyticsServiceTests` unchanged and green). `/strategy` narrows only its project parts.

### DashboardsController (`/api/dashboards`) — WO-2026-11 D-1
Dashboard definitions as the signed-in user sees them. **An assignment decides what is shown, never what data can be read.** The
`/api/dashboard/…` endpoints above are unchanged.

| Method | Endpoint | Policy | Description |
|--------|----------|--------|-------------|
| GET | `/mine` | `Dashboard.View` | The caller's active, live dashboards — assigned to them directly, through a live group, through a role or to everyone — each once with `assignedVia` (`user` / `group` / `role` / `everyone`), ordered User → Group → Role and Everyone, then `sortOrder`, then name; since D-3 each **with the widgets shown to the caller** (as `/{id}`). One without widgets has nothing for them: the client shows no tab for it and never opens it as the first one. Empty for an inactive user |
| GET | `/{id}` | `Dashboard.View` | One of them with only the widgets shown to the caller (`id`, `widgetKey`, `category`, `title` = override or catalogue title, `customTitle` = the override alone, `takesYear` = a strategy widget, `colSpan`, `sortOrder`, `settings`). **404** when it is not assigned to the caller, inactive or deleted |
| PUT | `/{id}/my-layout` | `Dashboard.View` | **WO-2026-15 DB-3.** Body `{ widgetIds }` (required, ≤ 100). Saves the caller's own widget order of one of their dashboards (system ones too) and answers the dashboard as `/{id}` then does (`ownOrder: true`). Only ids of widgets shown to the caller on it are kept — any other id is ignored exactly like a made-up one, never stored —; shown widgets left out follow in the standard order; the standard order itself removes the saved one. Changes nothing of the dashboard (its version, the widgets' `sortOrder`) or of anyone else's view. 400 (validation), 404 as `/{id}` |
| DELETE | `/{id}/my-layout` | `Dashboard.View` | **WO-2026-15 DB-3.** Reset to the standard order: removes the caller's order (if any) and answers the dashboard. 404 as `/{id}` |
| GET | `/widget-catalog` | `DashboardManagement.View` | The widget catalogue for the builder: `key`, `category`, `title`, `description`, `requiredPermission`, `defaultColSpan`, `settings[]` (`name`, `label`, `type`, `min`, `max`, `default`). WO-2026-12 F-6: `type` is `integer`, `boolean`, `choice` or `multiChoice`; an integer setting reads as before, the other types leave out `min` / `max` (`default` = true / false, an option value, or an array of option values) and the two choice types add `options[]` (`value`, `label`). No catalogue widget uses the new types yet, so the response is unchanged byte for byte |

**Each user's order (WO-2026-15 DB-3).** `/mine`, `/{id}` and `/{id}/data` list the widgets in the caller's saved order — saved ids first, a widget shown since at the end, one no longer shown skipped (`DashboardUserLayoutRules.Order`) — applied in `ResolveManyAsync` after every visibility rule and only for the request user; `ownOrder: true` then, left out otherwise. The builder's preview (`GetDashboardsForAsync`) keeps the standard order. The data scope of every widget is what it was.

**Resolution** (`DashboardViewerService`, pure rules in `DashboardAudience`): the request user must exist and be active; their role ids
(`AspNetUserRoles.RoleId`) and live group ids (`UserGroupMembers` joined to the filtered `UserGroups`) are matched against
`DashboardAssignments` — Role by `AspNetRoles.Id`, User by `AspNetUsers.Id`, Group by `UserGroups.Id`, and since D-3 **Everyone** (target id
always `*`): every active user, whatever their roles, so a role created later needs no assignment; it ranks with a role. A widget is shown when it is
visible, its key is in the catalogue, its audience matches (no rows = everyone who sees the dashboard; rows that all name a deleted role,
an inactive user or a deleted group = nobody) and the caller holds its required permission (`IEffectivePermissionService` — role grants and
user overrides, as the policies).

**Data scope for D-2** — `IDashboardViewerService.GetScopeAsync(dashboardId, widgetId?)` → `DashboardDataScope { WorkspaceIds, ProjectIds }`
(404 for a dashboard or widget not shown to the caller):
- links = the dashboard's `DashboardWorkspaces` (when any) ∩ the widget's `DashboardWidgetWorkspaces` (when any) — `DashboardScopeRules.Links`;
- **no links**: `WorkspaceIds` = exactly what `IWorkspaceAccessResolver.GetVisibleWorkspaceIdsAsync` returns (null = unrestricted stays null, so D-2 can run today's queries unchanged);
- **links**: `WorkspaceIds` = links ∩ the caller's workspaces ∩ the workspace-level rule (`DashboardWorkspaceAccess.VisibleAsync`: a private workspace only for its admins and members) — possibly empty, never null;
- `ProjectIds` = the caller's project-role projects (`GetProjectRoleProjectIdsAsync`, through the Project query filter) whose workspace `WorkspaceIds` does not already cover, and — with links — whose workspace is linked;
- never wider than the caller's own access (`WorkspaceIds` ⊆ resolver, `ProjectIds` ⊆ project-role projects); never names anything. Link rows are read
  straight from their tables — no join to `Workspace`, whose filter would drop a private link and turn "linked only to it" into "no links".
- `DashboardDataScope.IsLinked` (D-2) says whether any link applied: without one the widget data runs today's queries unchanged — also for a restricted user, whose `WorkspaceIds` is their own list.

#### Widget data — WO-2026-11 D-2 step 1

| Method | Endpoint | Policy | Description |
|--------|----------|--------|-------------|
| GET | `/{id}/data?year=&workspaceId=` | `Dashboard.View` | `DashboardDataDto { dashboardId, year, widgets[], workspaces[] }` — every widget shown to the caller, in sort order, each `WidgetDataDto { widgetId, widgetKey, settings, data, note, failed }`. Each source is computed once per scope (`year` default: the current year). D-3: a widget whose data cannot be loaded comes back with `failed: true` and `data: null`, the others are unaffected (logged; a failing source is asked once); `workspaces` (`id`, `title`) are the workspaces the dashboard covers for the caller — always the same list whatever is chosen, empty when only strategy widgets are shown |
| GET | `/{id}/widgets/{widgetId}/data?year=&workspaceId=` | `Dashboard.View` | One widget's `WidgetDataDto`. **403** with "This widget needs the X permission." when its audience matches but the caller lacks its permission (the batch leaves such a widget out) |
| POST | `/{id}/widgets/{widgetId}/scenario` | `Dashboard.View` | **WO-2026-12 W-7.** Body `{ moves: [{ projectId | milestoneId, newDate }] }` (≤ 200, each record once — `RoadmapScenarioRules.Validate`; 400 with the reason) and the query values of `/data` (`workspaceId`, `departmentId`, `projectId`, `projectType`, `rag`, `period`). Only for a `roadmap.gantt` widget (400 "Only the portfolio roadmap runs a scenario."); 404 / 403 as the widget's data route. Answers `RoadmapScenarioDto` (`dashboardId`, `widgetId`, `computedAt`, `widgets` — every **roadmap** widget shown on the dashboard, each a `WidgetDataDto` computed like `/data` on a copy of the office's rows with the moves applied). **Writes nothing**, `Cache-Control: no-store`, needs no edit right; a move naming a project or milestone not on the caller's roadmap is ignored like a made-up id; each move lands inside the roadmap's months on a working day of the project's calendar (`Place`). The gantt's data carries `scenario` (`RoadmapScenarioBlock`: `applied` — the moves taken, `newDate`, a milestone's `newStartDate` —, `calendars` — each row's workspace calendar with its project ids); every other answer leaves it out |
| GET | `/{id}/widgets/{widgetId}/items` | `Dashboard.View` | The drill-down: `PagedResult<ActionItemResponseDto>` with the query of `GET /api/action-items` (`mine=true`: of `/my-actions`) under the widget's scope, set by the server (`WidgetScopeFilters.ApplyListScopeAsync`: resolver workspaces / the caller's assignments, project-role projects, the link on top, live items only). A query value can only narrow. `tagIds` needs `ActionItems.View` (403 with the reason), 503 while the tag tables are missing. **D-5:** `measure` = `assigned` / `completed` / `onTime` / `late` / `notJudged` / `noActualEnd` lists the items behind a staff figure (`StaffPerformanceRules.MeasurePredicate`) over the period **stored on the widget** and the configured reliable day — only for a widget with a `periodDays` setting, else 400 (`DashboardDrillRequestException`, the reason in `message`); an unknown name 400. `sortBy=statusDue` = status, then planned end, then id (stable paging, grouped by status). **WO-2026-12 W-4:** on the five office tracker widgets `measure` also takes `extensionRequest` (a pending extension request — `ActionItemRules.HasExtensionRequestPredicate`), `daysToClose` (the closures an average days to close is taken over — `ActionItemRules.DaysToClosePredicate`) and `created` (created in the period); their period is `periodDays`, or for `office.actions-closed-per-week` the first day of its `weeks` (`OfficeTrackerMeasures`) — every other widget answers exactly as before |
| GET | `/{id}/widgets/{widgetId}/items/status-counts` | `Dashboard.View` | **WO-2026-11 D-5.** The rows of `/items` for the same query (filters, `mine`, `measure`, `workspaceId`) counted per status: `[{ status, label, count }]` in status order, statuses with none left out — the group headers of a "by status" list. Same 400 / 403 / 404 / 503 as `/items` |
| GET | `/{id}/widgets/{widgetId}/projects/{projectId}/milestones?workspaceId=` | `Dashboard.View` + `Milestones.View` (403 with the reason) | **WO-2026-11 D-5.** `DrillProjectMilestonesDto` — a project row's milestones as its `milestonesTotal` counts them (live, not Cancelled), by planned due date, each with `actionCount` = the rows of `/items?projectId=&milestoneId=` for the same widget and `workspaceId` (`IActionItemService.CountByMilestoneAsync` on the list's own filter). 404 unless the project is in the widget's scope (query filters, resolver workspaces, project-role projects, then the links and the chosen workspace); 400 for a widget without project rows (not a project or strategy widget, or `projects.portfolio`). Milestone `status` is the enum name |
| GET | `/{id}/widgets/{widgetId}/kpis/{kpiId}/measures?year=&workspaceId=` | `Dashboard.View`; targets `KPIs.View`, actuals `KpiActuals.View` | **WO-2026-11 D-5.** (`workspaceId` since WO-2026-15 DB-2: the same plans in view as the widget's data, so the level equals the row it was opened from.) `DrillKpiMeasuresDto` — the targets and actuals a KPI row counted (`targetCount` / `actualCount`, `KpiCountRules`) for the year (default: current), via `IDashboardAnalyticsService.GetKpiMeasuresAsync` (the chain of `GetStrategyAsync`: plan in scope and not archived → objective → KPI). A list the caller may not open is `null` with `targetsNote` / `actualsNote`; neither permission = 403. 404 unless the KPI is among the caller's strategy figures; 400 for a widget that is not a strategy widget. `direction`, `periodType` are enum names |

**404** for a dashboard or widget not shown to the caller (not assigned, inactive, deleted, widget switched off, another audience, another dashboard's widget, unknown key). The rule of D-1 holds: the widget decides what is shown; the numbers come from the existing services under the caller's own access, narrowed by links (`WidgetDataService.NarrowingOf`: null without a link).

**A chosen workspace only narrows** (D-3): `workspaceId` is applied like one more link (`DashboardScopeRules.Links(…, chosen)`), after the dashboard's and the widget's links and the caller's own access — an unknown, hidden or unlinked workspace leaves nothing. `/items` applies the filter's `workspaceId` the same way, so a list equals the figure it was opened from. **Strategy figures follow too since WO-2026-15 DB-2** (this replaced WO-2026-11 D-2's decision 3a, "strategy narrows only its project parts"): when the widget is limited to workspaces, its plans in view = the caller's strategic scope (not archived) ∩ the plans linked (ST-1) to those workspaces — `WorkspaceStrategyLinks.PlanIdsLinkedToAsync`, workspaces through their own filter and seen at workspace level (a private workspace the caller cannot see, or reaches only through a project role, adds no plan); objectives, KPIs, plans and the KPI level follow it, strategic projects as before. Not limited = as before (Q10). None in the intersection: the data carries `noLinkedStrategy: true` and nothing else (Q11) — the field is left out unless the widget is limited, so an unlinked answer is byte for byte as before. It only narrows: never a plan outside the caller's scope.

**Providers** (`Features/Dashboards/Widgets/Providers`, one `IWidgetDataProvider` per key, registered by reflection; since D-5 every catalogue key has one — a key without one would answer `data: null`, `note` "This widget has no data yet."). **Sources** (`IWidgetSources`, one per scope and year, created by `IWidgetSourceFactory`, cached per request):

| Widgets | Source | Data |
|---------|--------|------|
| `actions.stats`, `.summary`, `.status`, `.by-priority`, `.by-due`, `.by-age`, `.by-workspace`, `staff.team-activity`, `staff.workload` | `GetActionItemsAsync(narrowing, 8)` — `/api/dashboard/action-items` | slices of `ActionItemsDashboardDto` under today's property names |
| `actions.created-vs-completed` | the same with the widget's `weeks` | `trend` |
| `actions.my-actions` | `GetMyActionsAsync(narrowing)` — `/api/dashboard/my-actions` | the whole DTO |
| `actions.recent` | `IActionItemService.GetAllAsync` as the Overview asks it (`createdAt` desc, `topN` items) | `PagedResult` |
| `actions.by-tag` | action items in scope joined to their tags (Tag query filter, same workspace only) | `tags[]` with total / open / completed / overdue (`ActionItemRules`) |
| `projects.stats`, `.health`, `.status`, `.type-split`, `.progress-bands`, `.health-by-workspace`, `.attention`, `.milestones` | `GetProjectsAsync(narrowing)` — `/api/dashboard/projects` | slices of `ProjectsDashboardDto` |
| `projects.by-classification` | the project rows + live classification of the project's own workspace | `groups[]` (health counts, `projectIds`; "Not classified" last) + `projects` |
| `projects.portfolio` | `IWorkspaceService.GetSummaryAsync` over the resolver's workspaces (∩ the link) — `/api/workspaces/summary` | the whole DTO |
| `projects.behind-baseline` | projects in scope + their baselined milestones (`BaselineRules`) | `projects[]`, `milestones[]` with `slipDays`, most first |
| `strategy.*` | `GetStrategyAsync(year, narrowing)` — `/api/dashboard/strategy` | `strategy.stats` the whole DTO, the others slices |
| `risks.by-rating`, `risks.top-open` | live risks of the projects in scope (`RiskRules.ActivePredicate`), highest score, then due date (since W-3 `RankedActiveRisksAsync`, the one ranking `project.risks-issues` reads too) | `total`, `byRating[]` (Critical → Low), `risks[]` |
| `staff.on-time-ranking`, `staff.scorecard` (D-5) | `GetStaffPerformanceAsync(narrowing, periodDays, reliableFrom)` — the action items in the widget's scope (as every action figure), per assignee; one computation per period | `StaffPerformanceDto`: `periodDays`, `periodStart`, `periodEnd`, `actualDatesReliableFrom`, `notJudgedItems`, `noActualEndItems`, `people[]` (`assigned`, `completed`, `onTime`, `late`, `notJudged`, `onTimeRate`, `avgDaysLate`, `overdue`, `maxDaysOverdue`, `open`). Ranking: people with a judged completion, highest on-time % first, then most judged, then name. Scorecard: everyone with a figure, most overdue first, then largest open workload, then name |
| `staff.overdue-by-person` (D-5) | the same source with the default period (overdue does not depend on it) | `people[]` with overdue items, most first, then the oldest, then name |
| `portfolio.stats` (W-1) | `PortfolioDataAsync` | `PortfolioStatsData`: `tiles` (the setting's order), active / strategic / operational, RAG counts, milestones on time against the baseline in the period (`PortfolioWidgetRules.IsOnTimeAgainstBaseline`), behind schedule / without baseline, `doneVsPlan` (`DoneVsPlan`, AM-11), milestones next 30 days / overdue, office actions open / overdue / due in 7 days, decisions pending / old, high risks; `projects[]` / `milestones[]` refs for the drill-downs |
| `portfolio.department-health` (W-1) | the same + `PreviousWeekAsync` (F-7 snapshots through `IProjectSnapshotReader`, the covered scope) | `columns`, `rows[]` per department (strategic / operational, RAG mix, done vs plan, milestones next 30 / overdue, office actions open / overdue, `trend` — `DepartmentTrend` over the same projects both weeks), `showOther` |
| `portfolio.attention` (W-1) | `PortfolioDataAsync` | `rows[]` Red (and Amber by `includeAmber`), `AttentionOrder`: issue (`Issue`: update headline › top risk › `RuleWords`) and ask (`Ask`: oldest pending decision › the update's ask) with their source, variance, stale flag |
| `office.actions-by-department` (W-1) | `PortfolioDataAsync` (`officeActions[]`) | per department and total: open, overdue, due in 7 days (`IsDueThisWeek` = `DueNext7`), closed on time / late over `periodDays` (`IsClosedOnTime` / `IsClosedLate` = the D-5 measures, `ActualDatesReliableFrom`), on-time %, ageing bars (`OfficeAgeBucket`) |
| `portfolio.type-split` (W-1) | `PortfolioDataAsync` | `groupBy` type or internal classification: projects, RAG mix, done vs plan, behind schedule, `projectIds` per row |
| `portfolio.upcoming-gates` (W-1) | `PortfolioDataAsync` (`milestones[]`) | `IsUpcomingGate` within `daysAhead` (overdue until done; `allMilestones`), forecast label, by planned due date |
| `portfolio.project-table` (W-2) | `PortfolioDataAsync` | `ProjectTableData`: `columns` (the setting's order), `sortBy`, `includeNotStarted`, `pageSize`, `rows[]` — every listed project (`DepartmentViewRules.IsListed`) in the `Sort` order, the client pages — with the project ref (RAG, Actions done, planned %, variance, planned end), status, PM, `timeCompletion` (its own optional column, AM-11), next milestone, open / overdue actions (`ActionItemRules` — what the project's `/items` with `openOnly` / `overdueOnly` lists), last status update, days since, stale; `total` |
| `portfolio.baseline-vs-forecast` (W-2) | `PortfolioDataAsync` | `BaselineForecastData`: `monthsBack` / `monthsAhead`, `rangeFrom` / `rangeTo` (`MonthRange`), `rows[]` — the `topN` projects with a RAG, most behind first — with baseline and planned start / end, `hasBaseline`, `pastBaseline`, `baselineInRange` / `forecastInRange`; `total`, `pastBaselineCount`, `withoutBaseline`, `projects[]` (every one counted, for "View all") |
| `office.actions-list` (W-2) | `PortfolioDataAsync` (`officeActions[]`) + `PortfolioItemsAsync` (titles and owners of the rows shown, the office list's own scope) | `rows[]` — the `topN` of `MostUrgentFirst`: title, action id, owner and the number of other owners, planned end, status, days overdue, project, department; `total` / `overdue` = the office's open / overdue actions (= its `/items` with `createdByOfficeOf` and `openOnly` / `overdueOnly`, and the `portfolio.stats` tile) |
| `project.header` (W-3) | `PortfolioDataAsync` (the row of the context's `projectId`) + `ProjectFactsAsync` (objective, flags from `IProjectAccessService`) | `ProjectHeaderData`: `projectState` / `projectMessage`, `project` (code, name, status, RAG, department), `buttons` (setting order), objective, planned / baseline end and variance, last status update, `isStale` / `staleDays`, `canRequestStatusUpdate`, `canManageItems` — no PM, sponsors, classification or dates of the page card (AM-8) |
| `project.stats` (W-3) | the same | `ProjectStatsData`: `tiles`, `actionsDone` / `plannedPercent` / `gapPoints` (`DoneVsPlan`, AM-11), `completion` (PC-1, its own tile), last update, forecast finish (`ProjectWidgetRules.Forecast`), milestones total / done / late / at risk, actions open / overdue, active risks / issues / high — the row set's figures |
| `project.milestones` (W-3) | `PortfolioDataAsync` (`milestones[]` of the project) | `ProjectMilestoneTableData`: `keyOnly`, `showPhase`, `hasBaseline`, `milestones[]` (phase, gate / key / General, status, % done, planned / baseline / actual dates, `addedAfterApproval`, forecast, `varianceWorkingDays` — none when added after approval) |
| `project.progress-history` (W-3) | `ProjectHistoryAsync` (`IProjectSnapshotReader.GetHistoryAsync`, covered scope) + the live row for the current week | `ProjectProgressHistoryData`: `weeks`, `from` / `to`, `historyStartsOn`, `points[]` per week ending (`recorded`, `live`, Actions done, planned %, RAG; a missing week stays missing) |
| `project.decisions` (W-3) | `PendingDecisionsAsync` (`DecisionRules`, the decision rights of `IProjectAccessService`) | `ProjectDecisionsData`: `onlyMine`, `acrossPortfolio` (no project chosen: every office project with a RAG — the projects `portfolio.stats`' Decisions pending sums), `total` / `old` / `overdue`, `decisions[]` oldest first (raised, days pending, impact if late, needed by, owner, `isMine`, `canDecide`) |
| `project.risks-issues` (W-3) | `ProjectRisksAsync` — `RankedActiveRisksAsync`, the `risks.top-open` ranking for one project | `ProjectRisksIssuesData`: `kinds`, `total`, `risks` / `issues`, `rows[]` (the risk row + `kind`, `mitigation`); `topN` applied by the client |
| `project.latest-status` (W-3) | `ProjectFactsAsync` (the last **submitted** update — never a draft — and the last request) | `ProjectLatestStatusData`: `lines`, update id, report date, submitted at, author, Done / Next / Blockers, headline issue, ask of sponsor, `isWatched`, stale, last request at / by |
| `office.actions-stats` (W-4) | `PortfolioDataAsync` (`officeActions[]`) + `OfficeActionFactsAsync` | `OfficeActionsStatsData`: `tiles`, `periodDays` / `periodStart`, `onTimeTarget` / `daysTarget`, `open`, `overdue` / `overduePercent`, `dueThisWeek`, `closedOnTime` / `closedLate` / `onTimePercent` / `onTimeMeetsTarget`, `daysToCloseCount` / `averageDaysToClose` / `daysMeetsTarget`, `extensionRequests`, `judgedFrom` |
| `office.actions-tracker` (W-4) | the same | `OfficeActionsTrackerData`: the settings (`defaultView`, `columns`, `pageSize`, `showNewAction`, `showExport`), `total` / `open` / `overdue`, `owners[]` (the owner filter: every assignee of an office action, by name), `items[]` — per office action only what the list lacks: department, days overdue, last submitted update, extension request. **The rows themselves come from the widget's `/items`** |
| `office.actions-by-owner` (W-4) | the same | `OfficeActionsByOwnerData`: the `topN` owners (`OwnersFirst`) with department (most of their open office actions) and how many other departments, open, overdue; `ownerCount`, `openActions` (each once), `maxOpen` |
| `office.actions-by-source` (W-4) | the same | `OfficeActionsBySourceData`: `count`, `periodDays` / `periodStart`, `bars[]` (the four sources always, `sourceCode` = the list's `source`), `total` |
| `office.actions-closed-per-week` (W-4) | `PortfolioDataAsync` (`officeActions[]`) | `OfficeActionsClosedPerWeekData`: `weeks`, `rows[]` (Monday–Sunday, oldest first, the last one the current week: on time / late / not judged), totals, `judgedFrom` |
| `roadmap.gantt` (W-5) | `PortfolioDataAsync` (rows with a RAG, their marked milestones) + `RoadmapDependenciesAsync` (both ends rows, `ProjectDependency` query filter) + `RoadmapPeriodsAsync` (active periods of the rows' calendars in the range) | `RoadmapGanttData`: `zoom`, `groupBy`, the four switches, `monthsBack` / `monthsAhead`, `rangeFrom` / `rangeTo` (`MonthRange`), `groups[]` (key, label, `departmentKey`, count, green / amber / red, `rows[]`: project ref — `actionsDone` is the fill —, planned dates, `hasBaseline`, baseline dates while `showBaseline`, `inRange`, `milestones[]` while `showGates`), `total`, `dependencies[]` (ends with project / milestone and day, `slackWorkingDays` on the successor's calendar, `isConflict`), `periods[]` (name, days, kind) |
| `roadmap.load-by-month` (W-5) | `PortfolioDataAsync` (milestones of the rows, `CountsForLoad`) | `RoadmapLoadData`: `threshold`, `usesSystemThreshold`, `allMilestones`, `rangeFrom` / `rangeTo` (this month and the five after), `months[]` (total, `isOver` = a peak cell in it, `milestoneIds`), `rows[]` per department with a roadmap project (`cells[]`: count, `isOver`, `milestoneIds`; total), `total`, `milestones[]` (milestone refs, the drawer's rows) |
| `roadmap.watch-list` (W-5) | the same + `RoadmapDependenciesAsync` + `RoadmapPeriodsAsync` (from today to 14 days after the horizon) | `RoadmapWatchListData`: `rules`, `slackDays`, `maxProjects`, `threshold`, `usesSystemThreshold`, `maxFindings`, `horizonFrom` / `horizonTo`, `findings[]` (`rule`, `severity` high / watch, `date`, department key and name, `from` / `to`, `count`, `limit`, `projects[]` / `milestones[]` refs, `period`, `dependency`) — `maxFindings` of them, `total` all |

Settings come from the stored `ConfigJson` (`WidgetSettingValues.Int`, and since WO-2026-12 F-6 `Bool` / `Choice` / `Choices`; an unknown setting name or the wrong type is a programming error; a stored value no longer valid reads as the default — `WidgetSettings.Problem`). **Setting types (F-6):** `WidgetSettingDefinition.Switch` (Boolean), `OneOf` (Choice: one option value, exact case), `SomeOf` (MultiChoice: an array of option values, at least one, each once, stored in the order given); the definition save refuses anything else with 400 naming the setting.

**Portfolio source (WO-2026-12 F-6)** — `IPortfolioSource.ComputeAsync(covered, office, period, filter)` (F-8 added `filter`) (`Features/Dashboards/Portfolio/PortfolioSource.cs`), read only through `IWidgetSources.PortfolioDataAsync(period)` by a provider marked **`IPortfolioWidgetProvider`** — since WO-2026-12 W-1 the six portfolio widgets, since W-2 the three department view widgets, since W-3 also the seven project widgets, since W-5 the three roadmap widgets (table below); any other provider asking for it gets an `InvalidOperationException`. Such a provider gets a `PortfolioInput`: the widget's **covered** scope (its links without the chosen workspace — the chosen workspace picks the office instead) and the request's `PortfolioOfficeChoice`, and its own pool of sources (pool key `…#portfolio:<covered>`), so a dashboard without portfolio widgets runs exactly the queries it ran before. **Office (R1):** the dashboard's `OfficeWorkspaceId` › the `workspaceId` chosen › the only workspace offered; `PortfolioData.State` `Ready`, `ChooseWorkspace` (several offered, none chosen), `NoWorkspace`, `WorkspaceUnavailable` (pinned / chosen but hidden or unknown — one answer for both; since W-1 also a chosen workspace the dashboard does not offer — `PortfolioOfficeChoice.Decide`, DB-1's rule; the pin is not checked against the offered list), each with its `message`; decided once per request, the offered list read only when needed. **Scope:** `IOfficeScopeService.ResolveAsync` (AM-1: the office workspace, the workspaces under its org unit, the projects whose owner org unit lies there) ∩ the viewer's access (query filters, `IWorkspaceAccessResolver`, project roles — `InDashboardScope`) ∩ the covered links. **`PortfolioData`:** `office`, `asOf`, `computedAt`, `periodFrom` / `periodTo` (the current calendar quarter unless the F-8 `period` says otherwise), the system thresholds, `projects[]` (`PortfolioProjectRow`: identity, type, internal classification (own workspace's, live), department, owner org unit, PM, status, priority, health (`ProjectRules.Health`), `ragHealth`, `rag` and the thresholds it used (`usesWorkspaceThresholds`), % complete (Actions done — `ProjectRules.Progress`, what every "vs plan" compares), `timeCompletion` (PC-1, shown beside it, never compared with plan), planned %, planned / baseline / actual dates, `varianceWorkingDays`, `finishVarianceWorkingDays`, `nextMilestone`, milestone counts (total, done, late, at risk, due soon, due / on time in the period, gates, key), actions and office actions open / overdue (`ActionItemRules`, `OfficeActionRules`), active risks / issues and by rating (`RiskRules`), decisions pending / old / overdue and the oldest (`DecisionRules`), the last submitted status update (date, report date, headline issue, ask of sponsor), since W-1 `topRisk` (the highest-scored active risk or issue, `risks.top-open`'s order) and `oldestPendingDecision`, `daysSinceStatusUpdate`, `isStale` (`StatusUpdateRules`), `trend` (none until F-7); ordered Red, Amber, Green, no RAG, then planned end, code), `departments[]` (each child org unit of the office's root by name, then "Other" when it has projects or office actions; figures over projects under way; the head's name), `milestones[]` (forecast status and label), `officeActions[]`. **Risks, milestones, decisions and updates are counted only for live projects of the row set** — a deleted project's live risks never count. Working days come from each project's own workspace calendar. A workspace without an org unit: its own projects, no departments, `message` "This workspace has no org unit yet."

#### Dashboard context — WO-2026-12 F-8 step 1

**Query values** on `/{id}/data` and `/{id}/widgets/{widgetId}/data`: `departmentId` (a department tab's key: a unit id or `other`), `projectId`, `projectType` (`Strategic` / `Operational`, any case), `rag` (`Red` / `Amber` / `Green`, any case), `period` (`thisMonth` / `thisQuarter` / `thisYear` or `yyyy-MM-dd..yyyy-MM-dd`, both days included, whole UTC days, at most 3 years; none = this quarter). On `/items` and `/items/status-counts` the same without `projectId` — there `projectId` stays the list filter. A value that is not one → **400** with the reason (`DashboardContextRequestException`) on all four routes, whatever the widget. **They narrow only portfolio widgets** (`IPortfolioWidgetProvider` — none in the catalogue yet); every other widget ignores them, so the 38 widgets and the five system dashboards answer byte for byte as before, with or without them (`DashboardContextIntegrationTests`, seven personas).

**Context block** `DashboardDataDto.context` (`DashboardDataContextDto`) — only for a dashboard that shows a filter-bar control or requires a parameter (`DashboardContextSettingsDto.UsesContext`), left out for every other one: `computedAt` ("Data as of"), `period` / `periodFrom` / `periodTo`, `officeState` / `officeMessage` / `office` (the F-6 states), `departments[]` (`key`, `name`, `isOther`), the department and project applied (`departmentId` / `departmentName`, `projectId` / `projectCode` / `projectName`), `departmentUnavailable` / `projectUnavailable` (only when one was asked for), `projectType`, `rag`, `missing`, and `projects[]` — the project picker, only on a dashboard that requires a project (the projects the department, type and RAG leave: id, code, name, department, RAG). It is worked out on the dashboard's covered scope (its own links — `IDashboardViewerService.GetContextSetupAsync`) and the F-6 office (pin › chosen › the only one offered).

**Departments (AM-1):** the office root's child units holding at least one project the viewer sees in the office's rows, by name, then **Other** — named after the office workspace, key `other`, `isOther: true` — when a project of the rows falls under none of them. A department keeps its projects and the standalone office actions of its workspaces.

**Hidden = unknown:** a department or project that is unknown, hidden from the caller, outside the office or (a project) outside the other values is answered alike — `departmentUnavailable` / `projectUnavailable: true`, no id, no name, and **nothing computed**: no rows, milestones, roll-up or actions. Without an office (any state but `Ready`) everything asked for is unavailable. A new context value must keep that rule (compare a hidden id's JSON with a made-up one).

**Required parameter:** a dashboard with `requires` Department or Project opened without it, or with one that is unavailable, computes no widget — each answers `data: null`, `note` "Choose a department." / "Choose a project." — and `context.missing` names it.

**Rules** `DashboardContextRules` (`Features/Dashboard/DashboardRules.cs`): `Period` / `PeriodValue`, `Department`, `ProjectTypeOf`, `RagOf`, `Tabs`, `IsAvailable`, `MatchesBeforeProject` / `Matches`, `ItemMatches` with its list condition `ItemPredicate` (a portfolio widget's drill-down: the items of the projects kept, plus the standalone items of the kept departments' workspaces — none while a project, type or RAG is applied), `MissingParameter`; types `DepartmentChoice`, `PortfolioFilter`, `DepartmentTab`. **One computation** per request and (covered scope, period, filter): `PortfolioRequest.ComputeOnceAsync`, shared by the context block and the portfolio widgets. A portfolio widget's `/items` takes `workspaceId` as the office.

**Client copy (D-2 step 2):** the frontend's widget registry reads `frontend/action-tracker-ui/src/app/features/dashboard/widgets/widget-catalog.json` — every key in catalogue order with its default column span and settings (name, label, min, max, default). `WidgetCatalogClientCopyTests` fails when it differs from `WidgetCatalog.All` — **a new key, span or setting changes both**. The client copy writes a whole number without `type` and the WO-2026-12 F-6 types with `"type": "boolean" | "choice" | "multiChoice"` and, for the choices, `options`; since F-6 step 2 the client form draws all four (`WidgetSettingsFormComponent`, the rules of `WidgetSettings.Problem` copied in `widget-catalog.ts` `settingProblem` — **change both together**) and the test no longer refuses the new types.

### AdminDashboardsController (`/api/admin/dashboards`) — WO-2026-11 D-1
Dashboards Management. Every route needs a `DashboardManagement` permission (Admin only by default; policy failures are 403 without a body,
as everywhere). 404 unknown / deleted dashboard or widget, 400 broken rule (FluentValidation, then the service), **409** duplicate name and any
change to a system dashboard other than its assignments — every refusal carries its reason in `message`. Writes return the full
`DashboardDetailDto` (details, counts, `assignments` with names and `isAvailable` / `note`, `workspaces` the caller can see +
`hiddenWorkspaceCount`, `widgets` with `inCatalog`, `audience`, `workspaces`, `hiddenWorkspaceCount`).

| Method | Endpoint | Policy | Description |
|--------|----------|--------|-------------|
| GET | `/?includeDeleted=false` | View | Every dashboard with widget, role / user / group and workspace counts |
| GET | `/{id}` | View | One live dashboard in full |
| POST | `/` | Create | `{ name, description, isActive, sortOrder? }` → 201. No widgets, no assignments |
| PUT | `/{id}` | Edit | `{ name, description, sortOrder }` |
| PUT | `/{id}/active` | Edit | `{ isActive }` — an inactive dashboard is shown to nobody |
| DELETE | `/{id}` | Delete | Soft delete → 204 |
| PATCH | `/{id}/restore` | Edit | 409 when a live dashboard has taken its name |
| POST | `/{id}/clone` | Create | `{ name? }` → 201. A non-system copy with the same widgets, widget audiences and every workspace link (also links the caller cannot see — dropping one would widen the copy); not the assignments. Name "Copy of X", then "Copy of X (2)" … |
| POST | `/{id}/widgets` | Edit | `{ widgetKey, title?, colSpan?, settings?, isVisible }` → 201; key must be in the catalogue, settings valid for it, span 1–3 (default the catalogue's), at most 50 widgets |
| PUT | `/{id}/widgets/reorder` | Edit | `{ widgetIds }` — every widget once |
| PUT | `/{id}/widgets/{widgetId}` | Edit | `{ title, colSpan, settings, isVisible }` |
| DELETE | `/{id}/widgets/{widgetId}` | Edit | Removes the widget with its audience and links; the order closes up |
| PUT | `/{id}/widgets/{widgetId}/audience` | Assign | `{ targets: [{ targetType, targetId }] }` — the full list; empty = everyone who sees the dashboard |
| PUT | `/{id}/widgets/{widgetId}/workspaces` | Edit | `{ workspaceIds }` — narrows the widget; a new link must be one of the dashboard's links (when it has any) |
| PUT | `/{id}/assignments` | Assign | `{ targets }` — the full list of roles, users and groups. **Allowed on a system dashboard** |
| PUT | `/{id}/workspaces` | Edit | `{ workspaceIds }` — empty = everything each viewer may see |
| PUT | `/{id}/definition` | View + `[DashboardSaveAccess]`; Edit / Assign per change | **WO-2026-11 D-4 — the builder's save, one transaction.** `SaveDashboardDefinitionDto`: `version`, `name`, `description`, `sortOrder`, `isActive`, `workspaceIds`, `assignments`, `widgets[]` in order (`id` null = new; `widgetKey`, `title`, `colSpan`, `settings`, `isVisible`, `workspaceIds`, `audience`; a stored widget left out is removed). The rules of the routes above, applied to the whole draft; what changed decides the permission: details, active flag, layout (add / remove / order / title / span / settings / visible) and links need **Edit**, assignments and widget audiences need **Assign** (403 `DashboardManagementForbiddenException` naming the permission; a holder of neither gets 403 from the filter before model validation). System dashboard: anything but assignments 409. **`version`** must still be the stored one: checked inside the transaction by a conditional update on the dashboard row (`IDashboardVersionLock`) — of two saves built on the same version exactly one succeeds; the other gets 409 "This dashboard was changed by someone else after you opened it. Nothing was saved. …". Everything is checked before anything is written; a refusal, and a save that changes nothing, roll the stamp back. Per-widget refusals name the widget ("Widget 3 ("Recent items"): …") |
| POST | `/preview?year=&workspaceId=` | View | **WO-2026-11 D-4 — the builder's preview (a read).** `DashboardPreviewRequestDto` = the draft + `dashboardId` (its stored links the caller cannot see still narrow) + optional `as` (`role` — needs Roles.View — or `user` — needs UserManagement.View; 403 otherwise; group / everyone 400). Returns `DashboardPreviewDto`: per draft widget `shown`, `hiddenReason` (`switchedOff`, `notInCatalog`, `audience`, `permission`, `notShown`), `requiredPermission` (only to a PermissionsManagement.View holder when previewing a user; otherwise the reason reads `notShown`), and — for widgets shown whose permission the **caller** holds — `data` computed for the **caller** (`dataShown`); with `as`: `getsThisDashboard`, `notShownReason`, `tabs` (their saved dashboards with this draft in place of the stored one, in tab order). `workspaces` = the caller's choices. Nothing is computed for the person previewed (a role preview = an active user holding only that role) |

Every `DashboardDetailDto` also carries **`version`** (D-4): `UpdatedAt ?? CreatedAt` in ticks. Every write to a dashboard, its widgets, links or assignments changes it.

**Office workspace (WO-2026-12 F-6, AM-1, R8).** `Dashboard.OfficeWorkspaceId` pins the dashboard's portfolio widgets to one office workspace (viewers then get no picker for them). Set on `PUT /{id}/definition` with `officeWorkspaceId` (missing / null keeps) or `clearOfficeWorkspace: true` (both 400) — a change needs **Edit**; a new pin must be a live, active workspace the administrator can see (400 otherwise); a stored pin they cannot see is never named and cannot be changed or cleared by them (400) — sending nothing keeps it. A system dashboard refuses it (409). `DashboardDetailDto`: `officeWorkspaceId` / `officeWorkspaceTitle` (only when the caller sees it), `officeWorkspaceHidden`. A clone copies the pin; the preview uses the draft's pin, else the stored one. **The pin grants nothing:** the viewer's own access still decides what is counted.

**Context settings (WO-2026-12 F-8).** `PUT /{id}/definition` takes `context` (`DashboardContextSettingsDto`; missing / null keeps everything): `filterBar` (`departments`, `projectType`, `rag`, `period` — which controls the filter bar shows), `requires` (`none` / `department` / `project`), `drillTargets` (`department`, `project`, `tracker`, `roadmap` — dashboard ids, null = none) and `paperSize` (`a4Landscape` / `a3Landscape`). A change needs **Edit**; a system dashboard refuses it (409); a changed drill target must be a live dashboard — the dashboard itself is allowed — (400 otherwise); a target left as stored is kept whatever its state now; `filterBar` / `drillTargets` missing inside a sent `context` → 400. `DashboardDetailDto.context` carries the stored settings (targets by id). A clone copies them, a target pointing at the source pointing at the clone. **On the viewer side** (`GET /api/dashboards/mine` and `/{id}`) `context` is left out at the defaults, and only drill targets the viewer can open — one of their dashboards with at least one widget for them — are kept; any other is left out and the client falls back (a department filters the dashboard, a project opens its page).

**Targets:** `targetType` `role` / `user` / `group`, or `everyone` (D-3; no `targetId`, assignments only — a widget audience refuses it with 400, its empty list already means everyone on the dashboard); `isForEveryone` on every dashboard response. `targetId` = `AspNetRoles.Id` (a role **name** is refused), `AspNetUsers.Id`, `UserGroups.Id`. A new
target must be an existing role, an active user or a live group (400); a target the list already has is kept as it is even when its role was
deleted, its user deactivated or its group deleted (flagged `isAvailable: false` with a `note`). At most 500.
**Workspace links:** a PUT replaces only the links the caller can see (`DashboardWorkspaceAccess`: the resolver's workspaces + the workspace-level
rule); links to workspaces they cannot see are kept and counted, never named. A new link must be to a workspace the caller can see (400 "does not
exist or you cannot see it", not saying which) that is not archived. At most 200.
**System dashboards** (`IsSystem`, seeded by `SystemDashboardSeeder` and found by `SystemKey`: `overview`, `actions`, `projects`, `strategy`, since D-5 `staff`, and since WO-2026-12 W-6 `exec-overview`, `exec-department`, `exec-project`, `exec-actions`, `exec-roadmap` — assigned to the VP role; the API can neither set nor clear the flag): delete, details, active flag,
widgets, widget audiences and workspaces are refused with 409 ("… is a system dashboard: … Only its assignments can change; clone it …").

### AdminUserGroupsController (`/api/admin/user-groups`) — WO-2026-11 D-1
User groups (Q1): named lists of users, managed by an administrator, used as targets of assignments and widget audiences. No Azure AD sync.
Same status codes as above.

| Method | Endpoint | Policy | Description |
|--------|----------|--------|-------------|
| GET | `/?includeDeleted=false` | View | Groups with `memberCount`, `activeMemberCount`, `dashboardCount` (live dashboards whose assignments or widget audiences name it) |
| GET | `/{id}` | View | One live group with its members (`userId`, `fullName`, `email`, `isActive`, `addedAt`) |
| POST | `/` | Create | `{ name, description }` → 201; names unique among live groups ignoring case (409) |
| PUT | `/{id}` | Edit | `{ name, description }` |
| DELETE | `/{id}` | Delete | Soft delete → 204; members stay; assignments and audiences naming it go dormant (match nobody) |
| PATCH | `/{id}/restore` | Edit | Its assignments and audiences match again; 409 when a live group has taken its name |
| POST | `/{id}/members` | Edit | `{ userIds }` — existing active users (400 otherwise); members already in it are skipped |
| DELETE | `/{id}/members/{userId}` | Edit | Deletes the member row; takes effect on the user's next request. 404 when not a member |

**Widget catalogue** (`Features/Dashboards/Widgets/WidgetCatalog.cs`; definitions only — D-2 adds the data providers):

| Category | Keys | Required permission | Settings |
|----------|------|---------------------|----------|
| Strategy | `strategy.stats`, `strategy.kpi-health`, `strategy.objectives-ranked`, `strategy.kpis-weakest`, `strategy.projects`, `strategy.plans` | `StrategicPlans.View` | `topN` on objectives-ranked (6), kpis-weakest (8), projects (8) |
| Projects | `projects.stats`, `.health`, `.status`, `.type-split`, `.progress-bands`, `.health-by-workspace`, `.attention`, `.milestones`, `.by-classification` | `Dashboard.View` | `topN` on health-by-workspace, attention, milestones (8) |
| Tasks | `actions.stats`, `.status`, `.created-vs-completed`, `.by-priority`, `.by-due`, `.by-age`, `.by-workspace`, `.my-actions`, `.recent`, `.by-tag` | `Dashboard.View` | `weeks` 4–26 (8) on created-vs-completed; `topN` on by-workspace (8), recent (5), by-tag (8) |
| Staff performance | `staff.team-activity`, `staff.workload` | `Dashboard.View` | `topN` (10 / 8) |
| Staff performance | `staff.on-time-ranking`, `staff.overdue-by-person`, `staff.scorecard` | `ManagementDashboard.View` | `topN` (10) on the first two |
| Risks | `risks.by-rating`, `risks.top-open` | `Projects.View` | `topN` on top-open (8) |

`topN` is a whole number 1–50. `WidgetSettings.Normalize` accepts a JSON object (null = `{}`) with only the key's settings, each once, a whole
number in range, ≤ 4,000 characters, and stores it compactly in schema order; settings left out take their default when D-2 reads them.

### NotificationsController (`/api/notifications`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | Paginated notifications for current user |
| GET | `/summary` | Notification summary |
| GET | `/unread-count` | Count of unread notifications |
| PATCH | `/{id}/read` | Mark single notification as read |
| POST | `/mark-all-read` | Mark all notifications as read |
| DELETE | `/{id}` | Delete single notification |
| DELETE | `/read` | Delete all read notifications |

### EmailTemplatesController (`/api/email-templates`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | All email templates (requires EmailTemplates.View) |
| GET | `/{id}` | Single template by ID |
| GET | `/logs` | Paginated email delivery logs |
| PUT | `/{id}` | Update template (requires EmailTemplates.Edit) |

### MailServerConfigController (`/api/mail-server-config`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | Active mail server configuration (password masked, requires `MailServerConfig.View`) |
| PUT | `/` | Upsert the active configuration (requires `MailServerConfig.Edit`) — null/empty password keeps the stored value |

The password is encrypted via `ISecretProtector` (ASP.NET Core Data Protection)
before being persisted in the `MailServerConfigs` table. `EmailSender` reads the
active configuration through `IMailServerConfigService.GetActiveSmtpSettingsAsync()`
at send time and falls back to the bound `Smtp` section of `appsettings.json` when
no row exists.

### DocumentAiConfigController (`/api/document-ai-config`) and DocumentAiStatusController (`/api/document-ai`) — WO-2026-14 MM-1
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/api/document-ai-config` | The settings (the defaults while none are saved) with `isActive`, `canEnable` and `problems` (why it cannot be on, in the order to fix them) — never the key, only `hasApiKey` (`DocumentAi.View`) |
| PUT | `/api/document-ai-config` | Saves; missing fields keep their value, a missing or blank `apiKey` keeps the saved key. 400 a field outside its rule; 422 a new key while this server cannot protect it, or switched on while it cannot work (the reason); 409 two first saves at once (`DocumentAi.Edit`) |
| POST | `/api/document-ai-config/test` | GetServerTime (no key), then GetCapabilities with the saved key — no document is sent: `reachable`, `serverTime`, `keyAccepted`, `documentExtensions`, `maxPdfSizeMB`, `maxPagesLimit`, `readsPdfAndDocx`, or `failure` {`step`, `kind`, `statusCode`, `message`, `serviceMessage`} (`DocumentAi.Edit`) |
| GET | `/api/document-ai/status` | `{ enabled }` — switched on and usable; any signed-in user |

Service `IDocumentAiConfigService` / `DocumentAiConfigService` (`Features/DocumentAi`), rules `DocumentAiRules`, validator `UpdateDocumentAiConfigValidator`, client `IDocumentExtractionClient` / `ConverterApiClient` (Infrastructure `DocumentAi`; contracts `ConverterContracts.cs`), protector `ConfiguredKeySecretProtector` (Infrastructure `Security`), registration `AddDocumentAiServices()` (`DocumentAiServiceCollectionExtensions`). **The key leaves the service only in the `X-API-Key` header**: never in a response, an exception, a log line or an address; the HttpClient factory's loggers are removed for the named client (`RemoveAllLoggers`). Saves and tests are logged with the user id only. Tests: `ConfiguredKeySecretProtectorTests`, `DocumentAiRulesTests`, `ConverterApiClientTests`, `DocumentAiConfigServiceTests`, `DocumentAiPermissionSeedTests`, `DocumentAiConfigIntegrationTests` (with hosts without a protection key and with a short one).

### ProjectMeetingsController (`/api/projects/{projectId}/meetings`) — WO-2026-14 MM-2
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | The project's live meetings, newest meeting date first (else upload day): title, number, date, status, `failureMessage` (Failed only), uploader, pages, the proposed / created / skipped counts, the minutes file (`documentId`, `fileName`), `canRetry`, `canDelete`; with `canImport` and `closedReason` (`Projects.View`) |
| GET | `/{meetingId}` | One meeting: the fields read, attendees, agenda, discussion items with the decision words, statistics counted from the stored lists, the service's warning and the cap notes, `promptVersion`, the proposed actions (extracted values + the values to review, `state`) (`Projects.View`) |
| POST | `/` | `multipart/form-data`: `file` (PDF or Word .docx, 10 MB), optional `title`, `confirmDuplicate`. **202** with the record (Processing); the minutes are read in the background (`Projects.Edit`). 503 feature off · 404 project not seen · 403 no manage right (`message`) · 409 project closed (the reason), an import already running on the project, or the same file already a live meeting of the project (`data` = `meetingId`, `uploadedByName`, `uploadedAt`) · 429 the caller's imports of the last hour (`Retry-After`) · 400 the file |
| POST | `/{meetingId}/retry` | Reads the stored file again: a Failed import, its uploader only (403 otherwise), the upload's checks and limits (the meeting itself not counted twice). **202** (`Projects.Edit`) |
| DELETE | `/{meetingId}` | Soft delete (`DeletedAt`, `DeletedByUserId`); whoever manages the project, any status. 204 (`Projects.Edit`) |

Service `IProjectMeetingService` / `ProjectMeetingService` (`Features/ProjectMeetings`), rules `ProjectMeetingRules`, answer reader `MinutesReader`, prompts `MeetingExtractionPrompts` (embedded `Prompts/committee-sample-2026-12/*`, logical names `ProjectMeetings.Prompts.committee-sample-2026-12.<file>`), job `IMeetingExtractionJob` / `MeetingExtractionJob`, queue `IMeetingExtractionQueue` (Infrastructure `HangfireMeetingExtractionQueue` + `MeetingExtractionHangfireJob` — 3 automatic retries, then deleted; Testing environment `RecordingMeetingExtractionQueue`), lock `IProjectMeetingImportLock` (Infrastructure `ProjectMeetingImportLock`: `sp_getapplock` on the user, then the project, in the save's transaction; nothing on InMemory), exceptions `ProjectMeetingExceptions.cs`, registration `AddProjectMeetingServices()` (`ProjectMeetingServiceCollectionExtensions`). **The job** works only outside a request (`IBackgroundContext`) on the meeting's current attempt, saves `FileSentAt` before StartExtractData (a re-run after it → Failed "interrupted"), polls `GetJob` every 10 s, falls back to one direct ExtractData when StartExtractData answers 503, ends Failed on any failure kind, an expired / unknown job, "the server restarted" or the longest wait, and notifies only the uploader (in-app, `MeetingMinutesReady` / `MeetingMinutesFailed`, link `/projects/{id}?view=meetings&meeting={meetingId}`). It creates no action item and assigns nobody. A meeting still Processing `ProjectMeetingRules.StaleAfter` (135 minutes) after its attempt started is marked Failed when the meetings are next read. Logs: ids, kinds, counts, durations — never a title, file name or text. Tests: `ProjectMeetingRulesTests`, `MinutesReaderTests`, `MeetingExtractionPromptsTests`, `MeetingExtractionJobTests`, `ProjectMeetingQueryFilterTests`, `ProjectMeetingsIntegrationTests` (fake ConverterAPI client, log sink).

### ProjectMeetingReviewController (`/api/projects/{projectId}/meetings/{meetingId}`, `/api/action-items/{id}/meeting`) — WO-2026-14 MM-3
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/review` | The review of a meeting that was read (Ready for review or Completed): the meeting (`sourceReference` "MoM …", `sourceDateProblem`, `today`), the flags `canEdit` / `canConvert` (`ActionItems.Create` held) / `canComplete` / `canReopen` and `closedReason`, the counts, the milestones that accept items (planned windows, General marked), the assignable pool (`assignableUsers`, one call of `GetAssignableUsersAsync`), and each proposed action with `ownerSuggestions` (per written owner: `match` / `candidates` / `department` / `none`, `matchedBy` `email` / `name` / `attendee` / `partOfName`, the pool users), `suggestedAssigneeIds` (exactly-one matches only — a suggestion, not an assignment), `flags` (`needsDate`, `needsAssignee`, `assigneeNotInPool`, `nonWorkingDate` and `outsideMilestone` = the existing rules' sentences, `milestoneUnavailable`, `pastDate`, `completedInMinutes`, `possiblyTracked` {id, code, title}, `blocked`), `startsTicked`, `createdActionItemCode` (`Projects.Edit`; 404 project or meeting not seen · 403 no manage right · 409 not read yet) |
| PUT | `/` | The reviewer corrects the meeting's title (required), number and date (all three replaced); untouched proposed descriptions follow a new title or date (`Projects.Edit`; 409 project closed — the reason —, review finished or not read) |
| PUT | `/actions/{actionId}` | The reviewer's fields of one proposed action, all replaced: title (≤ 255), description (≤ 5,000), `assigneeIds` (≤ 50, each in the pool — 400), planned start / end, priority, milestone (one of the project's — 400). 409 for a created row. Nothing of the action item's own rules here: they decide at convert (`Projects.Edit`) |
| PATCH | `/actions/{actionId}/skip`, `/unskip` | Skipped ↔ Proposed; skipping the last proposed row completes the meeting; 409 for a created row (`Projects.Edit`) |
| POST | `/complete` | The remaining proposed rows → Skipped, the meeting Completed (`Projects.Edit`; 409 unless Ready for review) |
| POST | `/reopen` | Completed → Ready for review, by whoever manages the project while it accepts items (`Projects.Edit`; 409 project closed or review not finished) |
| POST | `/convert` | Body `{ actionIds }` (1–200). One result per row, in the rows' order: `created` (`actionItemId`, `actionItemCode`, `alreadyCreated`) or `refused` (`status`, `message`, `errors` — the web create route's), plus the review as it now stands. 400 for the whole request: nothing chosen, too many, the meeting date missing or after today (`Projects.Edit` **and** `ActionItems.Create`) |
| GET | `/api/action-items/{id}/meeting` | The meeting an action item was created from (`meetingId`, project code and name, title, number, date, status, `actionNumber`, `url`) — only while the caller sees the item and the meeting; every other case (a made-up id, a hidden item, a manual item, a removed or hidden meeting) the same 404 "No meeting record is available for this action item." (`ActionItems.View`) |

Service `IProjectMeetingReviewService` / `ProjectMeetingReviewService` (`Features/ProjectMeetings`), matcher `MeetingOwnerMatcher`, rules `MeetingReviewRules`, DTOs `ProjectMeetingReviewDtos.cs`, exception `ProjectMeetingReviewException` (400), registration in `AddProjectMeetingServices()`. **Convert adds no rule:** per row it builds the web route's `ActionItemCreateDto` (workspace and project from the meeting; milestone as chosen, none → General; title, description, assignees, planned dates, priority; status To Do, In Progress when the minutes say so (Q10); `Source` Meeting, `SourceReference` "MoM <number, else title>" (≤ 200), `SourceDate` the meeting date), runs the web route's model validation (`TryValidateModel`, its 400 title and field messages) and calls `IActionItemService.CreateAsync` as the caller; a refusal carries the web route's status and message — `ActionItemCreateRefusals` (API `Controllers`) is the web route's list of caught exceptions, **shared by `ActionItemsController.Create` and convert** (a new catch on the web create route goes there), the rest mapped by `ExceptionMiddleware.StatusOf` / `ClientMessage` (made public; its answers unchanged). Its own checks are the meeting's state and the assignee pool (the reviewer's `GetAssignableUsersAsync`, as CM-1 — the web create route does not check the pool). **Each row is one transaction** (SQL Server): the claim Proposed → Created (`State` a concurrency token), the create's writes and the row's link commit together; a refusal rolls all of it back and the row stays Proposed with the reason in `LastError` (≤ 500); a row already Created is answered as created and never created again — twice, or twice at once, one item per row. The meeting becomes Completed when no row is proposed. **The owner matcher** (pure): parts split on commas, "and" / "و", "&", "/", ";" (Arabic comma and semicolon too); compared without case, accents, Arabic vowel marks, tatweel and hamza forms, with ta marbuta and alef maqsura folded, leading titles dropped (English and Arabic, only before a name); by e-mail, then by whole name (also the HR copy's English and Arabic names by e-mail, `ku_employee_info`; without that table the account's names still match and a warning is logged) — **both before the department rule**, so a pool person whose whole name holds a department word ("… team …") is still found —, then a department, unit, team or committee gets no person, then every word of a part makes candidates; an attendee of the same minutes settles a part only when nobody else of the pool fits it. It returns only pool users; **a name two pool users share is never pre-selected**, attendees or not. Logs: ids, counts, kinds — never a title, name or text. Nothing is sent to the ConverterAPI; the routes work whether the feature is on or off. Tests: `MeetingOwnerMatcherTests`, `MeetingReviewRulesTests`, `ActionItemCreateRefusalsTests`, `ProjectMeetingReviewIntegrationTests`, `ProjectMeetingReviewLocalDbTests` (SQL Server Express LocalDB: the row's transaction, two converts at once with and without read-committed snapshot, the HR names).

### DataSyncController (`/api/data-sync`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/jobs` | All sync jobs with schedule, next run (UTC), running flag and last-run summary (requires `DataSync.View`) |
| GET | `/jobs/{id}` | Single job |
| GET | `/jobs/{id}/runs?take=25` | Run history, newest first (max 200) |
| PUT | `/jobs/{id}` | Update cron / time zone / enabled; validates the cron (Cronos) and re-registers the Hangfire recurring job (requires `DataSync.Edit`) |
| POST | `/jobs/{id}/run` | Enqueue an immediate run; `409` if a run is already in progress (requires `DataSync.Edit`) |
| POST | `/jobs/{id}/probe` | Read-only connectivity + schema check of source and target (requires `DataSync.Edit`) |

**Background scheduler:** Hangfire 1.8 with SQL Server storage in its own schema of
the application database — `Hangfire:SchemaName`, default `HangFireKUmmand` (since
2026-12-09; created by Hangfire on the first start) — hosted in the API process with
2 workers on the `default` queue. **Never the `HangFire` schema:** KU.AlumniAwards keeps
its jobs there, and Hangfire's recurring and delayed-job schedulers handle every job of
the storage they are attached to, whatever the queue — while both applications shared it,
our server failed one of their jobs (`Docs/Hangfire-Separation-Note.md`).
`HangfireStorageSchema` (Infrastructure `DataSync`) reads the key and builds the storage
options; it refuses `HangFire` in any case and any name that is not a plain identifier
(the start fails with the reason). `HangfireStorageSchemaTests` pin the key, the default,
the refusals, the other options and that no other source file names a schema. The dashboard at `/hangfire` is restricted to local requests because the
API is JWT-only. Each job is an `IDataSyncJobHandler` registered in DI; at startup
`IDataSyncService.EnsureJobsRegisteredAsync()` seeds a `DataSyncJobs` row per
handler and pushes every enabled row's cron to Hangfire. Hangfire invokes
`DataSyncHangfireJob.Run` (`[DisableConcurrentExecution]`, no automatic retries),
which delegates to `IDataSyncJobRunner` to record a `DataSyncJobRuns` row and
execute the handler. In the `Testing` environment Hangfire is not registered and a
`NoOpDataSyncScheduler` is used instead.

**Employee-info handler** (`employee-info-sync`): copies `ku_employee_info` from the
HR database (`DataSync:EmployeeInfo:SourceConnectionString`) into the app database.
Full refresh: discovers writable target columns and source columns via `sys.columns`,
selects only the intersection, loads the source into memory, then `DELETE` +
`SqlBulkCopy` inside one transaction so readers never see an empty table. Aborts
(target untouched) when the source is empty or below `MinRowRatio` (default 0.9) of
the current target row count, or when the post-copy count differs.

**Handler defaults and results (WO-2026-12 F-7):** `IDataSyncJobHandler.DefaultTimeZoneId` (default null = UTC)
and `DefaultEnabled` (default true) are read only when the job row is seeded — an existing row is never changed.
`DataSyncResult(RowsRead?, RowsWritten?, Message)`: a handler may report no counts (the page shows "—"). The probe
answer (`DataSyncProbeResultDto`) carries `hasColumnMapping` (default true; false = a job without a column mapping,
the page draws no column lines) and an optional `note`.

**Portfolio snapshot handler** (`portfolio-snapshot`, WO-2026-12 F-7, `Features/Dashboards/Snapshots/PortfolioSnapshotJobHandler.cs`):
records the portfolio figures of every live Active or On Hold project once a week into `ProjectSnapshots` (see the
entity). Seeded **disabled** — no scheduled run until an administrator switches it on — with cron `0 18 * * 5`
(Fridays 18:00) in `Arabian Standard Time` (the page's "Gulf Standard Time (UTC+4, Abu Dhabi)", the zone of
Asia/Dubai). "Run now" still runs it (Hangfire, outside any request) and records the current week. **Entry point:**
`PortfolioSource.ComputeSnapshotFiguresAsync(IBackgroundContext, ct)` is `internal` (no controller in another
assembly can reach it; no `InternalsVisibleTo`) and throws `PortfolioSnapshotContextException` unless
`IBackgroundContext.IsBackground` (Infrastructure `HttpBackgroundContext`: no `HttpContext` on the flow) **and** no
current user — the query filters are then unrestricted by design (private workspaces included). The figures are the
F-6 row's (`PortfolioSource.Core`, the same per-project rule) on today's UTC date, each project with its own
workspace's thresholds and calendar. `ProjectSnapshotWriter` upserts one row per project for
`SnapshotRules.WeekEnding(today)` (the Sunday ending the Monday-based UTC week) inside `IProjectSnapshotWriteLock`
(Infrastructure `ProjectSnapshotWriteLock`: a transaction holding `sp_getapplock` exclusively; nothing on InMemory) in
one save — a later run of the same week replaces the figures (`UpdatedAt`), other weeks and projects no longer
recorded are never touched. **The run record carries no counts and no raw error** (a run covers projects of private
workspaces a reader of the history may not see): success "Recorded the week ending Sunday 13 December 2026.", any
failure "The snapshot run failed. The server log has the details." — counts and the exception go to the server log.
**Probe** (read-only): source = Active / On Hold projects and target = snapshot rows, both **counted over what the
caller sees** (the dashboards' scope), `hasColumnMapping: false`, `note` naming the week a run would record.

### CalendarsController (`/api/calendars`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/?includeDeleted=false` | All calendars with their weekly pattern and exceptions, default first then by name (requires `Calendars.View`) |
| GET | `/{id}` | Single calendar (requires `Calendars.View`) |
| GET | `/{id}/usage` | Workspaces using the calendar. Names only the workspaces the caller may see (private-workspace filter + `IWorkspaceAccessResolver`); the rest are reported as `hiddenWorkspaceCount`. For the default calendar also returns `inheritingWorkspaceCount` — visible active workspaces with no calendar of their own (requires `Calendars.View`) |
| POST | `/` | Create a calendar. Body: name, description, timeZoneId, isActive, `days` (exactly 7), `exceptions` (requires `Calendars.Create`) |
| PUT | `/{id}` | Update a calendar, its 7 day rows and its **full** exception list — rows with an `id` are updated, rows without are added, rows left out are removed (requires `Calendars.Edit`) |
| PUT | `/{id}/default` | Make this calendar the default; the previous default loses the flag in the same transaction (requires `Calendars.Edit`) |
| PATCH | `/{id}/restore` | Restore a soft-deleted calendar (requires `Calendars.Edit`) |
| DELETE | `/{id}` | Soft delete (requires `Calendars.Delete`) |

**Status codes:** `400` invalid input (FluentValidation or `ArgumentException`), `404` unknown
calendar, `409 Conflict` when a rule forbids the change — duplicate name, deleting or
deactivating the default calendar, deleting or deactivating a calendar a workspace uses,
making an inactive calendar the default, restoring a calendar whose name is now taken.

**Wire format:** `dayOfWeek` is a string enum (`sunday` … `saturday`), times are
`HH:mm:ss` (`TimeOnly`), dates are `yyyy-MM-dd` (`DateOnly`). Times are wall-clock in
the calendar's `timeZoneId`.

**Rules** (enforced in `WorkCalendarService`, with the database as a second line of
defence):
- Exactly one default calendar at all times — filtered unique index
  `IX_WorkCalendars_IsDefault`; `WorkCalendarSeeder` inserts "KU Standard" at startup
  when no calendar exists. `SetDefaultAsync` releases the old flag and claims the new one
  as two ordered saves inside one transaction (EF does not order a one-save swap reliably
  under the filtered index).
- The default calendar, and a calendar any workspace points at, cannot be deleted or
  deactivated. The in-use count ignores query filters on purpose so private and archived
  workspaces also protect their calendar; only the number leaves the service.
  `FK_Workspaces_WorkCalendars_WorkCalendarId` is `Restrict`.
- A working day needs `StartTime < EndTime`; the week needs all 7 days and at least one
  working day; an exception needs `EndDate ≥ StartDate`; `TimeZoneId` must resolve via
  `TimeZoneInfo` (IANA or Windows id).
- Name is unique among non-deleted calendars (case-insensitive; filtered unique index
  `IX_WorkCalendars_Name`).

The admin UI for this API is the Calendars page (`/admin/calendars`, WO-2026-11 C-2 —
frontend only, no API change). Its month preview repeats the `ResolvedWorkCalendar` rules in
`frontend/.../shared/utils/work-calendar.util.ts`; change both together. The workspace
setting (`/api/workspaces/{id}/calendar`) and the working-day rule are WO-2026-11 C-3 (below).

**Working-day rule (WO-2026-11 C-3, Q7 / Q8).** `IWorkCalendarService.EnsureWorkingDaysAsync(workspaceId, checks)`
takes `WorkingDateCheck(field, value, current)` entries and throws `NonWorkingDateException`
(an `ArgumentException`, so 400) listing every date that is created or changed and is not a
working day in the workspace's calendar. Dates are compared by calendar day
(`DateOnly.FromDateTime`), so a date the record already holds is never checked — legacy
records on weekends keep saving. Message, one sentence per refused date:
`Planned end 2026-11-28 (Saturday) is not a working day in the workspace calendar "KU Standard". Next working day: 2026-11-30 (Monday).`
(field names for action items since A-1: "Planned start" / "Planned end", and "Requested planned start" / "Requested planned end" on a date-change request)
Called after the existing guards (Draft / freeze / ordering) and before any change, from:

| Caller | Dates checked | Calendar of |
|--------|---------------|-------------|
| `ActionItemService.CreateAsync` | Start, Due | `dto.WorkspaceId` |
| `ActionItemService.UpdateAsync` | changed Start, Due — before the standalone branch, which turns a date edit into a request and only logs a failure | standalone item: its current workspace; otherwise `dto.WorkspaceId ?? item.WorkspaceId` |
| `ActionItemWorkflowService.CreateDateChangeRequestAsync` | requested Start / Due that differ from the item's | the item's workspace |
| `MilestoneService.CreateAsync` / `UpdateAsync` | planned Start, planned Due (changed only on update) | the project's workspace |
| `ProjectService.CreateAsync` / `UpdateAsync` | planned Start, planned End (changed only on update) | `dto.WorkspaceId` / the project's workspace |

Not checked: `ReviewRequestAsync` (approval applies the stored request), the unused
`ApplyApprovedDateChangeAsync`, actual dates, and unchanged dates of an item moved to
another workspace. `DashboardRules` (overdue and due windows) is unchanged. If no calendar
is configured at all the rule logs a warning and lets the save through. `ActionItemsController`
(POST / PUT) and `ActionItemWorkflowController` (`date-change-request`) catch the exception and
return `ApiResponse.Fail(message)`; `MilestonesController` and `ProjectsController` already
return `ArgumentException` messages that way.

**Actual dates (WO-2026-11 A-1, Q9).** `ActionItem.ActualStartDate` / `ActualEndDate`, maintained by
`ActionItemActualDates` on every path that changes an action item's status:

| Path | What it does with actual dates |
|------|-------------------------------|
| `ActionItemService.CreateAsync` | Created as In Progress → actual start = today; created as Done → actual end = today |
| `ActionItemService.UpdateAsync` (PUT) | Applies a status that is not sent for approval, plus any `actualStartDate` / `clearActualStartDate` / `actualEndDate` in the payload; worked out and validated before the standalone branch, so a refused value creates no request |
| `ActionItemService.UpdateStatusAsync` (PATCH `/status`) | The asked-for status counts for the actual start (In Progress stored as Overdue on a past-due item still records it); the only path that can take an item out of Done, which clears the actual end |
| `ActionItemWorkflowService.ReviewRequestAsync` | An approved status change applies the rule (approved Done → actual end = the approval day) |
| `ActionItemService.ApplyApprovedStatusChangeAsync` | Same rule (no callers today) |
| `ActionItemService.ProcessOverdueItemsAsync` | Never moves into In Progress or Done — actual dates untouched |

Rules: actual start is set on a move into In Progress when empty and never cleared automatically;
actual end is set on the move into Done (a value sent in the same PUT wins) and cleared when the
item leaves Done; To Do → Done leaves actual start empty. "Today" is the calendar day in the
workspace calendar's time zone (`TodayForWorkspaceAsync`), stored at midnight like the planned dates.
Validation (`ArgumentException` → 400): neither date after today; actual end not before actual start;
actual end only when the item is or becomes Done in that save; actual start cannot be set and cleared
together. Actual end cannot be cleared while Done (there is no clear flag). Automatic values never
block a status change (an automatic end before the start is moved up to the start).
Actual dates are outside the planned-date freeze, the date-change requests and the working-day rule.
A Done item refuses every PUT (422) except one whose only fields are actual dates
(`ActionItemUpdateDto.ChangesOnlyActualDates()` and `HasActualDates()`). The response carries
`actualEndVarianceDays` = `ActualEndDate.Date − DueDate.Date` in calendar days (null without an actual end).
`DashboardRules`, `GetMyStatsAsync` (on-time still compares `UpdatedAt`) and the approval workflows are unchanged.

Migration `Add_ActionItem_ActualDates`: two nullable `datetime2` columns plus
`UPDATE ActionItems SET ActualEndDate = CAST(CAST(CASE WHEN UpdatedAt >= CreatedAt THEN UpdatedAt ELSE CreatedAt END AS date) AS datetime2) WHERE Status = 4`
— `UpdatedAt` is 0001-01-01 on items created as Done and never modified, so those use `CreatedAt`;
soft-deleted Done rows are included. `Down()` drops the two columns.

**Standalone flag (WO-2026-11 A-1b).** `ActionItem.IsStandalone` follows the project link, through
`ActionItemStandalone` (`Application/Features/ActionItems`). The `isStandalone` field of the create and
update DTOs is ignored (kept so older clients keep working):

| Path | Flag |
|------|------|
| `ActionItemService.CreateAsync` | `ForProject(dto.ProjectId)` — true exactly when no project is given (null or `Guid.Empty`) |
| `ActionItemService.UpdateAsync` | `AfterUpdate(stored, previousProjectId, newProjectId)` — re-derived only when the save changes `ProjectId` (linking → false, `projectId: Guid.Empty` → true); otherwise the stored flag is kept, so an edit never repairs an existing row on the side |

Before A-1b `UpdateAsync` copied `dto.IsStandalone`, and three edit screens sent `true` on every save,
which turned a project-linked item into a standalone one (proved by `ActionItemStandaloneFlagTests`
against the earlier code). The approval branch of the same save still reads the stored flag, so the
workflows, the date freeze and `DashboardRules` are unchanged. `ChangesOnlyActualDates()` no longer
counts `IsStandalone`, since the server ignores it. No migration; production had 0 items with a
`ProjectId` and `IsStandalone = 1` when this was written (read-only check, 2026-11-24).

### UsersController (`/api/users`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/roles` | All role names |
| GET | `/` | All users (paginated, searchable, sortable) |
| GET | `/{id}` | Single user |
| POST | `/register-external` | Register local user with username/password |
| POST | `/register-ad` | Register Azure AD user |
| GET | `/search-employees` | Search KU employee directory |
| PUT | `/update-role` | Replace user roles |
| PUT | `/{id}/deactivate` | Deactivate user account |
| PUT | `/{id}/reactivate` | Reactivate user |
| PUT | `/{id}/assign-org-unit` | Assign/unassign org unit to user |
| GET | `/me/org-units` | Org units visible to current user |

### RoleManagementController (`/api/roles`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | All roles with user counts |
| GET | `/{roleName}` | Single role |
| GET | `/{roleName}/users` | Users in role (paginated) |
| GET | `/{roleName}/permissions` | Permission matrix for role |
| POST | `/` | Create new role |
| DELETE | `/{roleName}` | Delete role (fails if users assigned) |
| POST | `/{roleName}/permissions` | Assign permissions (full replace) |
| POST | `/{roleName}/users/assign` | Assign users to role |
| POST | `/{roleName}/users/remove` | Remove users from role |

### OrgUnitsController (`/api/orgunits`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/tree` | Full org chart tree |
| GET | `/` | Paged flat list |
| GET | `/{id}` | Single org unit |
| GET | `/{id}/children` | Direct children |
| POST | `/` | Create org unit |
| PUT | `/{id}` | Update org unit |
| DELETE | `/{id}` | Soft delete (cascades to descendants) |
| POST | `/{id}/restore` | Restore deleted org unit |
| GET | `/{id}/head` | Returns the org unit head (CR-001-H) or null |
| PUT | `/{id}/head` | Assign or replace the org unit head — body `{ userId }`. Permission: `OrgChart.AssignHead` |
| DELETE | `/{id}/head` | Clear the org unit head |
| GET | `/{id}/plan-approver` | Resolves the level-3 ancestor's head (`IApprovalAuthorityResolver`) — used by the frontend to preview who will receive the approval request |
| GET | `/{id}/users` | List users currently assigned to this org unit (id, full name, email, roles, isActive). Permission: `OrgChart.View` |



### PermissionCatalogController (`/api/permission-catalog`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/areas` | All permission areas |
| GET | `/areas/{id}` | Single area |
| POST | `/areas` | Create area |
| PUT | `/areas/{id}` | Update area |
| DELETE | `/areas/{id}` | Soft delete area |
| GET | `/actions` | All permission actions |
| GET | `/actions/{id}` | Single action |
| POST | `/actions` | Create action |
| PUT | `/actions/{id}` | Update action |
| DELETE | `/actions/{id}` | Soft delete action |
| GET | `/mappings` | All area-action mappings |
| GET | `/mappings/by-area/{areaId}` | Mappings for area |
| POST | `/mappings` | Create mapping |
| DELETE | `/mappings/{id}` | Soft delete mapping |

### RolePermissionsController (`/api/role-permissions`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/roles` | All role names |
| GET | `/{roleName}` | Permissions for role |
| GET | `/{id}/detail` | Single role permission |
| GET | `/matrix/{roleName}` | Permission matrix for role |
| POST | `/` | Create role permission |
| PUT | `/{id}` | Update role permission |
| DELETE | `/{id}` | Soft delete role permission |

### UserPermissionsController (`/api/user-permissions`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/{userId}/overrides` | Permission overrides for user |
| GET | `/overrides/{id}` | Single override |
| POST | `/overrides` | Create user permission override |
| PUT | `/overrides/{id}` | Update override |
| DELETE | `/overrides/{id}` | Delete override |
| GET | `/{userId}/effective` | Merged effective permissions for user |
| GET | `/me/effective` | Effective permissions for current user |

### StrategicObjectivesController (`/api/strategicobjectives`)
All endpoints scoped through `IStrategicScopeService` — Strategy Editors see only their org-unit subtree. PMO Head, PMO Analyst, Project Manager, and Workspace Admin are explicitly read-unrestricted across org units (CR-001-I); writes still gated by their permission set.
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | Paged list (filterable by org unit, scope-filtered) |
| GET | `/{id}` | Single objective (returns 404 when out of scope). Response is enriched with parent strategic-plan context (`strategicPlanId`, `strategicPlanName`, `strategicPlanStatus`, `planStartYear`, `planEndYear`, `isPlanLocked`) so the UI can gate edits and constrain the year picker without a second round-trip; the list endpoints leave these fields null to avoid an N+1 lock-guard probe per row |
| GET | `/by-orgunit/{orgUnitId}` | Objectives for org unit (empty list when out of scope) |
| POST | `/` | Create (auto-generates ObjectiveCode `SO-n` from the `dbo.ObjectiveCodeSeq` SQL sequence — atomic, collision-proof; write scope enforced) |
| PUT | `/{id}` | Update (scope enforced on both source and target org unit) |
| DELETE | `/{id}` | Soft delete (write scope enforced). Returns **409 Conflict** with the list of project codes when one or more non-deleted projects still link to the objective (`Project.StrategicObjectiveId`) — caller must unlink/reassign those projects before retrying |
| POST | `/{id}/restore` | Restore (write scope enforced) |

### StrategicPlansController (`/api/strategic-plans`)
All endpoints scoped through `IStrategicScopeService`. Permission policies: `StrategicPlans.{View|Create|Edit|Delete|Approve}`. Create is restricted to **Admin** and **PMO Head** only (CR-001-C); Strategy Editor holds only View + Edit.
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/?orgUnitId&status&year&page&pageSize&includeDeleted` | Paged list, scope-filtered |
| GET | `/{id}` | Single plan |
| GET | `/by-orgunit/{orgUnitId}` | All plans for an org unit |
| GET | `/by-orgunit/{orgUnitId}/active` | The single Approved or PendingApproval plan, or 404 |
| POST | `/` | Create — returns 409 if an active plan already exists for the org unit; on success fires in-app + `StrategicPlan.Initiated` email to every Strategy Editor whose `OrgUnitId` is in the plan's subtree |
| PUT | `/{id}` | Update name, start year, duration. `OrgUnitId` is now mutable on **Draft** plans only — pass it to re-assign the plan; the service rejects targets that already host another non-archived plan and verifies write scope on the destination. Linked `StrategicObjective.OrgUnitId` rows are cascaded to the new unit in the same `SaveChangesAsync` so plan + objective references stay aligned. Non-Draft statuses (PendingApproval / Approved / Archived) reject the change with a 400 |
| GET | `/{id}/approvers` | Returns the plan's configured ordered approval chain (`StrategicPlanApproverDto[]`). Same scope rules as the rest of the strategy reads. Empty list = legacy single-level fallback (CR-001-H level-3 head). |
| POST | `/{id}/drafts` | **CR-001-G**. Open a new revision draft against an Approved plan. Returns the draft plan id (`ApiResponse<Guid>`). Clones plan + objectives + KPIs + targets into new rows tagged `IsDraft=true` with `Original*Id` back-pointers. Returns 409 if a draft already exists, 404 if the plan doesn't exist, 403 if the caller lacks write scope. |
| GET | `/{id}/drafts/current` | **CR-001-G**. Returns the open draft's id if one exists, else 204. |
| DELETE | `/drafts/{draftId}` | **CR-001-G**. Hard-delete the draft graph. Auto-rejects any pending revision approval requests pointing at it. Only the draft's creator can cancel. 404 if missing, 403 if not the creator. |
| PUT | `/{id}/approvers` | Replace-the-chain upsert. Body: `{ approvers: [{ userId, order }, ...] }`. Server normalises gaps + duplicates, validates every user id maps to an active user, then wipes existing rows and re-inserts the new chain in one transaction. **Rejected** on any non-Draft status (chain freezes at submit time so in-flight requests' levels stay consistent). |
| DELETE | `/{id}` | Soft delete — returns 409 if any non-deleted objective references the plan |
| PATCH | `/{id}/restore` | Restore a soft-deleted plan |

### KpisController (`/api/kpis`)
All endpoints scoped through `IStrategicScopeService` — applied via the parent strategic objective's org unit.
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | Paged KPIs (filterable by objective, scope-filtered) |
| GET | `/{id}` | Single KPI with targets (returns 404 when out of scope) |
| GET | `/by-objective/{objectiveId}` | KPIs for objective (empty when out of scope) |
| POST | `/` | Create KPI (auto-assigns KpiNumber per objective; write scope enforced) |
| PUT | `/{id}` | Update KPI (write scope enforced) |
| DELETE | `/{id}` | Soft delete (write scope enforced) |
| POST | `/{id}/restore` | Restore (write scope enforced) |
| POST | `/targets/upsert` | Upsert single target for month (write scope enforced) |
| POST | `/targets/bulk-upsert` | Upsert all monthly targets for KPI/year (write scope enforced) |
| GET | `/{id}/targets` | All targets for KPI/year (empty when out of scope) |

Controller error mapping for KPIs and Strategic Objectives: `UnauthorizedAccessException` → 403 Forbidden, `KeyNotFoundException` → 404, `ArgumentException` → 400 Bad Request.

### CommentsController (`/api/comments`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | Comments by entity (entityType + entityId query params) |
| POST | `/` | Add comment to entity. Refused (400) for `ActionItem` since WO-2026-11 A-3 and for `Project` since 2026-12-08 |
| PUT | `/{id}` | Update own comment (403 for someone else's). Refused (400) for an `ActionItem` or `Project` comment |
| DELETE | `/{id}` | Delete own comment (hard delete; 403 for someone else's). Refused (400) for an `ActionItem` or `Project` comment |

No permission policy (a signed-in user). **Project comments are read-only since 2026-12-08** — status updates and decisions took
their place: GET lists the earlier ones as before; POST, PUT and DELETE answer 400 with `CommentService.ProjectWritesRefusedMessage`
for every caller, Admin included, right after the visibility check (a hidden project is still 404) — the same refusal as the
action-item comments of A-3 (`RefuseClosedTypeWrite`). Nothing is deleted. **Milestone and risk comments (WO-2026-11 P-2b, B6), unchanged:** POST needs the manage
right on the project (403 `ManagersOnly`); PUT / DELETE need the author (as before) — a former manager keeps their own comments,
except through a project role only, where the P-2 ceiling (a manager) still applies. **Parent visibility (WO-2026-11 A-3, fix 3):** entity types
`ActionItem`, `Project`, `Milestone`, `ProjectRisk` only (case-insensitive; anything else 400). Every
route first loads the parent through the EF query filters — the same rule as the parent's own GET by id
(soft delete + private workspace) — and answers 404 when the caller cannot see it; PUT / DELETE resolve
the comment's parent first, so a comment under a hidden parent is "not found". Action-item comments
written before A-3 stay readable here; the migration `Add_ActionItemUpdates` copies them into Action
Updates.

### DocumentsController (`/api/documents`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/` | Documents by entity (entityType + entityId query params); each carries `canDelete` |
| POST | `/` | Upload document (multipart, max 10 MB; whitelist: PDF/DOC/DOCX/XLS/XLSX/PPT/PPTX). 201 |
| GET | `/{id}/download` | Download document |
| DELETE | `/{id}` | Delete document (hard delete, as before). 204 |

**Access (WO-2026-11 A-4) — every route, every type.** Types: `ActionItem`, `ActionItemSubItem`, `ActionItemUpdate`, `Project`,
`Milestone`, `ProjectRisk`, `KpiTarget`, `KpiActual`, and since 2026-12-08 `ProjectStatusUpdate`, `ProjectDecision`
(`DocumentEntityTypes`; case-insensitive; anything else 400). The service resolves the owning record
first — for a download or delete by id, the document's own record — and answers **404** when the caller cannot see it. Order:
400 (type) → 404 (parent hidden) → 400 (a write on a `Project` file, 2026-12-08) → 403 (permission / manage right / delete right /
KPI write scope) → 409 (locked) → 400 (file rules, cap).

| Type | Visible when | Permission | Locks (409) | Delete right |
|---|---|---|---|---|
| `ActionItem` | action-item query filter (not deleted, private workspace member) | `ActionItems.View` read, `ActionItems.Edit` write | item Done / Cancelled | uploader, item creator, item assignees, Admin |
| `ActionItemSubItem` | sub-item query filter (sub-item and parent not deleted, private workspace) | as above | parent Done / Cancelled | as above + the sub-item's assignees |
| `ActionItemUpdate` | update query filter — someone else's draft is not found, Admin included | as above | update submitted (everyone, Admin included) | the draft's author |
| `Project` | the project query filter (as `/api/comments`) | none (as before) | — | **read-only since 2026-12-08:** list and download as before; upload and delete answer 400 with `DocumentEntityTypes.ProjectFilesClosedMessage` for every caller, Admin included; `canDelete` is always false. Nothing is deleted |
| `Milestone`, `ProjectRisk` | their query filters (as `/api/comments`) | none (as before) | — | upload: the manage right on the project; delete (WO-2026-11 P-2b fix 3, B6): the uploader or whoever manages the project (through a project role only the uploader must be a manager); 403 `FileDeleteOnly`; `canDelete` on each file follows it |
| `ProjectStatusUpdate` (2026-12-08) | the status-update query filter — someone else's draft is not found, Admin included; the project's visibility | `Projects.View` read, `Projects.Edit` write | update submitted (everyone, Admin included; `StatusUpdateSubmittedFilesMessage`) | upload and delete: the draft's author while they manage the project (`EnsureCanManageAsync`, as the update's own routes — 403 otherwise); `canDelete` = the update's `canEdit` |
| `ProjectDecision` (2026-12-08) | the decision query filter (not deleted, the project's visibility) | `Projects.View` read, `Projects.Edit` write | decided / withdrawn (everyone, Admin included); the project Pending Approval / Completed / Cancelled (`DecisionFilesClosedMessage(status)`, the decisions' open-project rule) | upload and delete: whoever manages the project (`EnsureCanManageAsync`) while the decision is pending and the project open — exactly the decision's `canManage` (`ProjectDecisionRules.RightsOf`); the decision owner or a sponsor who does not manage reads only |
| `ProjectMeeting` (WO-2026-14 MM-2) | the meeting query filter (not removed, the project's visibility) | `Projects.View` read | — | **written only by the meeting upload:** upload and delete answer 400 with `DocumentEntityTypes.MeetingFileClosedMessage` for every caller; `canDelete` is always false; one per meeting |
| `KpiTarget`, `KpiActual` | record exists (draft targets included) and its org unit is in `IStrategicScopeService.GetVisibleOrgUnitIdsAsync` (only a Strategy Editor is limited) | none | — | `EnsureCanWriteAsync` org-unit check on upload / delete (403, unchanged) |

The two `ActionItems.*` policies and, since 2026-12-08, `Projects.View` / `Projects.Edit` are evaluated in the controller (one
route serves every type) and passed as `DocumentCaller` (`CanViewProjects` / `CanEditProjects` matter only for status updates and
decisions). `canDelete` on each `DocumentResponseDto` is true exactly when a delete would succeed for the action-item, status-update
and decision types (locks and Edit included); Admin comes from the database (`IUserRoleService`), not from token claims.

**Per-entity-type document caps:** 10 per `KpiTarget`, `KpiActual` (CR-001-G / CR-001-F), since A-4 per `ActionItem`,
`ActionItemSubItem`, `ActionItemUpdate`, and since 2026-12-08 per `ProjectStatusUpdate`, `ProjectDecision` (`MaxDocumentsPerEntity`
in `DocumentService`; the KPI messages are unchanged). A soft-deleted parent (an item, a sub-item, a deleted draft update, a deleted
decision) keeps its document rows; they are simply unreachable (404) — restoring the record brings them back. The sub-item, action
update, status update and decision responses carry `documentCount` (paperclip counts; one grouped query per list).
Tests (2026-12-08): `DocumentAccessTests` (project files read-only, both new types: rights, locks, caps, 404s),
`ProjectStatusUpdatesIntegrationTests` / `ProjectDecisionsIntegrationTests` (HTTP: files on a draft / pending decision, read-only after),
`OwnershipRuleIntegrationTests` / `ProjectPeopleAccessIntegrationTests` (project comments and files 400 for every persona, milestone
ones unchanged).

### TagsController — WO-2026-11 A-5
Look-ups only; tags are saved with the action item (POST / PUT `/api/action-items`, `tags`).

| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/api/workspaces/{workspaceId}/tags?search=&limit=` | The workspace's tags `[{ id, name, itemCount }]` (item count = live items the caller can see), sorted by name; `search` = part of the name, any case; `limit` 1–500 (default 100). Suggestions for the tag input and the options of the workspace list's tag filter. 404 when the caller cannot see the workspace (private-workspace filter, then `IWorkspaceAccessResolver`). Empty while the tag tables are missing. Requires `ActionItems.View` |
| GET | `/api/action-items/my-actions/tags` | My Actions filter options (D3): the tags on live items assigned to the caller, `[{ id, name, workspaceId, workspaceTitle, itemCount }]`, by workspace then name — the same name in two workspaces is two options. Empty while the tag tables are missing. Requires `ActionItems.View` |

**Rules** (`Application/Features/Tags/TagRules.cs`; client copy `tag-rules.util.ts`): trimmed, runs of white space
→ one space, duplicates dropped without regard to case (first spelling wins), at most 10 per item, 30 characters
each, no empty tags, commas or control characters. Validated by `ActionItemCreateValidator` /
`ActionItemUpdateValidator` (400) and again in the service (`TagRuleException`, 400).

### ProfileController (`/api/profile`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/me` | Current user's employee profile from KU directory |

### ActionItemUpdatesController (`/api/action-items/{actionItemId}`) — WO-2026-11 A-3
Action Updates replace comments on action items. The same routes exist at item level (`/updates…`) and
at sub-item level (`/sub-items/{subItemId}/updates…`).

| Method | Endpoint | Policy | Description |
|--------|----------|--------|-------------|
| GET | `/updates`, `/sub-items/{subItemId}/updates` | `ActionItems.View` | `{ actionItemId, subItemId, submittedCount, draftCount, items[] }` — every submitted update plus the caller's own drafts; drafts first (newest first), then submitted (newest submitted first). Item: id, actionItemId, subItemId, content, author*, isHighImportance, status (`draft` / `submitted`), isDraft, submittedAt, createdAt, updatedAt, `canEdit` (own draft only) |
| GET | `/updates/counts` | `ActionItems.View` | `{ actionItemId, item: { submittedCount, draftCount }, subItems: [{ subItemId, submittedCount, draftCount }] }` (sub-items with no visible update are left out) |
| POST | `/updates`, `/sub-items/{subItemId}/updates` | `ActionItems.Edit` | Body `{ content, isHighImportance, submit }`: a draft, or submitted straight away when `submit` is true. 201 |
| PUT | `…/updates/{updateId}` | `ActionItems.Edit` | Edit my draft `{ content, isHighImportance }` |
| POST | `…/updates/{updateId}/submit` | `ActionItems.Edit` | Submit my draft (one-way) |
| DELETE | `…/updates/{updateId}` | `ActionItems.Edit` | Soft-delete my draft. 204 |

**Status codes:** 404 when the action item or sub-item cannot be seen (deleted, private workspace the caller
is not part of, or a sub-item of another item) and when the update is not visible to the caller — someone
else's draft is never revealed; 409 (`ActionItemUpdateLockedException`) for an edit, submit or delete of a
submitted update, for every role including Admin; 400 from FluentValidation (`CreateActionUpdateValidator` /
`EditActionUpdateValidator`: text required, ≤ 2,000 characters after trimming). Allowed whatever the action
item's status (Done / Cancelled included) and while sub-item edits are locked.

**Rules** (`ActionItemUpdateService`, `Application/Features/ActionItemUpdates`): text trimmed; a submitted update
is checked before the author, so the answer is the same for everyone; nothing uses `IgnoreQueryFilters()` —
visibility comes from the query filters on `ActionItem`, `ActionItemSubItem` and `ActionItemUpdate`. Notifications
are sent only when an update is submitted (create with `submit`, or `/submit`), in the background, through
`IWorkflowNotificationHelper.NotifyActionUpdateSubmittedAsync`. Updates are never counted by `DashboardRules`,
stats, dashboards or reports.

### ActionItemSubItemsController (`/api/action-items/{actionItemId}/sub-items`) — WO-2026-11 A-2
| Method | Endpoint | Policy | Description |
|--------|----------|--------|-------------|
| GET | `/` | `ActionItems.View` | `{ actionItemId, parentStartDate, parentDueDate, parentAcceptsChanges, totalCount, doneCount, items[] }`, items by `sortOrder`. Each item: title, description, start / end, sortOrder, isDone, doneAt, doneBy*, assignees, `isOutsideParentDates` |
| POST | `/` | `ActionItems.Edit` | Add at the end. Body `{ title, description?, startDate?, endDate, assigneeIds[] }` (dates `yyyy-MM-dd`). 201 with the sub-item |
| PUT | `/{subItemId}` | `ActionItems.Edit` | Replace title, description, dates and the whole assignee list |
| DELETE | `/{subItemId}` | `ActionItems.Edit` | Soft delete; the remaining order is re-densified. It stays deleted when the parent is later deleted and restored |
| PATCH | `/{subItemId}/done` | signed in, then `ActionItems.Edit` **or** assigned to that sub-item (else 403) | Body `{ isDone }`. Sets / clears `DoneAt` + `DoneByUserId`. The parent's `Progress` is not recalculated (Q10) |
| PUT | `/reorder` | `ActionItems.Edit` | Body `{ subItemIds[] }` — every live sub-item once, in the new order |

**Status codes:** 404 when the caller cannot open the parent (deleted, or a private workspace the caller
is not part of) or the sub-item is not the parent's; 409 (`SubItemParentLockedException`) for any
write while the parent is Done or Cancelled; 400 with the reason in `message` for a rule failure
(controller-level catch, so the text survives the Production exception middleware); FluentValidation
400 for field rules (title required ≤ 255, description ≤ 5000, end required, assignee ids non-empty,
reorder ids unique). Visibility is the same as `GET /api/action-items/{id}` (query filters only; no
`IWorkspaceAccessResolver` check, because project managers are in the assignee pool but not in that resolver).

**Rules** (`ActionItemSubItemService`, pure parts in `ActionItemSubItemRules`; the client copy is
`shared/utils/sub-item-dates.util.ts` — change both together):
- One level only (a sub-item has no sub-items). `StartDate` optional, `EndDate` required, both stored as calendar days.
- Dates within the parent's planned dates: end ≥ start; neither date after the parent's planned end; neither before the
  parent's planned start when it has one. Checked on create, and on update only when a date changes (both dates then) —
  a sub-item left outside by a later change of the parent's dates still accepts other edits and ticking.
- Working-day rule (C-3): `EnsureWorkingDaysAsync(parent.WorkspaceId, …)` with fields "Sub-item start" / "Sub-item end";
  only created or changed dates.
- Assignees: users **being added** must be in `IWorkspaceService.GetAssignableUsersAsync(parent.WorkspaceId)` (active
  admins, members and PMs — the parent's picker pool); someone already assigned who left that pool may stay. An empty list is allowed.
- No add / change / tick / reorder / delete while the parent is Done or Cancelled (409). Sub-items are not frozen by the
  project date freeze and never go through the approval workflows; a parent date change is never blocked by its sub-items.
- Notifications (fire-and-forget in a new scope, never failing the save) through `IWorkflowNotificationHelper`:
  `NotifySubItemAssignedAsync` to users newly added, `NotifySubItemCompletedAsync` when ticked done (not when unticked)
  to the parent's creator, the parent's assignees and the sub-item's other assignees. The actor is never notified;
  inactive users are skipped. In-app type `ActionItem`, action types `SubItemAssigned` / `SubItemCompleted`, link
  `/actions/{parentId}/view`; e-mail templates `ActionItem.SubItemAssigned` / `ActionItem.SubItemCompleted`.

**Delete / restore with the parent** (`ActionItemSubItemCascade`, decision D2): `ActionItemService.DeleteAsync` and
`ProjectService.DeleteAsync` soft-delete the live sub-items of the deleted items with `DeletedWithParent = true`; the two
restore paths restore exactly those and clear the flag.

**Private workspaces:** `ActionItemSubItem` and `ActionItemSubItemAssignee` have query filters that repeat the
`ActionItem` rule through the parent (not deleted; parent not deleted; parent's workspace not private, or the user is one
of its admins / members). The cascade queries use `IgnoreQueryFilters()` and re-apply the rule with
`WhereWorkspaceVisibleTo` (new `IQueryable<ActionItemSubItem>` overload). The notification helper reads one sub-item by id
with `IgnoreQueryFilters()` because it runs after the request.

### ActionItemWorkflowController (`/api/action-items/workflow`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/date-change-request` | Create date change request (dates frozen on standalone items). Requested dates that differ from the item's current ones: Refused with 400 when a created or changed date is not a working day in the workspace calendar (WO-2026-11 C-3, see "Working-day rule" below). Checked here, at request time; approving (`PUT /requests/{requestId}/review`) applies the request as it stands |
| POST | `/status-change-request` | Create status change request (terminal transitions require approval). WO-2026-11 P-2 (D12): both request routes re-apply the private-workspace rule and the deletion flag after `IgnoreQueryFilters` (before: any item by id) and need the right to work on the item; so do `/escalate` and `/give-direction`; the reviewer-id queries and `can-review` re-apply the private rule |
| PUT | `/requests/{requestId}/review` | Approve or reject a workflow request. Approving a status change also records the actual dates (approved Done → actual end = the approval day; WO-2026-11 A-1). **Project items (WO-2026-11 P-4b, D1 / D2):** only the project's managers review (403 `ProjectRequestReviewersOnly`), never the requester (403 `OwnRequest`); approving a date request is refused when the project has closed since (409) and re-checks nesting (400); the applied change is recorded under the project's schedule changes by the reviewer with the request's reason (cause ApprovedRequest). Standalone items unchanged (creator, assignees' line managers) |
| GET | `/pending-reviews` | Get pending requests for current user to review |
| GET | `/my-requests` | Get requests created by current user |
| GET | `/action-item/{actionItemId}` | Get all workflow requests for an action item |
| GET | `/pending-summary` | Get pending request counts for badge |
| POST | `/escalate` | Trigger escalation workflow with notifications |
| POST | `/give-direction` | Give direction on escalated item. Stored as a **submitted**, high-importance action update `[Direction] …` (WO-2026-11 A-3); notifies the creator and assignees in-app and by e-mail with the seeded `ActionItem.DirectionGiven` template (before A-3 the code used the unseeded key `Workflow.DirectionGiven`, so the e-mail was skipped). WO-2026-11 P-2b (B4): only the item's creator, a line manager (HR supervisor) of an assignee or whoever manages its project — standalone: creator, line manager, the workspace's admins, Admin — never as an assignee (403 `DirectionOnly` / `StandaloneDirectionOnly`); **409** (`ActionItemNotEscalatedException`) when the item is not escalated |
| GET | `/can-review/{actionItemId}` | Check if current user can review requests. P-4b: on a project item true for its managers when a pending request is not their own; `/pending-reviews` and `/pending-summary` follow the same rule. Request notifications for project items go to the lead PM, additional PMs and workspace admins |

### ProjectWorkflowController (`/api/projects/workflow`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/submit` | Submit project for start-approval (Draft → PendingApproval). WO-2026-11 P-4: **no phase requirement and no minimum** — a project with no milestones (or with milestones without a phase) can be submitted; `validate-submit` dropped the same two checks; the other checks unchanged. WO-2026-11 P-2 (D3): the lead PM **or an additional PM** may submit; P-2b (B5): **also the Admin role** (`ProjectAccess.CanSubmit`; 400 "Only the project's project managers or an Admin can submit it for approval." otherwise, also from `validate-submit`); routing, reviewers, notifications and the operational self-approval are unchanged (the request names the lead PM; the submitter is stored as `RequestedByUserId`, as for an additional PM). An empty chain or a missing / inactive first approver is refused as before, now **422 with the reason in `message`** also in production (P-2b step 2 — the controller answers it; before, `ExceptionMiddleware` said only "Unprocessable Entity" there). **`validate-submit`** also names an inactive (or removed) first approver (`ProjectWorkflowService.FirstApproverInactiveMessage`) — routing, reviewers and the phase rules unchanged. Approval e-mails HTML-encode every value (P-2b fix 7) |
| PUT | `/requests/{requestId}/review` | Approve or reject a project approval request |
| GET | `/project/{projectId}` | Get all approval requests for a project |
| GET | `/pending-reviews` | Get pending approval requests for current user to review. **`Projects.View`** (P-2, D11) |
| GET | `/my-requests` | Get approval requests submitted by current user. **`Projects.View`** (P-2, D11) |
| GET | `/pending-summary` | Get pending project approval count for badge. **`Projects.View`** (P-2, D11). P-2b (fix 8): counts only requests on projects the caller can see (the same rows `pending-reviews` lists) |
| GET | `/can-review/{projectId}` | Check if current user can review a project. **`Projects.View`** (P-2) |

### StrategicPlanWorkflowController (`/api/strategic-plans/workflow`)
Mirrors the project workflow controller for strategic plans (CR-001-D + CR-001-E + CR-001-G). **Reviewer routing**: when the plan has a configured approval chain (`PUT /api/strategic-plans/{id}/approvers`), the workflow uses sequential multi-level approval — only the level-1 reviewer gets a Pending request; on each Approve a new Pending row is created for level N+1 and the previous row is marked Approved; the plan only flips to `Approved` on the **final-level** approval. Rejection at any level rolls the plan back to `Draft`. With **no chain configured**, falls back to the legacy single-level resolver (`IApprovalAuthorityResolver` → level-3 ancestor's head). **Submitter cannot be an approver**: `Submit` and `RequestRevision` reject (400) when the submitter appears anywhere in the chain (listing the offending levels) or when the level-3 fallback head is the submitter — the chain must be fixed before the request can be routed. The mid-flight advance (next-level approval) re-runs the same check as a safety net in case the chain is edited during an in-flight workflow. **CR-001-G (draft model)**: a Revision request now points at a *draft* plan row (created via `POST /api/strategic-plans/{id}/drafts`), not the published plan. The published plan is **permanently locked** once Approved — edits live exclusively on the draft. `RequestRevisionAsync` requires the caller to be the draft's `CreatedBy` and flips the draft's `Status` to `PendingApproval`. `ReviewAsync` distinguishes Initial (request → published plan) vs Revision (request → draft); on final-level approval of a Revision it calls `IStrategicPlanDraftService.PromoteDraftAsync` which merges the draft graph back into the published row (field-level update on each entity with `OriginalXxxId`, new rows promoted by re-parenting, removed rows soft-deleted on published — with the linked-project guard re-running on each soft-delete) and hard-deletes the draft graph. Rejection sends the draft back to `Status = Draft` so the submitter can edit + resubmit (chain resets to level 1 on next submit). Chain config lives on the published plan only — drafts inherit it.
| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/submit` | Submit a Draft plan for initial approval. Validates: at least one objective + one KPI per objective; if no chain is configured, the level-3 head must be configured. Stamps `Level=1` and `TotalLevels=chain.Count` (or `1` for the fallback path) on the resulting request row |
| POST | `/request-revision` | Open a Revision request against an Approved plan (CR-001-E). Same multi-level routing as `/submit` — single in-flight revision at a time |
| PUT | `/requests/{requestId}/review` | Approve / reject an Initial or Revision request (reviewer or Admin). Comment required on rejection. Multi-level: a non-final-level Approve creates the next-level Pending row + sends a Submit-style notification to the next approver, leaving plan-level state alone |
| GET | `/plan/{planId}` | All approval requests for a plan (history) |
| GET | `/pending-reviews` | Pending requests where current user is the assigned reviewer (or Admin sees all) |
| GET | `/my-requests` | Requests submitted by the current user |
| GET | `/pending-summary` | Pending count for the header badge aggregator |
| GET | `/can-review/{planId}` | Whether the current user can review the plan's latest pending request |
| GET | `/lock-state/{planId}` | `{ planId, status, isLocked, pendingRevisionId }` — drives the lock banners on the Strategy page |

### KpiActualsController (`/api/kpis/actuals`)
CR-001-F. Period-aware CRUD for `KpiActual` plus evidence document operations. All endpoints are scope-filtered through `IStrategicScopeService` based on the parent KPI's org unit.
| Method | Endpoint | Permission | Description |
|--------|----------|------------|-------------|
| GET | `/by-kpi/{kpiId}?year=` | `KpiActuals.View` | All actuals for a KPI in the given year (history, all targets) |
| GET | `/grid?kpiTargetId=&year=` | `KpiActuals.View` | One row per period slot for a target (Q1..Q4 / H1..H2 / Annual) with `current` actual + period-end metadata |
| GET | `/history?kpiTargetId=&periodType=&periodIndex=&year=` | `KpiActuals.View` | Full history (including rejected) for a single (target, period, year) slot |
| GET | `/{id}` | `KpiActuals.View` | Single actual with target/KPI context |
| POST | `/` | `KpiActuals.Create` | Create a Draft. 409 if an active (non-rejected) actual exists for that slot |
| PUT | `/{id}` | `KpiActuals.Edit` | Update Draft (rejected once `Status != Draft`) |
| DELETE | `/{id}` | `KpiActuals.Edit` | Soft-delete Draft |
| GET | `/{id}/documents` | `KpiActuals.View` | List evidence (delegates to `DocumentService`) |
| POST | `/{id}/documents` | `KpiActuals.Edit` | Upload evidence; 10-doc cap (409 on overflow), scope-gated for Strategy Editors |
| DELETE | `/{id}/documents/{documentId}` | `KpiActuals.Edit` | Remove evidence |

### KpiActualsWorkflowController (`/api/kpis/actuals/workflow`)
CR-001-F. The actual itself is the workflow record — no separate request entity. Reviewer is resolved at submit time via `IApprovalAuthorityResolver` (level-3 head). Mirrors the strategic-plan workflow shape.
| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/submit` | Submit a Draft. 400 if the period has not yet ended (`KpiPeriodCalendar`); 409 if no level-3 head configured |
| PUT | `/requests/{actualId}/review` | Approve / reject. Comment required on reject. Rejected is final (submitter must create a new draft) |
| GET | `/pending-reviews` | Pending actuals where current user is the assigned reviewer (or Admin sees all) |
| GET | `/my-requests` | Actuals the current user submitted or created |
| GET | `/pending-summary` | `{ pendingKpiActuals }` for the header badge aggregator |
| GET | `/can-review/{actualId}` | Whether the current user can review the actual |

### ReportsController (`/api/reports`)
| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/export-csv` | Export filtered action items to CSV. A cell starting with `=`, `+`, `-`, `@`, a tab or a carriage return is written as text — leading apostrophe, quoted (`CsvExportHelper`, CsvHelper `InjectionOptions.Escape`, 2026-12-06) |
| GET | `/summary` | KPI summary statistics |

---

## Database Entities (49 Entities)

### Core Entities

#### ActionItem
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| ActionId | string | Human-readable code (ACT-001), auto-generated |
| Title | string | Action item title |
| Description | string | Detailed description |
| WorkspaceId | Guid (FK) | Parent workspace (required) |
| ProjectId | Guid? (FK) | Linked project (nullable) |
| MilestoneId | Guid? (FK) | Linked milestone (nullable) |
| IsStandalone | bool | True when not linked to a project. Set by the server from `ProjectId` (WO-2026-11 A-1b, `ActionItemStandalone`); never taken from the client |
| Priority | enum | Low, Medium, High, Critical |
| Status | enum | ToDo, InProgress, InReview, Done, Overdue, Deferred, Cancelled |
| StartDate | DateTime? | Planned start (shown as "Planned start") |
| DueDate | DateTime | Planned end (required; shown as "Planned end") |
| ActualStartDate | DateTime? | Actual start (WO-2026-11 A-1): set on the first move into In Progress, editable. Calendar day at midnight |
| ActualEndDate | DateTime? | Actual end (A-1): set on the move into Done, cleared when the item leaves Done, editable while Done. Calendar day at midnight. Backfilled for Done items by `Add_ActionItem_ActualDates` |
| BaselineStartDate | DateTime? | Baseline planned start (WO-2026-11 P-4b): taken with the project's baseline, never changed; cleared when the item moves to another project (D8) |
| BaselineDueDate | DateTime? | Baseline planned end (P-4b). Null on a project item of a baselined project = "added after approval" |
| Progress | int | 0-100 (auto-clamped) |
| IsEscalated | bool | Escalation flag |
| CreatedByUserId | string? | User who created the item |
| CreatedAt | DateTime | UTC creation timestamp |
| UpdatedAt | DateTime | UTC last update timestamp |
| IsDeleted | bool | Soft delete flag |
| Source | ActionSource (int, default 0) | WO-2026-12 F-5: where the item came from — Manual (0), Meeting (1), Email (2), ProjectMilestone (3). Existing rows read Manual (migration `Add_ActionItemSource`) |
| SourceReference | string? (≤ 200) | F-5: e.g. "MoM 03-Nov"; trimmed, null when blank |
| SourceDate | DateTime? | F-5: the day of the meeting or e-mail (calendar day at midnight); not after today when set or changed |
| **Nav:** | | Workspace, Project, Milestone, Assignees, Escalations, Updates (A-3, was Comments), SubItems (A-2), Tags (A-5; loaded on their own, never included, so action-item queries work while the tag tables are missing) |

#### Tag (`Tags`) — WO-2026-11 A-5
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | `NEWID()` |
| WorkspaceId | Guid (FK → Workspaces, Restrict) | The workspace the tag belongs to — a tag never belongs to two |
| Name | string(30) | As first typed (trimmed, inner spaces collapsed) |
| NormalizedName | string(30) | Upper-case name; **unique with `WorkspaceId`**, so matching ignores case |
| CreatedAt / CreatedByUserId | audit | `CreatedByUserId` FK → AspNetUsers, Restrict |

Never deleted; a tag no item uses stays as a suggestion. **Query filter:** a private workspace's tags are visible to
its admins and members only (the `Workspace` rule); `CurrentUserId == null` is unrestricted.

#### ActionItemTag (`ActionItemTags`) — A-5
| Field | Type | Description |
|-------|------|-------------|
| ActionItemId | Guid (PK, FK → ActionItems, cascade) | |
| TagId | Guid (PK, FK → Tags, Restrict) | Indexed (tag filter, item counts) |

The tag is always of the item's workspace (kept by `ActionItemTagService`, including on a workspace move). Removing
a tag from an item deletes its link row, like `ActionItemAssignees`. **Query filter:** follows the item (deleted
item, private workspace). Code that reads links with `IgnoreQueryFilters()` re-applies
`WhereWorkspaceVisibleTo` (overload for `ActionItemTag`).

Migration `Add_ActionItemTags` (2026-11-25): creates the two tables, keys, FKs and indexes
(`IX_Tags_WorkspaceId_NormalizedName` unique, `IX_Tags_CreatedByUserId`, `IX_ActionItemTags_TagId`); no existing column
touched, no backfill; `Down()` drops the two tables. Verified on throwaway LocalDB databases (empty; and production-like
data one migration behind: action-item reads and saves on SQL Server while pending, all 49 existing tables, columns,
indexes and FKs identical after Up, Down drops only the two tables). **Production:** applied to production on 2026-11-25 at about 14:40 (UTC+4) with `dotnet ef database update` on request; verified read-only: 28 history rows, 0 pending, `Tags` and `ActionItemTags` present and empty with their 5 indexes and 4 foreign keys, the 130 other existing tables (incl. the CT_ / AA_ apps) identical in rows and checksums, columns, indexes and foreign keys unchanged, `ActionItems` 57 rows with the same checksum and SHA-256.

#### ActionItemSubItem (`ActionItemSubItems`) — WO-2026-11 A-2
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | `NEWID()` |
| ActionItemId | Guid (FK → ActionItems, cascade) | Parent action item |
| Title | string(255) | Required |
| Description | string? (≤ 5000, `nvarchar(max)`) | Optional |
| StartDate | DateTime? | Optional calendar day |
| EndDate | DateTime | Required calendar day |
| SortOrder | int | 1-based, dense within the parent |
| IsDone | bool | Default false |
| DoneAt | DateTime? | UTC time it was ticked; cleared when unticked |
| DoneByUserId | string(450)? (FK → AspNetUsers, Restrict) | Who ticked it |
| CreatedAt / CreatedByUserId / UpdatedAt / UpdatedByUserId | audit | |
| IsDeleted | bool | Soft delete (query filter, incl. the private-workspace rule through the parent) |
| DeletedWithParent | bool | True when deleted because the parent (or its project) was deleted; restoring the parent restores exactly these |
| **Index:** | | `(ActionItemId, SortOrder)`, `DoneByUserId` |

#### ActionItemSubItemAssignee (`ActionItemSubItemAssignees`) — A-2
| Field | Type | Description |
|-------|------|-------------|
| SubItemId | Guid (PK, FK → ActionItemSubItems, cascade) | |
| UserId | string(450) (PK, FK → AspNetUsers, Restrict) | Indexed (My Actions query) |

Migration `Add_ActionItemSubItems` (2026-11-24): creates the two tables, their FKs and indexes; no existing column
touched, no backfill; `Down()` drops the two tables. Verified on throwaway LocalDB databases (empty, and one holding
production-like rows migrated from `Add_ActionItem_ActualDates`: schema, indexes, FKs, row counts and checksums of all 47
existing tables identical before and after; `Down()` back to the previous migration leaves them identical too).
**Production:** applied to production on 2026-11-24 at 14:22 (UTC+4) by the API's startup `MigrateAsync` when the API was restarted from Visual Studio; verified read-only afterwards — 26 migrations applied, 0 pending, both tables with their 5 indexes and 4 foreign keys, `ActionItems` row count and status mix unchanged, the 29 existing e-mail templates byte-identical (the seeder added the 2 new ones and overwrote nothing).

#### ActionItemUpdate (`ActionItemComments`) — WO-2026-11 A-3
Replaces `ActionItemComment`; same table, which keeps its name.

| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | `NEWID()` |
| ActionItemId | Guid (FK → ActionItems, cascade) | The action item |
| SubItemId | Guid? (FK → ActionItemSubItems, **no cascade** — a second cascade path from ActionItems is refused by SQL Server; rows are only soft-deleted) | Set for an update on a sub-item; indexed |
| Content | string(2000) | Required |
| AuthorUserId | string(450) (FK → AspNetUsers, Restrict) | Author |
| IsHighImportance | bool | Default false |
| Status | int (`ActionItemUpdateStatus`) | Draft = 0, Submitted = 1. **Database default 1** (a row written by code older than A-3 is a submitted update); EF always sends the value (sentinel), so a draft is never turned into Submitted |
| SubmittedAt | DateTime? | UTC; null while a draft |
| CreatedAt / UpdatedAt | DateTime / DateTime? | `UpdatedAt` set when a draft is edited, submitted or deleted |
| IsDeleted | bool | Soft delete (drafts only) |

**Query filter:** hidden when deleted, when its action item or sub-item is deleted, in a private workspace the
user is not part of (same rule as `ActionItem`), and when it is **a draft of another user** — no query, Admin's
included, returns someone else's draft. `CurrentUserId == null` (system context) is unrestricted.

Migration `Add_ActionItemUpdates` (2026-11-25): adds the four columns, the index and the FK (additive; nothing dropped
or renamed). Backfill in `Up()`: (1) `UPDATE … SET Status = 1, SubmittedAt = CreatedAt WHERE SubmittedAt IS NULL` —
every existing row becomes a submitted update; (2) copy the action-item comments of the shared `Comments` table
(`RelatedEntityType = 'ActionItem'`, joined to `ActionItems`, soft-deleted items included) as submitted updates with
the same Id, `NOT EXISTS` by Id; `Comments` is neither changed nor deleted, and a comment whose action item no longer
exists stays only there. `Down()` drops the FK, the index and the four columns; copied rows stay. The same INSERT
with a read-only preview is in `ActionTracker.Infrastructure/Data/Scripts/A3-copy-action-item-comments.sql`
(re-runnable; a unit test keeps it identical to the migration). Verified on throwaway LocalDB databases (empty; and
production-shaped: 3 existing rows, 15 `Comments` rows incl. an Id clash, an orphan, a soft-deleted item, milestone
and project rows → 9 copied, the clash and the orphan skipped, every other table's rows and checksums identical,
the old columns of existing rows unchanged, a re-run copies 0, `Down()` + up keep all rows). **Production:** applied to production on 2026-11-25 at about 10:28 (UTC+4) with `dotnet ef database update` on request; verified read-only: 27 history rows, 0 pending, `ActionItemComments` 0 → 8 rows (all Submitted, `SubmittedAt = CreatedAt`, 1 high importance, 7 items, all 8 identical to their `Comments` rows), `Comments` (12), `ActionItems`, `ActionItemSubItems` and `EmailTemplates` byte-identical (SHA-256), copy preview now 0.

#### Project
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| ProjectCode | string | Auto-generated (PRJ-YYYY-001) |
| Name | string | Project name |
| Description | string | Description |
| WorkspaceId | Guid (FK) | Parent workspace |
| ProjectType | enum | Operational, Strategic — the global classification, labelled "Classification (global)" in the UI |
| InternalClassificationId | Guid? (FK → WorkspaceProjectClassifications, Restrict) | Optional internal classification of the project's own workspace (WO-2026-11 P-1) |
| ProjectStatus | enum | Draft, Active, OnHold, Completed, Cancelled, PendingApproval |
| StrategicObjectiveId | Guid? (FK) | Required when Strategic type |
| Priority | enum | Low, Medium, High, Critical |
| ProjectManagerUserId | string (FK) | Project manager |
| OwnerOrgUnitId | Guid? (FK) | Owning department/org unit. WO-2026-12 F-6: settable on POST / PUT (a live org unit; PUT missing keeps, `clearOwnerOrgUnit` removes); decides the project's office scope and department (AM-1) |
| PlannedStartDate | DateTime | Planned start |
| PlannedEndDate | DateTime | Planned end |
| ActualStartDate | DateTime? | Set when status changes to Active |
| ActualEndDate | DateTime? | Actual end (2026-12-08): set to today (workspace calendar's time zone) when the project moves to Completed, unless the same PUT sends it; while Completed the PUT can correct it (missing keeps). Only a Completed project has one; not after today, not before the actual start (`ProjectActualDates`). Calendar day at midnight. Completed projects from before the column have none |
| ApprovedBudget | decimal? | Budget amount (AED) |
| Currency | string | Always "AED" |
| BaselinePlannedStartDate | DateTime? | Baseline planned start (WO-2026-11 P-4b): taken on the final approval (operational: submit), never changed afterwards |
| BaselinePlannedEndDate | DateTime? | Baseline planned end (P-4b). Not null = the project has a baseline (`ProjectBaseline.Has`) |
| IsBaselined | bool | Set with the baseline on approval / operational submit. `Add_ScheduleBaseline` sets it where the backfill gives a project a baseline (D5). Who may change planned dates is keyed on the status and the caller (`ProjectContentRules.PlannedDatesEditable`), not on this flag |
| IsDeleted | bool | Soft delete (cascades to milestones/items) |
| **Nav:** | | Workspace, StrategicObjective, InternalClassification (P-1), ProjectManager (the **lead** PM — WO-2026-11 P-2), OwnerOrgUnit, Sponsors, People (P-2: additional PMs, viewers, team members), Risks |

Migration `Add_Project_ActualEndDate` (2026-12-08) — one nullable `datetime2` column on `Projects`, no backfill (existing Completed
projects keep an empty actual end). Verified on LocalDB: Up adds only that column, 0 pending, Down gives back an identical schema.
**Applied to ActionsCenter 2026-12-08 07:41 UTC (~11:41 UTC+4)** under AM-7 with a before / after comparison: migration history 37 → 38,
one column more, the column empty, the `Projects` rows' checksum and every other table's unchanged. **While pending** (this code on a
database without the column) every project read fails with SQL 207 — project lists, My Projects, the project page and every query
that loads projects: migrate first, then start (older code ignores the column).

#### ProjectMember (`ProjectMembers`) — WO-2026-11 P-2
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | `NEWID()` |
| ProjectId | Guid (FK → Projects, cascade — projects are only soft-deleted) | |
| UserId | string(450) (FK → AspNetUsers, Restrict) | Indexed (the role lookup) |
| Role | int (`ProjectMemberRole`) | ProjectManager = 1 (additional PM), Viewer = 2, TeamMember = 3 |
| AddedAt / AddedByUserId | DateTime (`GETUTCDATE()`) / string(450)? | |
| **Unique index:** | | `(ProjectId, UserId, Role)` |

The lead PM stays in `Projects.ProjectManagerUserId` and sponsors in `ProjectSponsors`; neither is a row here. No query filter (the
private-workspace filters read this table); no soft delete — removing a person deletes the row, like `WorkspaceMembers` /
`ProjectSponsors`, so access ends on the next request.

Migration `Add_ProjectMembers` (2026-11-26): creates the table, its PK, the unique index, `IX_ProjectMembers_UserId` and the two FKs; no
existing column touched, **no backfill** (the lead PM and sponsors are read where they are). `Down()` drops the table. Verified on
throwaway LocalDB databases (empty; production-like data one migration behind: every existing table, column, index and FK identical
after Up, the filters on SQL Server, the unique index, Down restores the previous schema). **Applied to production 2026-11-26 (~13:54 UTC+4)**: `Projects`, `ProjectSponsors`, `Workspaces` and `ActionItems` kept the same rows and checksums, every existing column, index and FK is unchanged, the new table is empty with its PK, indexes and FKs, 0 pending. With this
code the API fails on every signed-in request that touches a workspace, project, milestone, risk or action item while the table is
missing (SQL 208 — the filters look up the caller's project roles); system context works. Apply the migration first, then restart:
older code ignores the new table.

#### WorkspaceProjectClassification (`WorkspaceProjectClassifications`) — WO-2026-11 P-1
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | `NEWID()` |
| WorkspaceId | Guid (FK → Workspaces, Restrict) | The workspace that defines it; never moves |
| Name | string(100) | Trimmed, inner white space collapsed |
| NormalizedName | string(100) | Upper-case name; **unique with `WorkspaceId` among rows with `IsDeleted = 0`** |
| SortOrder | int | 1-based, dense among live rows (re-densified on delete) |
| IsActive | bool (default 1) | False = kept on projects that have it, not offered for new choices |
| IsDeleted | bool (default 0) | Soft delete; refused while any project (also a soft-deleted one) uses it |
| CreatedAt / CreatedByUserId / UpdatedAt / UpdatedByUserId | audit | |
| **Indexes:** | | `(WorkspaceId, NormalizedName)` unique filtered `[IsDeleted] = 0`; `(WorkspaceId, SortOrder)` |

**Query filter:** deleted rows hidden; a private workspace's classifications visible to its admins and members only (the
`Workspace` rule — the workspace's own filter also hides them through the required `Workspace` link). `CurrentUserId ==
null` is unrestricted.

Migration `Add_WorkspaceProjectClassifications` (2026-11-25): creates the table (PK, 2 indexes, FK to `Workspaces`) and adds
the nullable column `Projects.InternalClassificationId` with `IX_Projects_InternalClassificationId` and
`FK_Projects_WorkspaceProjectClassifications_InternalClassificationId` (NO ACTION); no backfill, no existing column changed;
`Down()` removes exactly these. Verified on throwaway LocalDB databases (empty; production-like data one migration behind:
all 51 existing tables identical in rows and checksums, columns / indexes / foreign keys only gain the new ones, `Down()`
restores the previous schema exactly; the new queries run on SQL Server). **Applied to production 2026-11-26 (~08:30 UTC+4)**; a read-only before / after check
found only `__EFMigrationsHistory` and the new objects changed. With this code the
API cannot run on a database without the migration: every query that loads a `Project` entity — project, milestone, risk
and approval pages and every action-item list / page / save (they include the item's project) — fails with SQL error 207.
Apply the migration first, then restart: older code ignores the new nullable column and table (verified).

#### Milestone
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| MilestoneCode | string | Auto-generated (MS-YYYY-001) |
| Name | string | Milestone name |
| ProjectId | Guid (FK) | Parent project |
| SequenceOrder | int | Display order |
| PlannedStartDate | DateTime | Planned start |
| PlannedDueDate | DateTime | Planned due date |
| ActualCompletionDate | DateTime? | Actual completion |
| IsDeadlineFixed | bool | Hard deadline flag |
| Phase | `ProjectPhase?` (int, nullable) | Optional since WO-2026-11 P-4 (null = "No phase"). Column default 1 kept for older code; `ValueGeneratedNever` so EF always writes the value, NULL included |
| IsGeneral | bool (default false) | The project's General milestone (P-4) — at most one live per project: filtered unique index `IX_Milestones_ProjectId_General` (`[IsGeneral] = 1 AND [IsDeleted] = 0`) |
| IsGate | bool (default false) | A gate — a decision point, drawn as a diamond on the Gantt (WO-2026-12 F-1). Never on the General milestone; set by whoever manages the project; outside the baseline and the schedule-change history |
| IsKeyMilestone | bool (default false) | A key milestone (WO-2026-12 F-1). Same rules as `IsGate` |
| Status | enum | NotStarted, InProgress, AtRisk, Completed |
| CompletionPercentage | decimal | 0-100% |
| ApproverUserId | string? | Formal sign-off approver |
| BaselinePlannedStartDate | DateTime? | Baseline start — taken with the project's baseline (WO-2026-11 P-4b; before: the removed `POST /baseline` and the approval), never changed |
| BaselinePlannedDueDate | DateTime? | Baseline due (P-4b). Null in a baselined project = "added after approval" |
| IsDeleted | bool | Soft delete flag |
| **Nav:** | | Project, Approver |

Migration `Add_Milestone_General_OptionalPhase` (WO-2026-11 P-4, 2026-11-30 — **applied to production 2026-11-30 (~13:03 UTC+4) on request**; rows, phases and checksums of `Milestones`, `Projects`, `ActionItems` verified unchanged): `Phase` → nullable
(default 1 kept), `IsGeneral` bit NOT NULL default 0, the filtered unique index; no backfill. Down turns NULL phases into 1 (Initiation),
then drops the index and the column and makes `Phase` NOT NULL again. While pending, the API with this code fails on every query that
reads milestones (SQL 207 `IsGeneral`) — incl. every action-item list (they include the milestone): migrate first, then restart. Older code
runs on the migrated schema until a milestone without a phase exists (it cannot read the NULL).

Migration **`Add_MilestoneGates_RiskKind`** (WO-2026-12 F-1, `20261207061716`): `Milestones.IsGate` and `Milestones.IsKeyMilestone` (bit NOT NULL
default 0) and `ProjectRisks.Kind` (int NOT NULL default 0 = Risk); no index, no backfill beyond the defaults; Down drops the three
columns. Verified on throwaway LocalDB databases (empty, and one migration behind with rows: every existing column of every row
identical, older-code INSERTs without the new columns accepted with the defaults, Down restores). **Applied to ActionsCenter 2026-12-07
(~11:12 UTC+4)** (AM-7: the working database) after a read-only before snapshot; after: only `__EFMigrationsHistory` (33 → 34 rows, all
apps) and the three columns (1,625 → 1,628 columns, all apps) changed — the 64 tables of this app the same rows and checksums, SHA-256 over
every row of `Milestones` (existing columns), `ProjectRisks`, `Projects`, `ActionItems`, `Workspaces` identical, column / index / FK /
check hashes identical; 15 milestones both flags 0, 3 risks Kind 0. **While pending, this code fails** on every query that loads a whole
`Milestone` (milestone lists and pages, the project page, every action-item list or save that includes the milestone) and on the whole risk
register (SQL 207); the risk dashboard widgets and comments / files on risks keep working (projections). **Migrate first, then start**:
older code ignores the new columns and its INSERTs get the defaults (verified on ActionsCenter: the pre-F-1 build answered all 78 project,
milestone, risk and action-item reads and the same dashboard data byte for byte).

#### ProjectScheduleChange (`ProjectScheduleChanges`) — WO-2026-11 P-4b
One change of a planned date after the project's baseline (AM-6 rule 6). Written only through `ScheduleChangeLog.Record` (nothing before
the baseline, nothing for a same-day value); never edited or deleted by the app. Query filter: follows the project (soft delete and the
private-workspace rule incl. project people).
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| ProjectId | Guid (FK, Restrict) | The project whose schedule changed |
| RecordType | `ScheduleChangeRecordType` (int) | Project (1), Milestone (2), ActionItem (3) |
| RecordId | Guid | The project, milestone or item (no FK — the row outlives a deleted record) |
| RecordCode | string (50) | Code at the time (PRJ- / MS- / ACT-) |
| RecordName | string (255) | Name / title at the time |
| OldStartDate / OldEndDate | DateTime? / DateTime | Planned dates before the change |
| NewStartDate / NewEndDate | DateTime? / DateTime | Planned dates after the change |
| ChangedByUserId | string? (FK `AspNetUsers`, Restrict) | Who changed it (null = system) |
| ChangedAt | DateTime | UTC, default `GETUTCDATE()` |
| Reason | string? (2000) | The reason given (≤ 1,000 accepted from the API; an approved request's reason) |
| Cause | `ScheduleChangeCause` (int) | Direct (1), ApprovedRequest (2), FollowsProject (3 — General following the project), WidenedForItem (4 — General widened for an item), FollowsMilestone (5 — an item moved with its milestone, WO-2026-11 P-3) |
| WorkflowRequestId | Guid? | The approved date-change request (cause ApprovedRequest) |
| **Nav:** | | Project, ChangedBy |

Indexes `(ProjectId, ChangedAt)`, `(RecordType, RecordId)`, `ChangedByUserId`.

Migration `Add_ScheduleBaseline` (WO-2026-11 P-4b, 2026-11-30 — verified on LocalDB, **applied to production 2026-12-01 (~11:12 UTC+4) on request**; 3 projects, 10 milestones and 13 items backfilled, `IsBaselined` 0 → 1 on PRJ-2026-021 / 023, everything else unchanged): adds
`Projects.BaselinePlannedStartDate` / `BaselinePlannedEndDate`, `ActionItems.BaselineStartDate` / `BaselineDueDate` (nullable datetime2) and
the table above. Backfill for projects with status Active / On Hold / Completed / Cancelled (2–5; soft-deleted rows included): fills only
empty baseline values from the current planned dates — projects, their milestones (each column on its own, `COALESCE`), their items —
and sets `IsBaselined = 1` where it was 0 and the project now has a baseline (D5, the one existing value changed). Draft and Pending
Approval projects are untouched. Down drops the table and the four columns (`IsBaselined` stays 1). While pending, the API with this
code fails on every query that reads projects or action items (SQL 207): **migrate first, then restart**; older code ignores the new
nullable columns and the table.

#### ProjectStatusUpdate (`ProjectStatusUpdates`) — WO-2026-12 F-2
A status update of a project. Query filter: `!IsDeleted && !Project.IsDeleted`, draft privacy (`Status == Submitted || AuthorUserId ==
CurrentUserId`, null user = system) and the project's private-workspace clause.

| Field | Type | Description |
|-------|------|-------------|
| Id | Guid | PK |
| ProjectId | Guid | FK → Project (`Restrict`) |
| ReportDate | datetime2 | The day the update describes (not after today in the workspace calendar's time zone) |
| Done / Next / Blockers | nvarchar(4000)? | Trimmed text; at least one of the five texts is required |
| HeadlineIssue / AskOfSponsor | nvarchar(200)? | Trimmed text |
| Status | `ProjectStatusUpdateStatus` (int) | Draft (0), Submitted (1) — one-way |
| SubmittedAt | datetime2? | UTC; null while a draft |
| AuthorUserId | string(450) | FK → AspNetUsers (`Restrict`) |
| CreatedAt / UpdatedAt | datetime2 / datetime2? | Audit |
| IsDeleted | bool | Soft delete — drafts only |

Indexes `(ProjectId, Status, SubmittedAt)`, `AuthorUserId`, filtered unique `IX_ProjectStatusUpdates_OneDraftPerAuthor` (`ProjectId,
AuthorUserId` where `[Status]=(0) AND [IsDeleted]=(0)`).

#### ProjectStatusUpdateRequest (`ProjectStatusUpdateRequests`) — WO-2026-12 F-2
One "Request status update": `Id`, `ProjectId` (FK → Project, `Restrict`), `RequestedByUserId` (FK → AspNetUsers, `Restrict`),
`RequestedAt` (UTC). Never changed or deleted by the app; holds the 24-hour rule and the project's "last request". Query filter:
`!Project.IsDeleted` + the project's private-workspace clause. Indexes `(ProjectId, RequestedAt)`, `RequestedByUserId`.

Migration `Add_ProjectStatusUpdates` (WO-2026-12 F-2) — the two tables above, no change to an existing table, no backfill. Verified on
LocalDB (empty database; one migration behind with data — existing hashes equal after Up and after Down; 6 parallel drafts → 1 saved +
5 × 409; 20 parallel requests → 1 recorded). **Applied to ActionsCenter 2026-12-07 (09:42 UTC, ~13:42 UTC+4)** under AM-7: history
34 → 35 rows (27 of ours), tables 155 → 157, columns 1,628 → 1,646 (4 + 14), both new tables empty with trusted foreign keys and the
filtered index as above; every other table's schema hash and row checksum unchanged. The template `Project.StatusUpdateRequested` was
inserted by `EmailTemplateSeeder` on the next API start (34 → 35 templates). **While pending** (this code on a database without the tables)
every response that builds project responses fails with SQL 208 — `GET /api/projects` (lists, My Projects, workspace project lists),
`GET /api/projects/{id}` and the answers of `POST` / `PUT /api/projects` (**the save itself succeeds, then 500**) — and the new routes;
everything else works. **Migrate first, then start**; older code ignores the new tables. Down drops both tables.

#### ProjectDecision (`ProjectDecisions`) — WO-2026-12 F-3
A decision a project needs. Query filter: `!IsDeleted && !Project.IsDeleted` and the project's private-workspace clause (with the
project-role parameters) — a deleted project's decisions are hidden and come back with it.

| Field | Type | Description |
|-------|------|-------------|
| Id | Guid | PK (`NEWID()`) |
| ProjectId | Guid | FK → Project (`Restrict`) |
| DecisionCode | nvarchar(20) | DEC-NNN per project; unique `(ProjectId, DecisionCode)` over every row, deleted ones included — never reused |
| Title | nvarchar(255) | Required, trimmed |
| Description | nvarchar(4000)? | Trimmed |
| ImpactIfLate | nvarchar(500)? | Trimmed |
| NeededByDate | datetime2? | Optional, the day; a working day of the workspace's calendar when set or changed |
| MilestoneId | Guid? | FK → Milestone (`Restrict`), a milestone of the same project |
| DecisionOwnerUserId | string(450) | FK → AspNetUsers (`Restrict`) — someone who already sees the project (Q7) |
| Status | `ProjectDecisionStatus` (int) | Pending (0), Decided (1), Withdrawn (2) — **concurrency token** |
| RaisedByUserId / RaisedAt | string(450) / datetime2 | FK → AspNetUsers (`Restrict`); UTC (`GETUTCDATE()`) |
| DecisionText | nvarchar(4000)? | The decision; set when decided |
| DecidedByUserId / DecidedAt | string(450)? / datetime2? | FK → AspNetUsers (`Restrict`) |
| WithdrawnByUserId / WithdrawnAt | string(450)? / datetime2? | FK → AspNetUsers (`Restrict`) |
| CreatedAt / UpdatedAt | datetime2 / datetime2? | Audit |
| IsDeleted | bool | Soft delete — pending decisions only — **concurrency token** |

Indexes: unique `(ProjectId, DecisionCode)`, `(ProjectId, Status)`, `(DecisionOwnerUserId, Status)` (My Approvals), and one per foreign key.

Migration `Add_ProjectDecisions` (WO-2026-12 F-3) — the table above, no change to an existing table, no backfill. Verified on LocalDB
(empty database; one migration behind with data — the 64 existing tables identical after Up, and after Down; the service on SQL Server:
DEC codes, 5 parallel raises → 5 codes, a duplicate code → SQL 2601, two writes on one state → one wins, private-workspace 404s).
**Applied to ActionsCenter 2026-12-07 (~16:05 UTC+4)** under AM-7: history 35 → 36 rows (28 of ours), tables 157 → 158, columns
1,646 → 1,666, the new table empty with its 8 indexes and 6 trusted foreign keys; every other table's schema hash and row checksum
unchanged. The templates `Project.DecisionRaised` / `Project.DecisionDecided` were inserted by `EmailTemplateSeeder` on the next API start
(35 → 37 templates). **While pending** (this code on a database without the table) only the decision routes fail with SQL 208 — every
project page load shows a 500 toast from the Decisions count, the Decisions view and My Approvals → Decisions fail; project responses
and everything else work. **Migrate first, then start**; older code ignores the new table. Down drops it.

#### ProjectDependency (`ProjectDependencies`) — WO-2026-12 F-4
The successor (a project, or one of its milestones) needs the predecessor (a project, or one of its milestones) to finish first —
**display only**. Query filter: not deleted, both projects not deleted, a milestone end not deleted, and the private-workspace clause of
**each** project (with the project-role parameters) — read only by someone who sees both ends. Soft-deleted with either project or
milestone and restored with the project (`ProjectDependencyCascade`).

| Field | Type | Description |
|-------|------|-------------|
| Id | Guid | PK (`NEWID()`) |
| PredecessorProjectId | Guid | FK → Project (`Restrict`) |
| PredecessorMilestoneId | Guid? | FK → Milestone (`Restrict`); null = the project itself (its planned end) |
| SuccessorProjectId | Guid | FK → Project (`Restrict`) — the project whose managers add and remove it |
| SuccessorMilestoneId | Guid? | FK → Milestone (`Restrict`); null = the project itself (its planned start) |
| Note | nvarchar(500)? | Trimmed |
| CreatedByUserId / CreatedAt | string(450) / datetime2 | FK → AspNetUsers (`Restrict`); UTC (`GETUTCDATE()`) |
| UpdatedAt | datetime2? | Stamped by every save that changes the row — the delete stamp a project restore matches |
| DeletedByUserId | string(450)? | Who deleted it (directly or with a project / milestone) |
| IsDeleted | bool | Soft delete — **concurrency token** |

Indexes: unique `IX_ProjectDependencies_Ends_Live` (`PredecessorProjectId`, `PredecessorMilestoneId`, `SuccessorProjectId`,
`SuccessorMilestoneId`) filtered `[IsDeleted] = 0`, and one per foreign key.

#### ProjectRisk
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| RiskCode | string | Auto-generated (RISK-001 per project) |
| ProjectId | Guid (FK) | Parent project |
| Title | string | Risk title |
| Description | string | Risk description |
| Category | string | Risk category |
| ProbabilityScore | int | 1-5 scale |
| ImpactScore | int | 1-5 scale |
| RiskScore | int | Computed: Probability x Impact (1-25) |
| RiskRating | enum | Critical (20-25), High (12-19), Medium (5-11), Low (1-4) |
| Status | enum | Open, Mitigating, Accepted, Transferred, Closed |
| Kind | `RiskKind` (int, default 0) | Risk (0) or Issue (1) — WO-2026-12 F-1, migration `Add_MilestoneGates_RiskKind`; rows from before are Risks |
| MitigationPlan | string | Mitigation strategy |
| ContingencyPlan | string | Contingency strategy |
| Notes | string | Additional notes |
| RiskOwnerUserId | string | Risk owner |
| IdentifiedDate | DateTime | When risk was identified |
| DueDate | DateTime? | Target resolution date |
| ClosedDate | DateTime? | When risk was closed |
| IsDeleted | bool | Soft delete; also set with the project's delete and cleared with its restore (`ProjectRiskCascade`, WO-2026-12 AM-9) |
| **Nav:** | | Project |

#### Workspace
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key (NEWID()) |
| Title | string(200) | Workspace title |
| OrganizationUnit | string(200) | Organization unit name |
| OrgUnitId | Guid? (FK) | Org unit for access scoping |
| StrategicPlanId | Guid? | The single linked plan before WO-2026-15 ST-1 — **no longer read or written**; kept so the column and its data stay. The links live in `WorkspaceStrategicPlans` |
| ParentWorkspaceId | Guid? (FK → Workspaces, Restrict; indexed) | WO-2026-16 SW-1: the division workspace this one belongs to; null = top-level. Access comes down through it (SW-2, `InheritedWorkspaceAccess`). No navigation, no query filter reads it. Migration `Add_Workspace_Parent` (column, index, FK; no backfill; Down drops exactly those) — **applied to ActionsCenter 2026-12-29 09:52 UTC (13:52 UTC+4)**. On another database, while it is pending, this code fails (SQL 207) wherever a whole workspace row is read or saved — the workspace pages, lists and settings, every project read that loads its workspace, and saving a workspace; plain action-item lists still work. Migrate first, then start (older code ignores the column) |
| IsActive | bool | Active flag (default true) |
| IsPrivate | bool | Private flag (default false). When true, only the workspace's admins + members can see the workspace and its projects / milestones / action items / risks — enforced by global query filters (see `ICurrentUserService`). Create/update DTOs carry `IsPrivate`; on update `null` keeps the current value |
| WorkCalendarId | Guid? (FK → WorkCalendars, Restrict) | Working calendar for this workspace's date calculations. `null` = use the default calendar. Column added by `Add_WorkCalendars`; set through `PUT /api/workspaces/{id}/calendar` (WO-2026-11 C-3) |
| HealthAmberFromWorkingDays | int? | WO-2026-12 F-6 (AM-3): its projects are amber from this many working days behind the baseline; set together with the red one or not at all; null = `Portfolio:AmberFromWorkingDays` |
| HealthRedAboveWorkingDays | int? | WO-2026-12 F-6 (AM-3): red above this many working days behind; null = `Portfolio:RedAboveWorkingDays` |
| **Nav:** | | Admins (WorkspaceAdmin), Members (WorkspaceMember), ProjectManagers (WorkspaceProjectManager), StrategicProjectApprovers (WorkspaceStrategicProjectApprover), OfficeStaff (WorkspaceOfficeStaff, F-6), Projects, ActionItems |

#### WorkspaceMember (join table for direct user assignment)
| Field | Type | Description |
|-------|------|-------------|
| Id | int (PK) | Identity |
| WorkspaceId | Guid (FK) | Parent workspace (cascade delete) |
| UserId | string(450) | AspNetUsers.Id of the member |
| UserName | string(256) | Denormalized display name |
| AddedAt | DateTime | When the user was added (UTC) |
| AddedByUserId | string(450)? | The actor who added the member |
| **Unique index:** | | (WorkspaceId, UserId) — a user can be a member at most once per workspace |

#### WorkspaceOfficeStaff (`WorkspaceOfficeStaff`) — WO-2026-12 F-6
People of an office workspace whose created action items count as its office actions, like a VP's (owner decision of 2026-12-08, replacing AM-6's "items created by office staff do not count"), while they are an admin or member of the workspace. No query filter, no soft delete (removing a person deletes the row).

| Field | Type | Description |
|-------|------|-------------|
| Id | int (PK) | Identity |
| WorkspaceId | Guid (FK) | The office workspace (cascade) |
| UserId | string(450) | AspNetUsers.Id (no FK, as the other workspace lists) |
| AddedAt | DateTime | `GETUTCDATE()` |
| AddedByUserId | string(450)? | Who added the person |
| **Indexes:** | | unique (WorkspaceId, UserId); UserId |

Migration `Add_WorkspaceHealthThresholds_DashboardOfficeWorkspace` (this table, `Workspaces.HealthAmberFromWorkingDays` / `HealthRedAboveWorkingDays`, `Dashboards.OfficeWorkspaceId`) — applied to ActionsCenter 2026-12-08 ~18:32 UTC+4. On another database, while it is pending, every read of a whole workspace row fails (SQL 207: workspace pages and lists, Workspace Settings, every project read that loads its workspace), every dashboard read and save fails (207), and the office scope and `createdByOfficeOf` fail (208); plain action-item lists still work — migrate first, then start (older code ignores the columns and the table).

#### WorkspaceStrategicPlan (`WorkspaceStrategicPlans`) — WO-2026-15 ST-1
The strategic plans linked to a workspace — several per workspace. No query filter, no soft delete, no navigation from `Workspace`: read a workspace's links only after the workspace has loaded through its own filter (`WorkspaceStrategyLinks`, `Features/Workspaces/Services`; since WO-2026-15 DB-2 also `PlanIdsLinkedToAsync(workspaceIds)` for the strategy widgets — the workspaces seen at workspace level only), and the plans through the `StrategicPlan` filter (a link to a deleted plan stays and is not shown; restoring the plan shows it again). Rules: `WorkspaceStrategyRules` (`Features/Workspaces`) — a new link refused for an Archived (409) or unknown, deleted or revision-copy plan (404); an archived plan keeps its links; no removal while a live project of the workspace uses one of its objectives (409); a strategic project's objective, when set or changed on create or update, must belong to a linked plan that is not archived (400 "This objective belongs to an archived strategy." / "This objective does not belong to a strategy linked to this workspace."), an unchanged one is kept. `GET /api/projects/strategic-objectives-for-workspace/{id}` lists the objectives of every linked plan that is not archived, grouped by plan in link order (`strategicPlanId`, `strategicPlanName` on each); project responses carry `strategicObjectivePlanId` / `strategicObjectivePlanName` / `strategicObjectivePlanArchived`.

| Field | Type | Description |
|-------|------|-------------|
| WorkspaceId | Guid (PK, FK → Workspaces, cascade) | The workspace |
| StrategicPlanId | Guid (PK, FK → StrategicPlans, Restrict) | The linked plan |
| LinkedAt | DateTime | `GETUTCDATE()`; copied links: the migration's time |
| LinkedByUserId | string(450)? | Who linked it; null on a copied link |
| **Indexes:** | | PK (WorkspaceId, StrategicPlanId); StrategicPlanId |

Migration `Add_WorkspaceStrategicPlans` (this table; copies every `Workspaces.StrategicPlanId` whose plan row exists and is not a revision copy, whatever the plan's status or delete flag; `Workspaces.StrategicPlanId` unchanged; Down drops the table only) — **applied to ActionsCenter 2026-12-10 08:23 UTC (12:23 UTC+4)**, the 2 existing links copied. On another database, while it is pending, these fail (SQL 208): `GET /api/workspaces/{id}`, `POST /api/workspaces`, `PUT /api/workspaces/{id}`, the `/strategies` and `/strategy` routes, `GET /api/projects/strategic-objectives-for-workspace/{id}`, the Outlook add-in's project targets (`targets/workspaces?for=project`, which asks it for `canCreateStrategicProject`) and a project create or update that sets or changes a strategic objective; workspace and project lists, project reads and the dashboards work — migrate first, then start (older code ignores the table).

#### ProjectSnapshot (`ProjectSnapshots`) — WO-2026-12 F-7
One week of one project's portfolio figures, written only by the snapshot job (`portfolio-snapshot`) for every live
Active or On Hold project; the latest run of a week replaces that week's row. Serves history and trend only — no
dashboard figure reads it yet (W-1 / W-3 will). **Query filter: follows the project** (hidden with a deleted
project; a private workspace's rows only for its admins / members and the project's people) — **never reach the
table with `IgnoreQueryFilters()` in request code; read it through `IProjectSnapshotReader`**, which also applies the
dashboards' workspace scope. `Project` has no navigation to it, so no existing project query joins the table.
Derived data: no soft delete; the job never removes a row.

| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | `NEWID()` |
| ProjectId | Guid (FK → Projects, **Restrict**) | Projects are never hard-deleted; a hard delete is refused instead of erasing history |
| SnapshotDate | date | The Sunday ending the Monday-based UTC week of the run (`SnapshotRules.WeekEnding`) |
| PercentComplete | decimal(5,1) | `ProjectRules.Progress` |
| PlannedPercent | decimal(5,1)? | Q5; null without a baseline |
| Rag | string(5)? | "Red" / "Amber" / "Green" (`PortfolioRules.Rag`); null when the project had none |
| PlannedEndDate | DateTime | The forecast finish (planned end) on the day |
| VarianceWorkingDays | int? | Working days the planned end lay after the baseline end; null without a baseline |
| OpenActions / OverdueActions | int | `ActionItemRules` over the project's live items |
| ActiveHighRisks | int | Active risks **and issues** rated High or Critical (`SnapshotRules.IsHighOrAbove`) |
| PendingDecisions | int | `DecisionRules` |
| MilestonesTotal / MilestonesDone / MilestonesLate | int | The F-6 milestone counts |
| CreatedAt | DateTime | `GETUTCDATE()` default; the first run of the week |
| UpdatedAt | DateTime? | Set when a later run of the same week replaced the figures |
| **Index:** | | unique (ProjectId, SnapshotDate) `IX_ProjectSnapshots_ProjectId_SnapshotDate` — one row per project and week; the last guard behind the write lock |

**Rules `SnapshotRules` (`DashboardRules.cs`):** `WeekEnding(day)`, `PreviousWeekEnding(day)` (exactly the week before —
a week the job did not record gives no trend, never an older one), `IsRecorded(status)` / `RecordedPredicate()`
(Active, On Hold — the projects with a RAG), `IsHighOrAbove(rating)`, `HistoryWeeks(weeks)` (default 8, 1–52),
`HistoryFrom(day, weeks)`. **Read side `IProjectSnapshotReader`** (`Features/Dashboards/Snapshots/ProjectSnapshotReader.cs`,
no HTTP route yet): `GetHistoryAsync(projectId, weeks?, covered?)` → `ProjectSnapshotHistoryDto` (`historyStartsOn` =
the first recorded week, `from` / `to` = the window ending with the current week, `weeks[]` = the recorded weeks of the
window, a missing week stays missing) or null; `GetPreviousWeekAsync(projectIds, covered?)` → the previous week's row
of each given project. Both go through the caller's visibility — query filters + `InDashboardScope` (workspace access,
project roles) + a widget's links (`NarrowedTo`) — **a project the caller cannot see has no history and no previous
week, exactly like one that does not exist**; without a signed-in user nothing is returned.

Migration `Add_ProjectSnapshots` (this table, its unique index and FK; nothing else) — tried first on a throwaway LocalDB
at compatibility level 130 (an empty and a one-behind database with data: Up changes no existing row; Down drops only the
table and its rows) — applied to ActionsCenter 2026-12-08 19:30 UTC (23:30 UTC+4). On another database, while it is pending, only the snapshot job's run and probe fail (SQL 208: the
run is recorded Failed with the generic message, the probe says "The snapshot table could not be read") — nothing
else reads the table; migrate first, then start (older code ignores the table). The API seeds the job row
(disabled) on its first start with this code, migrated or not.

#### EmailLink (`EmailLinks`) — WO-2026-13 O-1
One record created from one e-mail through the Outlook add-in (written by O-2's conversions; O-1 only reads it). **No query filter of
its own:** a row is answered only after its record has loaded through that record's own filters for the caller
(`OutlookAddinService.GetLinksAsync`) — never return a row's fields without that.

| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | `NEWID()` |
| InternetMessageId | string(500) | The e-mail's internet message id; indexed `IX_EmailLinks_InternetMessageId` |
| ConversationId | string(500)? | |
| Subject | string(500)? | |
| SenderName / SenderEmail | string(200)? / string(320)? | |
| ReceivedAt | DateTime? | |
| EntityType | string(20) | `ActionItem` / `Project` (`EmailLinkEntityTypes`; check constraint `CK_EmailLinks_EntityType`) |
| EntityId | Guid | The record (no FK — two tables); index `IX_EmailLinks_EntityType_EntityId` |
| CreatedByUserId | string(450) (FK → AspNetUsers, **Restrict**) | |
| CreatedAt | DateTime | `GETUTCDATE()` default |
| BodyText | string? (`nvarchar(max)`) | WO-2026-13 O-2 (AM-3): the e-mail's text — plain, cleaned by `EmailText`, at most 100,000 characters (`EmailConversionRules.BodyTextMaxLength`, cut with a marker before the save). Read through `GET /api/email-links` only |

Migration `Add_EmailLinkBodyText` (O-2: the one nullable column `BodyText`; nothing else) — verified on LocalDB, **applied to ActionsCenter 2026-12-09 13:35 UTC (17:35 UTC+4)**. On another database, while it is pending, the convert routes and `GET /api/email-links` fail (SQL 207); migrate first, then start.
While it is pending, the two convert routes and `GET /api/email-links` fail (SQL 207); O-1's routes keep working (`links` reads named columns).

Migration `Add_EmailLinks` (this table, its check constraint, FK and three indexes; nothing else) — applied to ActionsCenter 2026-12-09 11:36 UTC. On a database where it is pending,
only `GET /api/outlook-addin/links` fails (SQL 208); everything else works and the seeders add the `OutlookAddin` area and its grants —
migrate first, then start (older code ignores the table).

### EmailLinksController (`/api/email-links`) — WO-2026-13 O-2 (AM-3)
The e-mails a record was created from, with their kept text — read by the web application's action item and project pages (O-6: `<app-email-origin>`, "Created from e-mail" with "Show the e-mail text"), so **no `OutlookAddin.Use`**;
any signed-in user (`LocalBearer,AzureAD`).

| Method | Endpoint | Description |
|--------|----------|-------------|
| GET | `/?entityType=ActionItem\|Project&entityId=` | `EmailLinkDetailDto[]`, newest first: `id`, `entityType`, `entityId`, `subject`, `senderName`, `senderEmail`, `receivedAt`, `bodyText`, `createdByUserId`, `createdByName`, `createdAt`. 400 unknown type (`EntityTypeMustBeKnown`); 403 without the type's View permission (`ActionItems.View` / `Projects.View`, checked before the record is looked at); 404 `RecordNotFound` when the record does not load through its own query filters for the caller — the same rule as its own `GET` (deleted, hidden, unknown alike) |

`IOutlookAddinService.GetRecordLinksAsync`.

#### CommitteeInboxRow (`dbo.CMT_ActionsInbox` — the committees system's table) — WO-2026-15 CM-1
One committee action the committees management system has sent to one person; **their table — it only pushes rows into it**. Mapped
**excluded from migrations** (`ToTable(…, t => t.ExcludeFromMigrations())` in `CommitteeInboxRowConfiguration`): no migration creates,
alters or drops it, the model snapshot does not hold it, and the migrations script never names it (`CommitteeInboxSchemaTests`). Only the
columns used are mapped; no FK, no navigation, no query filter (a row is answered only to the person it is addressed to —
`CommitteeInboxService`). Read through `IAppDbContext.CommitteeInbox` (`AsNoTracking`); **written only by `ICommitteeInboxWriter`** —
`IsRead`, `ReadDate`, `Notes`, nothing else.

| Field | Type | Description |
|-------|------|-------------|
| InboxId | int (PK, identity) | Their key |
| ActionId | int | Their id of the action (unique in their table — an action reaches one person) |
| UserEmail | string(256) | The person (Q2: matched with the account e-mail, trimmed, any case) |
| EmpNo | string(50)? | Their employee number (`ku_employee_info.EmpNo`; the fallback of Q2) |
| CommitteeCode / CommitteeName | string(50) / string(256) | |
| MeetingNumber / ActionNumber | string(50)? | |
| MeetingDate / DueDate | `date` / `date`? | |
| ActionDescription | string (`nvarchar(max)`) | The action's text; the table has no title |
| ActionOwner / StatusName / Priority | string(256)? / string(50)? / string(50)? | Their words |
| Notes | string? | **Appended to** by the writer: one line after CRLF, `KUMMAND_ACTION_ID=…` or `KUMMAND_DISMISSED;…` |
| SentDate | `datetime2` | Their send time (server local time) |
| IsRead | bool | Set to 1 by a convert or a dismiss |
| ReadDate | `datetime2`? | `SYSDATETIME()` in the same UPDATE as `IsRead` |

#### WorkspaceProjectManager (workspace-scoped whitelist of eligible PMs)
| Field | Type | Description |
|-------|------|-------------|
| Id | int (PK) | Identity |
| WorkspaceId | Guid (FK) | Parent workspace (cascade delete) |
| UserId | string(450) | AspNetUsers.Id of the eligible PM |
| UserName | string(256) | Denormalized display name |
| AddedAt | DateTime | When the user was added (UTC) |
| AddedByUserId | string(450)? | The actor who added the PM |
| **Unique index:** | | (WorkspaceId, UserId) |

#### WorkspaceStrategicProjectApprover (sequential approval chain for strategic projects)
| Field | Type | Description |
|-------|------|-------------|
| Id | int (PK) | Identity |
| WorkspaceId | Guid (FK) | Parent workspace (cascade delete) |
| UserId | string(450) | AspNetUsers.Id of the approver |
| UserName | string(256) | Denormalized display name |
| Order | int | 1-based position in the chain (dense — gaps are re-densified on remove) |
| AddedAt | DateTime | When the approver was added (UTC) |
| AddedByUserId | string(450)? | The actor who added the approver |
| **Unique index:** | | (WorkspaceId, UserId) |
| **Index:** | | (WorkspaceId, Order) |

#### OrgUnit
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| Name | string | Org unit name |
| Code | string? | Optional code |
| Level | int | Hierarchy depth |
| ParentId | Guid? (FK) | Parent org unit (tree structure) |
| HeadUserId | string? (FK → AspNetUsers, OnDelete: SetNull) | Designated head user (CR-001-H). Heads at Level 3 act as the strategic-plan approver for their subtree. |
| IsDeleted | bool | Soft delete (cascades to descendants) |
| **Nav:** | | Parent, Children, StrategicObjectives, StrategicPlans, HeadUser |

#### StrategicPlan
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| OrgUnitId | Guid (FK) | Scoped to org unit |
| Name | string (≤ 200) | Plan name |
| StartYear | int (2000–2100) | Cycle start year |
| DurationYears | int (1–10) | Cycle duration |
| EndYear | int (computed) | `StartYear + DurationYears - 1` |
| Status | enum (StrategicPlanStatus) | Draft / PendingApproval / Approved / Archived |
| ApprovedAtUtc | DateTime? | Set when transitioned to Approved |
| ApprovedByUserId | string? (FK) | Approving user |
| IsDeleted | bool | Soft delete (delete blocked while non-deleted objectives exist) |
| **Index:** | | Filtered unique on `OrgUnitId` where `IsDeleted=0 AND Status IN (1,2)` — at most one active plan per org unit |
| **Nav:** | | OrgUnit, Objectives (StrategicObjective) |

#### StrategicPlanApprovalRequest (CR-001-D + CR-001-E)
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| StrategicPlanId | Guid (FK, cascade) | Owning plan |
| RequestType | enum (StrategicPlanApprovalRequestType) | Initial / Revision |
| Status | enum (StrategicPlanApprovalStatus) | Pending / Approved / Rejected |
| RequestedByUserId / RequestedByDisplayName | string | Submitter |
| AssignedReviewerUserId / AssignedReviewerDisplayName | string? | Reviewer expected to action — resolved at submit via `IApprovalAuthorityResolver` |
| ReviewedByUserId / ReviewedByDisplayName | string? | Actual reviewer (captured on review) |
| Justification | string (≤ 2000) | Required reason from submitter |
| ReviewerComment | string? (≤ 2000) | Required on rejection |
| CreatedAt / ReviewedAt | DateTime / DateTime? | Audit timestamps |
| IsDeleted | bool | Soft delete |
| **Indexes:** | | `(StrategicPlanId, Status)` filtered on `IsDeleted=0`; `(AssignedReviewerUserId, Status)`; `RequestedByUserId` |

#### StrategicObjective
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| ObjectiveCode | string | Auto-generated `SO-n` from `dbo.ObjectiveCodeSeq` (SQL SEQUENCE, seeded from highest existing code by the `Add_ObjectiveCodeSequence` migration) |
| Statement | string | Objective statement |
| OrgUnitId | Guid (FK) | Scoped to org unit |
| StrategicPlanId | Guid? (FK) | Optional FK to parent plan (nullable during the migration window — backfilled to a "Legacy Strategy" plan) |
| IsDeleted | bool | Soft delete |
| **Nav:** | | OrgUnit, StrategicPlan, Kpis |

#### Kpi
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| KpiNumber | int | Auto-assigned per objective |
| Name | string | KPI name |
| CalculationMethod | string | How the KPI is measured |
| Period | enum | Monthly, Quarterly, SemiAnnual, Yearly |
| Unit | string? | Measurement unit |
| StrategicObjectiveId | Guid (FK) | Parent objective |
| IsDeleted | bool | Soft delete |
| **Nav:** | | StrategicObjective, Targets (KpiTarget) |

#### KpiTarget
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| KpiId | Guid (FK) | Parent KPI |
| Year | int | Target year |
| Month | int | Target month (1-12) |
| Target | decimal? | Target value for this month |
| Actual | decimal? | Actual value recorded |
| Notes | string? (≤ 500) | Free-form notes |
| Baseline | decimal? | Reference value used to compute progress (CR-001-G) |
| DataSource | string? (≤ 500) | Source of the metric (CR-001-G) |
| CalculationNotes | string? (≤ 2000) | Target-specific calculation notes (CR-001-G) |
| Direction | enum (KpiDirection) | HigherIsBetter (default) / LowerIsBetter / OnTarget (CR-001-G) |

#### KpiActual (CR-001-F)
Period-aware measured value. Acts as its own workflow record (Status / Submitted* / Reviewed* fields live on the entity).
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| KpiTargetId | Guid (FK, cascade) | Parent target |
| PeriodType | enum (KpiActualPeriodType) | Quarter / SemiAnnual / Annual — must match parent KPI's `MeasurementPeriod` |
| PeriodIndex | int | Q1=1..Q4=4 / H1=1, H2=2 / Annual=1 (CHECK constraint enforces ranges) |
| Year | int | Reporting year |
| ActualValue | decimal(18,4) | Measured value |
| Notes | string? (≤ 2000) | Optional notes |
| Status | enum (KpiActualStatus) | Draft / PendingApproval / Approved / Rejected |
| SubmittedByUserId / DisplayName | string? | Set on submit |
| SubmittedAtUtc | DateTime? | Set on submit |
| AssignedReviewerUserId / DisplayName | string? | Resolved at submit time via `IApprovalAuthorityResolver` |
| ReviewedByUserId / DisplayName | string? | Set on approve/reject |
| ReviewedAtUtc | DateTime? | Set on approve/reject |
| ReviewerComment | string? (≤ 2000) | Required on reject |
| IsDeleted | bool | Soft delete flag |
| CreatedAtUtc / ModifiedAtUtc | DateTime / DateTime? | Audit timestamps |
| **Indexes:** | | `(KpiTargetId, Year)`; `(AssignedReviewerUserId, Status)`; filtered unique `(KpiTargetId, PeriodType, PeriodIndex, Year)` where `IsDeleted=0 AND Status<>Rejected` |
| **Nav:** | | KpiTarget |

#### ApplicationUser (extends IdentityUser)
| Field | Type | Description |
|-------|------|-------------|
| FirstName | string | First name |
| LastName | string | Last name |
| FullName | computed | FirstName + LastName |
| DisplayName | string? | Preferred display name |
| Role | string | Denormalized role |
| Department | string | Department |
| AzureObjectId | string? | Azure AD oid claim |
| LoginProvider | string | "Local" or "AzureAD" |
| IsActive | bool | Controls login ability |
| OrgUnitId | Guid? (FK) | Assigned org unit |
| LastLoginAt | DateTime? | Last login timestamp |

### Supporting Entities

#### AppNotification
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| UserId | string | Target user |
| Title | string | Notification title |
| Message | string | Notification body |
| Type | string | Entity type (ActionItem, Project, Milestone, etc.) |
| ActionType | string | Action that triggered notification |
| RelatedEntityType | string | Entity type discriminator |
| RelatedEntityId | Guid? | Related entity ID |
| RelatedEntityCode | string? | Related entity code |
| Url | string? | Optional deep link |
| IsRead | bool | Read status |
| ReadAt | DateTime? | When read |
| CreatedAt | DateTime | Created timestamp |

#### EmailTemplate
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| TemplateKey | string | Lookup key |
| Name | string | Template name |
| Subject | string | Email subject line |
| HtmlBody | string | Email HTML body |
| Description | string? | Optional description |
| IsActive | bool | Active toggle |
| IsDeleted | bool | Soft delete |

#### EmailLog
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| Tracks email delivery attempts for auditing |

#### MailServerConfig
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| Host | string(256) | SMTP host |
| Port | int | SMTP port (default 587) |
| UseSsl | bool | Use SSL/TLS |
| FromEmail | string(256) | From email address |
| FromName | string(256) | From display name |
| Username | string(256) | SMTP auth username (nullable) |
| EncryptedPassword | string(4000) | DataProtection-encrypted password |
| IsActive | bool | Only one row with IsActive=true (filtered unique index) |
| CreatedAt / CreatedBy / UpdatedAt / UpdatedBy | audit | Standard audit columns |

#### DocumentAiConfig (`DocumentAiConfigs`) — WO-2026-14 MM-1
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Always `DocumentAiConfig.SingletonId` — check constraint `CK_DocumentAiConfigs_SingleRow` (one row) |
| BaseUrl | string(500) | The ConverterAPI's address (https; default empty) |
| EncryptedApiKey | string(2000) | The API key protected by `ConfiguredKeySecretProtector` (`v<key version>:…`); nullable; never returned |
| IsEnabled | bool | Switched on (default false); refused while the address, the key or the protection key is missing |
| MaxWaitMinutes | int | 5–120, default 30 (check constraint) — for MM-2's jobs |
| ImportsPerUserPerHour | int | 1–100, default 10 (check constraint) — for MM-2 |
| CreatedAt / CreatedBy / UpdatedAt / UpdatedBy | audit | Standard audit columns |

#### ProjectMeeting (`ProjectMeetings`) — WO-2026-14 MM-2
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | |
| ProjectId | Guid (FK Restrict) | Required in this version (Q17 leaves room for a standalone use later) |
| Title | string(255) | The upload's title, else the minutes' `document_title`, else the file name |
| UploadTitle | string(255)? | The title given at upload (wins over the minutes' title) |
| MeetingNumber / MeetingTime / Duration | string(50)? | As read |
| MeetingDate / NextMeetingDate | date? | `meeting_date`, else `document_date` / `next_meeting_date` (`yyyy-MM-dd` only) |
| Location | string(255)? | As read |
| Summary | string(4000)? | `document_summary` |
| IsConfidentialInDocument | bool | The minutes say they are confidential (shown, not enforced) |
| Status | int | `ProjectMeetingStatus`; concurrency token; index (ProjectId, Status) |
| FailureKind / FailureMessage | string(40)? / string(500)? | A `ConverterFailureKind` or the import's own kind; the application's sentence |
| FileSha256 | char(64) | The file's hash (duplicate check); index (ProjectId, FileSha256) |
| AttemptCount / AttemptStartedAt / FileSentAt | int (default 1) / datetime / datetime? | The current attempt; `FileSentAt` saved before the file is sent; index (UploadedByUserId, AttemptStartedAt) for the hourly limit |
| ConverterJobId / PagesDone / PagesTotal | string(100)? / int? / int? | The service's job |
| Warning | string(2000)? | The service's warning and the cap notes |
| Model / InputTokens / OutputTokens / Cost / DurationMs | string(200)? / bigint? / bigint? / decimal(18,6)? / bigint? | Usage |
| PromptVersion | string(50) | `committee-sample-2026-12` |
| ExtractionJson | nvarchar(max)? | The checked answer (`CheckedMinutes`), never the raw one; no document text (Q15) |
| UploadedByUserId | string (FK Restrict) | |
| CreatedAt / ReadyAt / CompletedAt | datetime / datetime? / datetime? | `CompletedAt` is MM-3's |
| IsDeleted / DeletedAt / DeletedByUserId | bool / datetime? / string? | Soft delete; `IsDeleted` a concurrency token |

#### ProjectMeetingAction (`ProjectMeetingActions`) — WO-2026-14 MM-2
| Field | Type | Description |
|-------|------|-------------|
| Id / MeetingId / SortOrder | Guid / Guid (FK Restrict) / int | Index (MeetingId, SortOrder) |
| ExtractedNumber / ExtractedDescription / ExtractedOwner / ExtractedDueDate / ExtractedStatus / ExtractedPriority / ExtractedNotes / RelatedDiscussionItem | as read, never changed | Status 1–4 (else 1); priority High / Medium / Low (else none); texts plain, cut at their column |
| Title / Description | string(255) / string(5000)? (nvarchar(max) in the table — EF maps a length over 4,000 so) | Title = the description cut at a word boundary; description = the text, the notes, "From the minutes of …" |
| AssigneeIdsJson | string(4000), default `[]` | Empty in MM-2 (nobody is assigned from the minutes) |
| PlannedStart / PlannedEnd / Priority / MilestoneId | date? / date? / int / Guid? | `PlannedEnd` = the due date read; priority mapped, else Medium |
| State | int | `ProjectMeetingActionState`; concurrency token |
| CreatedActionItemId / CreatedItemAt / LastError | Guid? / datetime? / string(500)? | MM-3's |

#### DataSyncJob (`DataSyncJobs`)
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| JobKey | string(100) | Unique machine key (e.g. `employee-info-sync`); matches the DI handler and the Hangfire recurring-job id |
| Name / Description | string(200) / string(1000) | Display text seeded from the handler |
| CronExpression | string(100) | 5-field cron (6 with seconds) |
| TimeZoneId | string(100)? | Windows/IANA id used to evaluate the cron; null = UTC |
| IsEnabled | bool | When false the recurring job is removed from Hangfire (manual runs still allowed) |
| LastRunAt / LastRunStatus / LastRunMessage / LastRunRowCount / LastRunDurationMs | denormalised | Last-run summary for the list view |
| CreatedAt / UpdatedAt / UpdatedBy | audit | |

#### DataSyncJobRun (`DataSyncJobRuns`)
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| JobId | Guid (FK → DataSyncJobs, cascade) | |
| StartedAt / FinishedAt | DateTime | UTC |
| Status | `DataSyncRunStatus` | Running / Succeeded / Failed (Running rows older than 30 min are marked Failed "Interrupted" on the next run) |
| Trigger | `DataSyncTrigger` | Scheduled / Manual |
| TriggeredBy | string(256)? | User id for manual runs |
| RowsRead / RowsWritten | int? | |
| Message | string(4000)? | Success summary or error text |

#### WorkCalendar (`WorkCalendars`)
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| Name | string(100) | Unique among non-deleted calendars (filtered unique index) |
| Description | string(500)? | |
| TimeZoneId | string(100) | IANA or Windows time-zone id; default `Asia/Dubai` |
| IsDefault | bool | Exactly one non-deleted row is the default (filtered unique index `[IsDefault] = 1 AND [IsDeleted] = 0`) |
| IsActive | bool | Inactive calendars cannot be the default |
| IsDeleted | bool | Soft delete (global query filter) |
| CreatedAt / CreatedBy / UpdatedAt / UpdatedBy | audit | Standard audit columns |
| **Nav:** | | Days (WorkCalendarDay, cascade), Exceptions (WorkCalendarException, cascade) |

#### WorkCalendarDay (`WorkCalendarDays`)
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| WorkCalendarId | Guid (FK → WorkCalendars, cascade) | |
| DayOfWeek | int (`System.DayOfWeek`) | 0 = Sunday … 6 = Saturday; unique per calendar — always exactly 7 rows |
| IsWorkingDay | bool | |
| StartTime / EndTime | `time`? (`TimeOnly`) | Working hours; null on a non-working day |

#### WorkCalendarException (`WorkCalendarExceptions`)
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| WorkCalendarId | Guid (FK → WorkCalendars, cascade) | |
| Name | string(150) | e.g. "National Day", "Ramadan hours" |
| StartDate / EndDate | `date` (`DateOnly`) | Inclusive range |
| IsWorkingDay | bool | `false` = holiday; `true` = special working day or reduced-hours period |
| StartTime / EndTime | `time`? (`TimeOnly`) | Optional hours for a working exception; null keeps the weekly pattern's hours |

Exception rows have no `IsDeleted` — removing one from a calendar deletes the row; the calendar itself is soft-deleted.

#### PlanningPeriod (`PlanningPeriods`) — WO-2026-12 F-4
A named period of the planning calendar; **changes no working-day maths**. Query filter: `!IsDeleted`.

| Field | Type | Description |
|-------|------|-------------|
| Id | Guid | PK (`NEWID()`) |
| Name | nvarchar(100) | Required, trimmed |
| StartDate / EndDate | `date` (`DateOnly`) | Inclusive; end ≥ start; not held to the working-day rule |
| Kind | `PlanningPeriodKind` (int) | Freeze (0) — the project Gantt shades it; Information (1) — for the roadmap (W-5) |
| WorkCalendarId | Guid? | FK → WorkCalendars (`Restrict`); applies to the projects whose workspace uses that calendar; null = every calendar |
| IsActive | bool | An inactive period is kept but applies to nothing |
| IsDeleted | bool | Soft delete (restore = `Calendars.Edit`) |
| CreatedAt / CreatedBy / UpdatedAt / UpdatedBy | | Audit |

Indexes: `(StartDate, EndDate)`, `WorkCalendarId`.

Migration `Add_ProjectDependencies_PlanningPeriods` (WO-2026-12 F-4) — the two tables above, no change to an existing table, no backfill.
Verified on LocalDB at SQL Server 2016's level (130): empty database — migrated, 0 pending, 11 / 12 columns, 8 indexes (the filtered
unique one as planned), 6 trusted foreign keys; one migration behind with data — the 65 existing tables' hashes equal after Up and after
Down, the new tables empty; on SQL Server the filter, list, candidates, cascade (one delete stamp, a hidden row included) and periods run;
10 crossing creations (A → C and C → A) → 1 + 9 × 409 with the lock (without it both directions can get in — negative control); 8
unlocked duplicates → 1 + 7 × 409 (the index); 6 parallel deletes → 1 + 5 × 404. **While pending** (this code on a database without the
tables) the new routes fail with SQL 208, and so do project delete / restore and milestone delete (the cascade reads the table); the
project page's Dependencies block and the Gantt's periods request fail (the page itself and every other project / milestone read work);
Admin Panel → Calendars → Planning periods fails. **Migrate first, then start**; older code ignores the new tables. Down drops them.
**Applied to ActionsCenter 2026-12-08 (~11:27 UTC+4)** under AM-7: exactly one pending, before / after snapshot — history 36 → 37 rows
(29 of ours), tables 158 → 160, columns 1,666 → 1,689; both new tables empty, `ProjectDependencies` with the filtered unique index
`IX_ProjectDependencies_Ends_Live` (`[IsDeleted]=(0)`) and five trusted foreign keys (no cascade), `PlanningPeriods` with one; every
other table's rows, checksums and schema hashes unchanged, templates unchanged (37).

#### Document
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| Name | string | Display name |
| FileName | string | Original filename |
| ContentType | string | MIME type |
| FileSize | long | Max 10 MB |
| Content | byte[] | Binary stored in DB |
| RelatedEntityType | string | Polymorphic — one of `DocumentEntityTypes.All`: "ActionItem", "ActionItemSubItem", "ActionItemUpdate", "Project" (read-only since 2026-12-08), "Milestone", "ProjectRisk", "KpiTarget", "KpiActual", "ProjectStatusUpdate", "ProjectDecision" (2026-12-08) |
| RelatedEntityId | Guid | Owning entity ID |
| UploadedByUserId | string (FK) | Uploader |

#### Comment (Generic)
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| RelatedEntityType | string | Polymorphic entity type |
| RelatedEntityId | Guid | Owning entity ID |
| Content | string | Comment text |
| AuthorUserId | string | Author |
| IsHighImportance | bool | High-importance flag |

#### Other Entities
| Entity | Purpose |
|--------|---------|
| ActionItemAssignee | Junction table: ActionItem <-> User (multi-assignee) |
| ActionItemUpdate | Action Updates on action items and sub-items (WO-2026-11 A-3; table `ActionItemComments`, was the `ActionItemComment` entity) — see above |
| ActionItemSubItem / ActionItemSubItemAssignee | Sub-items of an action item and their assignees (WO-2026-11 A-2) — see above |
| ActionItemEscalation | Escalation tracking for overdue items |
| ActionItemWorkflowRequest | Date change and status change approval requests (pending/approved/rejected) |
| ProjectApprovalRequest | Project start-approval requests — `Status` (Pending/Approved/Rejected) plus `AssignedReviewerUserId`/`Level`/`TotalLevels` for the workspace-chain sequential workflow. Strategic projects: one Pending row at level 1, advances on each Approve. Operational projects: one self-approved row stamped "Auto-approved: operational project (PM authority)" with `Level=TotalLevels=1`. |
| StrategicPlanApprovalRequest | Strategic plan approval requests — `RequestType` (Initial/Revision), `Status` (Pending/Approved/Rejected), `AssignedReviewerUserId`, `ReviewedByUserId`, `Justification`, `ReviewerComment`. Cascade delete from `StrategicPlan` (CR-001-D / CR-001-E) |
| ProjectSponsor | Sponsors linked to projects |
| WorkspaceAdmin | Admin users per workspace |
| WorkspaceMember | Regular (non-admin) members assigned to a workspace; drives `IWorkspaceAccessResolver` for read access to projects/action items, also in its sub-workspaces (WO-2026-16 SW-2) |
| WorkspaceProjectManager | Workspace-scoped whitelist of users eligible to be picked as Project Manager for projects in that workspace. Project create/edit is rejected when the chosen PM isn't on this list. |
| WorkspaceStrategicProjectApprover | Sequential approval chain for strategic projects in a workspace. 1-based `Order`, dense (re-densified on remove). Mirrors `StrategicPlanApprover`. |
| RefreshToken | JWT refresh token storage with rotation |
| KuEmployeeInfo | KU employee directory integration |

#### Dashboards and user groups (WO-2026-11 D-1, migration `Add_Dashboards`)
Eight new tables; nothing existing changed, no backfill. Dashboards and groups are soft-deleted (query filters `!IsDeleted`); the link rows
are deleted outright. **The link tables have no query filter and no navigation to `Workspace`** (FK only), so a link to a private workspace is
never dropped from a read.

| Table | Columns | Keys, indexes, foreign keys |
|-------|---------|-----------------------------|
| `Dashboards` | `Id`, `Name` (100), `NormalizedName` (100), `Description` (1000, null), `IsSystem` (0), `SystemKey` (50, null), `IsActive` (1), `SortOrder`, `IsDeleted` (0), `CreatedAt`, `CreatedByUserId`, `UpdatedAt`, `UpdatedByUserId`; since WO-2026-12 F-6 `OfficeWorkspaceId` (null); since WO-2026-12 F-8 `FilterDepartments`, `FilterProjectType`, `FilterRag`, `FilterPeriod` (bit, 0), `RequiredParameter` (int, 0), `PrintPaperSize` (int, 0), `DepartmentDashboardId`, `ProjectDashboardId`, `TrackerDashboardId`, `RoadmapDashboardId` (null) | Unique `NormalizedName` where `[IsDeleted] = 0`; unique `SystemKey` where not null; F-6: index `OfficeWorkspaceId`, **FK Workspaces Restrict** (no navigation); F-8: an index on each of the four drill targets, **FK Dashboards → Dashboards Restrict** each (no navigation) |
| `DashboardWidgets` | `Id`, `DashboardId`, `WidgetKey` (100), `Title` (100, null), `SortOrder`, `ColSpan` (1), `ConfigJson` (4000, `{}`), `IsVisible` (1), audit | `CK_DashboardWidgets_ColSpan` (`[ColSpan] BETWEEN 1 AND 3`); index (`DashboardId`, `SortOrder`); FK Dashboards cascade |
| `DashboardAssignments` | `Id`, `DashboardId`, `TargetType` (int: 1 Role, 2 User, 3 Group), `TargetId` (450), `CreatedAt`, `CreatedByUserId` | Unique (`DashboardId`, `TargetType`, `TargetId`); index (`TargetType`, `TargetId`); FK Dashboards cascade; **no FK on `TargetId`** |
| `DashboardWidgetAudiences` | `Id`, `DashboardWidgetId`, `TargetType`, `TargetId` (450), `CreatedAt`, `CreatedByUserId` | Unique (`DashboardWidgetId`, `TargetType`, `TargetId`); FK DashboardWidgets cascade |
| `DashboardWorkspaces` | `DashboardId`, `WorkspaceId`, `AddedAt`, `AddedByUserId` | PK (both); FK Dashboards cascade, **FK Workspaces Restrict**; index `WorkspaceId` |
| `DashboardWidgetWorkspaces` | `DashboardWidgetId`, `WorkspaceId`, `AddedAt`, `AddedByUserId` | PK (both); FK DashboardWidgets cascade, **FK Workspaces Restrict**; index `WorkspaceId` |
| `UserGroups` | `Id`, `Name` (100), `NormalizedName` (100), `Description` (500, null), `IsDeleted` (0), audit | Unique `NormalizedName` where `[IsDeleted] = 0` |
| `UserGroupMembers` | `UserGroupId`, `UserId` (450), `AddedAt`, `AddedByUserId` | PK (both); FK UserGroups cascade, FK AspNetUsers Restrict; index `UserId` |

Migration `Add_DashboardContextSettings` (WO-2026-12 F-8: the ten `Dashboards` columns above with their database defaults — today's behaviour —, four indexes and four self FKs Restrict; nothing else, no backfill) — tried first on a throwaway LocalDB at compatibility level 130 (an empty and a one-behind database with data: Up changes no existing row and old-column inserts keep working; Down restores the table) — **applied to ActionsCenter 2026-12-09 06:21 UTC (10:21 UTC+4)**. On another database, while it is pending, **every dashboard read and save fails** (SQL 207: the Dashboard page — the landing page —, `/api/dashboards/mine`, `/{id}`, `/data`, the builder and its save); everything else works — migrate first, then start (older code ignores the columns).
**Targets and their lifecycle.** A role is named by `AspNetRoles.Id` (roles are hard-deleted only when nobody holds them and are never
renamed; production has roles the seeder does not, e.g. SVP). A deleted role's rows stay and match nobody, and a role re-created with the same
name has a new id and inherits nothing. A deactivated user gets no dashboard and, as a target, matches nothing until reactivated. A deleted
group's rows stay and match nobody until it is restored. Removing a group member deletes the row. The Restrict foreign keys keep a linked
workspace from being hard-deleted (the application only archives workspaces): a link that vanished would widen the dashboard.

### Permission Entities

#### Each user's widget order (WO-2026-15 DB-3, migration `Add_DashboardUserLayouts`)
| Table | Columns | Keys, indexes, foreign keys |
|-------|---------|-----------------------------|
| `DashboardUserLayouts` | `DashboardId`, `UserId` (450), `OrderJson` (4000 — the widget ids in order, JSON), `UpdatedAt` | PK (`DashboardId`, `UserId`); FK Dashboards cascade, FK AspNetUsers Restrict; index `UserId` |

One new table; nothing existing changed, no backfill. No query filter, no soft delete (Reset deletes the row); read and written only by `DashboardViewerService` for the request user. LocalDB trial at level 130 (empty up / down; one behind with data — every existing row, checksum, column, index and key kept); **applied to ActionsCenter 2026-12-10 15:36 UTC (19:36 UTC+4)**. While it is pending, an API on this code fails every dashboard route (SQL 208); older code ignores the table.

#### RolePermission
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| RoleName | string | ASP.NET Identity role name |
| AreaId | Guid | Permission area (denormalized) |
| AreaName | string | Denormalized for fast reads |
| ActionId | Guid | Permission action (denormalized) |
| ActionName | string | Denormalized for fast reads |
| IsActive | bool | Active flag |
| IsDeleted | bool | Soft delete |

#### UserPermissionOverride
| Field | Type | Description |
|-------|------|-------------|
| Id | Guid (PK) | Primary key |
| UserId | string | Application user |
| AreaId/AreaName | Guid/string | Permission area |
| ActionId/ActionName | Guid/string | Permission action |
| IsAllowed | bool | Grant (true) or Deny (false) |
| IsActive | bool | Active flag |
| IsDeleted | bool | Soft delete |

#### AppPermissionArea / AppPermissionAction / AreaPermissionMapping
- Catalog tables defining which areas and actions exist
- Mappings define valid area-action combinations
- Seeded on startup via `PermissionCatalogSeeder`

---

## Reporting views for the chatbot (schema `chatbot`) — WO-2026-15 RV-1

Read-only views for an external chatbot, created by the migration `Add_ChatbotViews`; nothing in the API reads them. Every column, the rules, sample queries and the DBA's steps: `Docs/Chatbot-Views.md`.

| View | One row per | Content |
|---|---|---|
| `chatbot.vw_Projects` | project | status, priority, global and internal classification, workspace, owner org unit, planned / baseline / actual dates, lead PM (person columns), objective and its plan (`StrategicPlanIsArchived`), milestone and action-item counts (total, done, open, overdue) |
| `chatbot.vw_ProjectPeople` | project, person and role | lead PM, sponsors, `ProjectMembers` (additional PM, viewer, team member) |
| `chatbot.vw_Milestones` | milestone | phase, status, planned / baseline dates, completion, gate / key / General flags |
| `chatbot.vw_ActionItems` | action item | status, priority, `IsOpen`, `IsOverdue`, project and milestone or standalone, dates, progress, escalated, source fields, creator, tags (one text), sub-item and assignee counts |
| `chatbot.vw_ActionItemAssignees` | action item and assignee | person columns |
| `chatbot.vw_ActionItemSubItems` | sub-item | done by, assignees as one text |
| `chatbot.vw_Users` | account (`AspNetUsers`) | display name, org unit, employee number / name / position / department from `ku_employee_info` (by e-mail, ignoring case; one row: not terminated, latest `EffectiveEndDate`, lowest `EmpNo`), `HrMatchCount` |
| `chatbot.vw_WorkspaceStrategies` | workspace and linked plan | from `WorkspaceStrategicPlans` (ST-1), never `Workspaces.StrategicPlanId`; `IsArchived` |
| `chatbot.vw_CodeNames` | code | `CodeSet` (= the C# enum's name), `Code`, `Name` (= the screens' text: the member's `[Description]`; `StrategicPlanStatus`, which has none, in sentence case) |

- **Left out everywhere, also through joins:** rows of private workspaces and soft-deleted rows. A linked record that is soft-deleted (org unit, objective, plan, classification, milestone), or belongs to another project or workspace, shows empty, its id included. Every count equals the rows of the view it counts.
- **Rules:** open = `ActionItemRules.IsOpen`; overdue = `ActionItemRules.OverduePredicate` with today's UTC date (`SYSUTCDATETIME()`). Completion by working days (PC-1) is not in SQL.
- **Ownership:** `CREATE SCHEMA [chatbot] AUTHORIZATION [dbo]`. ActionsCenter's migrator is a `db_owner` member that is not dbo. Without `AUTHORIZATION [dbo]` the schema would be the migrator's, and a user holding only `SELECT ON SCHEMA::chatbot` would be refused every table. The migration creates no login or user and grants nothing.
- **Form:**
  - Each view goes through `EXEC(N'…')`: `dotnet ef migrations script` puts a migration into one batch, and `CREATE VIEW` must start one.
  - The views are not schema-bound.
  - SQL Server 2016: lists are built with `FOR XML PATH('')` and decoded with `REPLACE`. No XML method is used, so sessions with `QUOTED_IDENTIFIER OFF` read them too.
  - `vw_Users` has two shapes, chosen when the migration runs (with or without `ku_employee_info`), with the same columns and types.
- **Migration `Add_ChatbotViews`:** Down drops the nine views, then the schema, but only while it holds nothing else. **Applied to ActionsCenter 2026-12-10 11:47 UTC (15:47 UTC+4).** On a database where it is pending, nothing in the API changes.
- **Tests (LocalDB, compatibility level 130):**
  - `ChatbotViewsTests`, on a seed of public, private and deleted records:
    - no hidden id or name in any column;
    - each public record once;
    - counts = rows;
    - open / overdue = `ActionItemRules`;
    - the HR row chosen;
    - the lists under both `QUOTED_IDENTIFIER` settings;
    - `vw_CodeNames` = the enums in both directions, with a probe enum.
  - `ChatbotViewsMigrationTests`:
    - EF's script run as a `db_owner` that is not dbo;
    - the schema's owner is dbo;
    - a schema-only user reads every view and is refused the `dbo` tables (229);
    - Down restores objects, schemas, principals and permissions;
    - the idempotent script runs twice;
    - without the HR mirror, `vw_Users` has the same columns;
    - Down keeps a schema that holds something else.
  - `ChatbotViewsMigrationTextTests`: views only; no login, user, role, grant, table or data change; nothing newer than SQL Server 2016; no `SELECT *`.

## Enums

| Enum | Values |
|------|--------|
| ActionPriority | Low, Medium, High, Critical |
| ActionStatus | ToDo, InProgress, InReview, Done, Overdue, Deferred, Cancelled |
| ProjectStatus | Draft, Active, OnHold, Completed, Cancelled, PendingApproval |
| ProjectType | Operational, Strategic |
| MilestoneStatus | NotStarted, InProgress, AtRisk, Completed |
| ProjectPhase | Initiation, Planning, Execution, MonitoringAndControlling, Closing — optional on milestones since WO-2026-11 P-4 (null = "No phase") |
| RiskStatus | Open, Mitigating, Accepted, Transferred, Closed |
| RiskRating | Critical (20-25), High (12-19), Medium (5-11), Low (1-4) |
| ActionSource | Manual (0), Meeting (1), Email (2), ProjectMilestone (3) — WO-2026-12 F-5 (int column `ActionItems.Source`, default 0; the API writes the camelCase name plus `sourceCode`, `sourceLabel` from the `[Description]`) |
| RiskKind | Risk (0), Issue (1) — WO-2026-12 F-1 (int column `ProjectRisks.Kind`; the API writes the name) |
| ProjectStatusUpdateStatus | Draft (0), Submitted (1) — WO-2026-12 F-2; one-way (int column `ProjectStatusUpdates.Status`; the API writes the camelCase name) |
| ProjectDecisionStatus | Pending (0), Decided (1), Withdrawn (2) — WO-2026-12 F-3; both end states read-only for every role (int column `ProjectDecisions.Status`, a concurrency token; the API writes the camelCase name) |
| ProjectMeetingStatus | Processing (0), ReadyForReview (1), Completed (2), Failed (3) — WO-2026-14 MM-2 (int column `ProjectMeetings.Status`, a concurrency token; the API writes the camelCase name) |
| ProjectMeetingActionState | Proposed (0), Skipped (1), Created (2) — WO-2026-14 MM-2 (int column `ProjectMeetingActions.State`, a concurrency token) |
| WorkflowRequestType | DateChangeRequest, StatusChangeRequest |
| WorkflowRequestStatus | Pending, Approved, Rejected |
| ProjectApprovalStatus | Pending, Approved, Rejected |
| StrategicPlanStatus | Draft, PendingApproval, Approved, Archived |
| StrategicPlanApprovalStatus | Pending, Approved, Rejected |
| StrategicPlanApprovalRequestType | Initial, Revision |
| KpiDirection | HigherIsBetter, LowerIsBetter, OnTarget |
| KpiActualStatus | Draft, PendingApproval, Approved, Rejected |
| KpiActualPeriodType | Quarter, SemiAnnual, Annual |
| ActionItemUpdateStatus | Draft (0), Submitted (1) — WO-2026-11 A-3 |
| ScheduleChangeRecordType | Project (1), Milestone (2), ActionItem (3) — WO-2026-11 P-4b |
| ScheduleChangeCause | Direct (1), ApprovedRequest (2), FollowsProject (3), WidenedForItem (4) — WO-2026-11 P-4b; FollowsMilestone (5) — WO-2026-11 P-3 |
| DashboardTargetType | Role (1), User (2), Group (3), Everyone (4, D-3 — target id `*`) — WO-2026-11 D-1 (int column) |
| DashboardParameter | None (0), Department (1), Project (2) — WO-2026-12 F-8 (int column `Dashboards.RequiredParameter`; the API writes the camelCase name) |
| DashboardPaperSize | A4Landscape (0), A3Landscape (1) — WO-2026-12 F-8 (int column `Dashboards.PrintPaperSize`; the API writes the camelCase name) |
| WidgetCategory / WidgetSettingType | Strategy (1), Projects (2), Tasks (3), StaffPerformance (4), Risks (5), Portfolio (6) and OfficeActions (7) — WO-2026-12 W-1 (since W-4 also the five office tracker widgets), Project (8) — WO-2026-12 W-3, Roadmap (9) — WO-2026-12 W-5 / Integer (1) — WO-2026-11 D-1, Application layer (catalogue only, not stored) |
| WidgetWorkspaceFilter | Follows (1), Partly (2), None (3) — WO-2026-15 DB-1 (no catalogue widget is Partly or None since DB-2: the strategy widgets follow); Office (4) — WO-2026-12 W-1 (also the seven W-3 project widgets, the five W-4 office tracker widgets and the three W-5 roadmap widgets): the chosen workspace is the office (its departments' workspaces and owned projects count too). Catalogue only, sent as `workspaceFilter` (`follows` / `partly` / `none` / `office`) |

---

## Services (Application Layer)

| Service Interface | Responsibilities |
|-------------------|------------------|
| `IActionItemService` | CRUD, filtering, stats, overdue processing (comment methods removed in A-3), approved date/status change bypass. WO-2026-11 D-5: every list filter lives in one step (`FilterAsync`) shared by `GetAllAsync`, `GetAllAsync(filter, also)` (a server-built condition on top — never one from a request), `CountByStatusAsync` and `CountByMilestoneAsync`, so a count equals the rows of the same list; sort `statusDue` (status, planned end, id); WO-2026-12 W-4: sort `due` (planned end, id) and the filters `actualEndFrom` / `actualEndTo`. Applies the actual-date rule (`ActionItemActualDates`) on create, update, status change and the approved-status bypass; `RequiresStatusApproval` decides (for both PUT and PATCH `/status`) when a standalone item's move needs a request |
| `ActionItemActualDates` (static, `Application/Features/ActionItems`) | WO-2026-11 A-1 rule: `Resolve(previous, requested, resulting, current…, supplied…, today)` returns the actual start / end an item keeps after a save and throws `ArgumentException` for a refused value; `ApplyStatusChange(item, previous, requested, today)`; `Today(timeZoneId, utcNow)` / `TodayForWorkspaceAsync(calendars, workspaceId)` — the calendar day in the workspace calendar's time zone, UTC without a calendar |
| `ProjectActualDates` (static, `Application/Features/Projects`) | 2026-12-08 rule for a project's actual end: `ResolveEnd(previousStatus, resultingStatus, currentEnd, suppliedEnd, actualStart, actualStartChanged, today)` — a supplied end needs Completed (`OnlyWhenCompleted`) and may not be after today; not Completed → null; a move into Completed without one → today; while Completed missing keeps; end before the actual start refused when the save touches either date (a stored inconsistent pair never blocks an unrelated save). Refusals are `ProjectRuleViolationException` (400, message kept). Called by `ProjectService.UpdateAsync`; client copy `shared/utils/project-actual-dates.util.ts` — change both together |
| `ActionItemSourceRules` (static, `Application/Features/ActionItems`) | WO-2026-12 F-5: `ForCreate(source, reference, date, today)` and `AfterUpdate(item, dto, today)` (missing keeps; only a changed date checked), `Changes(item, dto)` (used by `ActionItemEditScope`), `CleanReference`, `ReferenceFits`, `IsKnown`, the messages. Client copy `action-source.util.ts` |
| `IOfficeScopeService` | WO-2026-12 F-5 (`Features/Dashboard/Services/OfficeScopeService.cs`). `ResolveAsync(officeWorkspaceId)` → `OfficeScope` (org-unit subtree, workspaces in it, office creators = (VP holders ∪ the workspace's listed office staff — F-6) ∩ the office workspace's admins and members) or null when the caller cannot see the workspace at workspace level (`DashboardWorkspaceAccess.VisibleAsync`) or it does not exist. Used by `ActionItemService.FilterAsync` and (F-6) `PortfolioSource` |
| `IPortfolioSource` | WO-2026-12 F-6 (`Features/Dashboards/Portfolio/PortfolioSource.cs`, scoped). `ComputeAsync(covered, office, period)` → `PortfolioData` (row set, departments, milestones, office actions) — see DashboardsController → Portfolio source. Read only through `IWidgetSources.PortfolioDataAsync` by `IPortfolioWidgetProvider`s |
| `IProjectSnapshotReader` | WO-2026-12 F-7 (`Features/Dashboards/Snapshots/ProjectSnapshotReader.cs`, scoped). The read side of the weekly snapshots — `GetHistoryAsync`, `GetPreviousWeekAsync` — through the caller's visibility (see the `ProjectSnapshot` entity). No HTTP route yet (W-1 / W-3) |
| `IBackgroundContext` | WO-2026-12 F-7 (`Common/Interfaces`; Infrastructure `HttpBackgroundContext`, scoped). `IsBackground` = no HTTP request on the flow (Hangfire workers, startup, console hosts). The snapshot job's entry point refuses unless it is true and nobody is signed in |
| `IProjectSnapshotWriteLock` | WO-2026-12 F-7 (Infrastructure `ProjectSnapshotWriteLock`, scoped). `AcquireAsync` → a claim (a transaction holding `sp_getapplock` exclusively on SQL Server, nothing on InMemory); `CommitAsync` commits, disposing without it rolls back — two runs at once leave one row per project and week |
| `IWorkspaceHierarchyWriteLock` | WO-2026-16 SW-1 (`WorkspaceHierarchyWriteLock`, Infrastructure). Opens the write's transaction and takes the application lock `ActionTracker.WorkspaceHierarchy`; nothing on InMemory. Used by workspace create under a parent, update, delete, restore and the two `/parent` routes |
| `IWorkspaceOfficeSettingsService` | WO-2026-12 F-6 (`Features/WorkspaceOffice`). Health thresholds get / set and the office staff list get / add / remove; access through `IProjectAccessService.EnsureCanManageWorkspaceAsync` (writes) and the workspace-level rule (reads) |
| `ActionItemStandalone` (static, `Application/Features/ActionItems`) | WO-2026-11 A-1b rule: `ForProject(projectId)` (create) and `AfterUpdate(stored, previousProjectId, newProjectId)` (update) — `IsStandalone` follows the project link and changes only when a save changes it; the client's value is ignored |
| `IActionItemWorkflowService` | Date change requests, status change requests, review/approve/reject, escalation handling, direction giving, pending summary. An approved status change applies the actual-date rule (A-1). WO-2026-11 P-4b: a project item's requests are reviewed by the project's managers, never the requester (`GetReviewablePendingRequestIdsAsync` feeds pending reviews and the summary; `CanUserReviewAsync`); approving a date request re-checks the project is open and the dates nest, and records the change (`ScheduleChangeLog`); a request is accepted while the item is not Done / Deferred / Cancelled (`DateChangeRequestRules.ItemStatusAccepts`) |
| `IWorkflowNotificationHelper` | Workflow-specific notification creation (in-app + SignalR + email) with manager resolution and deduplication. WO-2026-11 A-2 added `NotifySubItemAssignedAsync(subItemId, newAssigneeIds, actorUserId)` and `NotifySubItemCompletedAsync(subItemId, actorUserId)` — their first callers (the action-item workflow service sends its own notifications); they load by id, skip the actor and inactive users, and use the seeded `ActionItem.SubItemAssigned` / `ActionItem.SubItemCompleted` templates. WO-2026-11 A-3 added `NotifyActionUpdateSubmittedAsync(updateId, actorUserId)`: only for a submitted update (a draft, deleted update or deleted parent sends nothing); in-app type `ActionItem`, action type `UpdateSubmitted`, title "High-importance action update" when flagged; e-mail `ActionItem.UpdateSubmitted` with every body value HTML-encoded (`BuildActionUpdatePlaceholders`); recipients: the item's creator and assignees, plus the sub-item's assignees for a sub-item update — never the submitter, never inactive users. The two sub-item e-mails also HTML-encode every value since 2026-11-25 (`BuildSubItemPlaceholders`), as does the direction e-mail (`ActionItemWorkflowService.BuildDirectionGivenPlaceholders`, title included). (The older helper methods use e-mail keys such as `WorkflowDateChangeRequested` that the seeder never created, so those e-mails are skipped as "template not found" — unchanged.) WO-2026-11 P-2 added `NotifyProjectPeopleAddedAsync(projectId, added, actorUserId)`: in-app (type `Project`, action type `PersonAdded`, link `/projects/{id}`) and e-mail `Project.PersonAdded` (`BuildProjectPersonAddedPlaceholders`, every value HTML-encoded) to each person given a role, never the actor, inactive users skipped. WO-2026-11 P-4b added `NotifyProjectPlannedEndChangedAsync(projectId, oldEnd, newEnd, reason, actorUserId)`: in-app (type `Project`, action type `PlannedEndChanged`) and e-mail `Project.PlannedEndChanged` (`BuildProjectPlannedEndChangedPlaceholders`, every value HTML-encoded: old / new / baseline end, variance, reason, actor) to the lead PM, additional PMs and sponsors — never the actor, inactive users skipped. WO-2026-12 F-2 added `NotifyStatusUpdateRequestedAsync(requestId)` (in-app + e-mail `Project.StatusUpdateRequested` to the lead and additional PMs) and `NotifyStatusUpdateSubmittedAsync(updateId)` (in-app only to the sponsors and the requesters since the previous submitted update) — recipients from `StatusUpdateRecipients`, never the actor, inactive users skipped. WO-2026-12 F-3 added `NotifyDecisionRaisedAsync(decisionId, actorUserId)` (in-app + e-mail `Project.DecisionRaised` to the decision owner — also on a new owner), `NotifyDecisionDecidedAsync(decisionId)` (in-app + e-mail `Project.DecisionDecided` to the raiser, the lead and additional PMs) and `NotifyDecisionWithdrawnAsync(decisionId)` (in-app only to the owner) — recipients from `DecisionPeople`, never the actor, inactive users and people who no longer see the project skipped, values HTML-encoded, link `/projects/{id}?view=decisions` |
| `IActionItemUpdateService` | WO-2026-11 A-3. `GetAsync(actionItemId, subItemId?)`, `GetCountsAsync`, `CreateAsync` (draft or submit), `EditAsync`, `SubmitAsync`, `DeleteAsync` (soft). Implementation `Application/Features/ActionItemUpdates/Services/ActionItemUpdateService.cs`; `ActionItemUpdateLockedException` = 409 |
| `IActionItemSubItemService` | WO-2026-11 A-2. List / create / update / delete / tick / reorder sub-items with the rules above. Implementation `Application/Features/ActionItemSubItems/Services/ActionItemSubItemService.cs` |
| `ActionItemSubItemRules` (static) | A-2 pure rules: `DateRangeProblem`, `IsOutsideParentDates`, `ParentAcceptsChanges` (not Done / Cancelled), `SameDay`, `ToStoredDay`. Client copy: `sub-item-dates.util.ts` |
| `ActionItemSubItemCascade` (static) | A-2: `DeleteWithParentsAsync` / `RestoreWithParentsAsync` — used by `ActionItemService` and `ProjectService`; tracked changes only, the caller saves |
| `IProjectService` | CRUD, strategic objectives lookup, stats, cascade delete. WO-2026-11 P-1: the internal classification on create / update (through `IProjectClassificationService.EnsureAssignableAsync`), on every response (guarded to the project's own workspace) and as list filters. WO-2026-11 P-4b: `GetScheduleChangesAsync(projectId)`; `UpdateAsync` records date changes after the baseline, requires a reason for a later end (D3) and notifies a new end after the save |
| `IProjectClassificationService` | WO-2026-11 P-1 (`Application/Features/ProjectClassifications/Services/ProjectClassificationService.cs`). `GetForWorkspaceAsync`, `CreateAsync`, `UpdateAsync` (rename / (de)activate), `ReorderAsync`, `DeleteAsync` (soft, 409 while used), and `EnsureAssignableAsync(workspaceId, requestedId, currentId)` for `ProjectService`. `ProjectClassificationConflictException` = 409 |
| `IProjectAccessService` | WO-2026-11 P-2, ownership rule P-2b (`Application/Features/ProjectPeople/Services/ProjectAccessService.cs`; needs only the db context, so services create it next to theirs, like the filters; also DI-registered for `[WorkspaceSettingsAccess]`). `GetAsync(projectId, includeDeleted)` → `ProjectAccess` (`WorkspaceLevel`, lead / additional PM, sponsor, viewer, team member, `IsWorkspaceAdmin`, `HasManageRole` (Admin / PMO Head), `HasAdminRole`, `CanManage`, `CanSubmit`, `Roles`) or null when hidden; `EnsureCanManageAsync(projectId, includeDeleted)` (404 / 403); `CanWorkOnItemAsync` / `EnsureCanWorkOnItemAsync(itemId, subItemId?)` — P-2b: creator, assignees, whoever manages the project; standalone: creator, assignees, workspace admins, Admin; with a sub-item also its assignees; through a project role only P-2 (a PM, or a team member assigned to the item / sub-item); `EnsureCanDeleteItemAsync(ws, projectId, creator)` (B3); `CanGiveDirectionAsync` / `EnsureCanGiveDirectionAsync` (B4; line manager = KuEmployeeInfo supervisor, as `can-review`); `EnsureCanCreateInWorkspaceAsync(ws, project)` (B2); `CanManageWorkspaceAsync` / `EnsureCanManageWorkspaceAsync`; `IsWorkspaceLevelAsync`; batch `GetManyAsync` (project flags), `GetItemRightsAsync` (`canWork`, `canDelete`, `viaProjectRole`), `GetManageableWorkspaceIdsAsync` (`canManageSettings`) — the flags use these, so they equal the guards (`OwnershipRuleTests`). WO-2026-11 P-4b: `ProjectAccess.CanChangePlannedDates`, `EnsureCanChangeItemPlannedDatesAsync(projectId)` (404 hidden / 409 closed / 403 `PlannedDatesManagersOnly` for a non-manager on Active / On Hold) and on `ItemRights` a per-caller `PlannedDatesFrozen` and `CanRequestDateChange` (works on the item, status accepts, project open, no pending date request). Called by every write path under a project: `ProjectService` (update, delete, create's workspace check), `MilestoneService`, `ProjectRiskService`, `ActionItemService` (create, update incl. no-move / read-only tags, status, delete, restore), `ActionItemSubItemService`, `ActionItemUpdateService`, `DocumentService` (all eight types), `CommentService` (project / milestone / risk), `ActionItemWorkflowService` (requests, escalate, direction). WO-2026-12 F-3 added `EnsureCanDecideAsync(projectId, decisionOwnerUserId)` (the owner, a sponsor or the Admin role seen at workspace level; 403 `DecidersOnly`) and `GetDecisionRightsAsync` (`DecisionRights`: `CanManage`, `CanWithdraw`, `CanDecide`, `CanRestore` — the decision flags), called by `ProjectDecisionService`. `ProjectAccessDeniedException` (an `UnauthorizedAccessException`) = 403 with `message` (mapped by `ExceptionMiddleware` before its 401 case) |
| `IProjectStatusUpdateService` | WO-2026-12 F-2 (`Application/Features/ProjectStatusUpdates/Services/ProjectStatusUpdateService.cs`). `GetAsync`, `GetLatestAsync`, `CreateAsync` (draft or submit), `EditAsync`, `SubmitAsync`, `DeleteAsync` (soft, drafts), `RequestAsync`. Writes call `IProjectAccessService.EnsureCanManageAsync`, requests `EnsureCanRequestStatusUpdateAsync`; notifications after the save under `ExecutionContext.SuppressFlow()` (`QueueNotification`). Errors: 404 hidden project / not-visible update, 403 `ProjectAccessDeniedException`, 409 `ProjectStatusUpdateLockedException` / `ProjectStatusUpdateConflictException`, 400 field rules / report date |
| `IProjectDecisionService` | WO-2026-12 F-3 (`Application/Features/ProjectDecisions/Services/ProjectDecisionService.cs`). `GetListAsync` (`status`, `deleted`), `GetAsync`, `GetStatsAsync`, `GetOwnerCandidatesAsync`, `GetMineAsync`, `CreateAsync`, `UpdateAsync`, `WithdrawAsync`, `DecideAsync`, `DeleteAsync` (soft, pending only), `RestoreAsync`. Writes call `IProjectAccessService.EnsureCanManageAsync` (decide: `EnsureCanDecideAsync`) and `ProjectDecisionRules.EnsureOpen` (raise / edit / delete / restore); flags from `GetDecisionRightsAsync`; DEC-NNN with a retry on a concurrent duplicate; state changes saved against the `Status` / `IsDeleted` concurrency tokens; notifications after the save under `ExecutionContext.SuppressFlow()` (`QueueNotification`). Errors: 404 hidden project / decision, 403 `ProjectAccessDeniedException`, 409 `ProjectClosedForChangesException` / `ProjectDecisionLockedException` / changed meanwhile, 400 field rules / owner / milestone / needed-by date |
| `IStatusUpdateRequestRecorder` | WO-2026-12 F-2 (Infrastructure `Services/StatusUpdateRequestRecorder.cs`). `TryRecordAsync` — the 24-hour rule as one conditional insert under `UPDLOCK, HOLDLOCK` (SQL Server); InMemory: check, then insert |
| `StatusUpdateRecipients` (static, `Features/ProjectStatusUpdates`) | WO-2026-12 F-2. `ForRequestAsync` (lead + additional PMs), `ForSubmitAsync` (sponsors + requesters since the previous submitted update who still see the project) — active users only, never the actor |
| `DecisionPeople` (static, `Features/ProjectDecisions`) | WO-2026-12 F-3. `OwnerCandidatesAsync` (Q7: lead / additional PMs, sponsors, viewers, team members, workspace admins and members — the project's own people only for a project-role-only caller; active users; the picker and the check), `ForRaisedAsync` (owner), `ForDecidedAsync` (raiser + lead + additional PMs), `ForWithdrawnAsync` (owner) — active users who still see the project (`StatusUpdateRecipients.StillSeeProjectAsync`, public since F-3), never the actor |
| `StatusUpdateRules` (static, `Features/Dashboard/DashboardRules.cs`) | WO-2026-12 F-2. `IsWatched` (Active / On Hold), `DaysSince`, `StaleReference` (last submitted update ?? `ActualStartDate` ?? `CreatedAt`), `IsStale` (> `Portfolio:StaleAfterDays` days), `RequestWindow` (24 h), `BlocksNewRequest`, `BlockingRequestsAfter` |
| `PortfolioRules`, `HealthThresholds`, `PortfolioPeriod` (static / records, `Features/Dashboard/DashboardRules.cs`) | WO-2026-12 F-6. Pure functions over rows in memory, working days as a function (`ResolvedWorkCalendar.IsWorkingDay`): `ThresholdProblem` / `ThresholdsFor` (AM-3), `VarianceWorkingDays` (baseline end → planned end), `FinishVarianceWorkingDays` (AM-8), `PlannedPercent` / `WindowPercent` (Q5), `HasRag`, `RagHealth`, `Rag` (Q4: Red = Delayed or above red; Amber = At risk or at least amber; else Green; no baseline = health alone), `MilestoneForecastStatus` / `ForecastLabel` / `IsLateForecast`, `IsDueSoon`, `IsDueIn`, `IsOnTimeIn`, `DepartmentOf` (AM-1), `Trend` (none until F-7). `PortfolioPeriod.QuarterOf(today)` |
| `DecisionRules` (static, `Features/Dashboard/DashboardRules.cs`) | WO-2026-12 F-3. `DaysPending`, `IsOld` / `OldPredicate` (pending > `Portfolio:DecisionOldAfterDays` whole days), `IsOverdue` / `OverduePredicate` (pending with a needed-by date before today) — function and predicate, change both together |
| `IProjectPeopleService` | WO-2026-11 P-2. `GetAsync`, `AddAsync`, `RemoveAsync` (people endpoints), `StageForNewProjectAsync` / `StageForProjectUpdateAsync` (sponsors and the three lists inside the project save), `NotifyInBackground`, `LookupUsersAsync`, `GetAssignableUsersAsync(projectId)`, `GetAssigneePoolAsync`. `ProjectPersonConflictException` = 409. Rules in `ProjectPeopleRules` |
| `ProjectClassificationRules` (static) | P-1 name rules: `Clean`, `Normalize`, `NameProblem`, `CleanOrThrow`, `DuplicateName`. Client copy: `project-classification-rules.util.ts` |
| `IMilestoneService` | CRUD per project, stats. Baselining (`BaselineMilestonesAsync`) removed in WO-2026-11 P-4b (D6); a planned-date change after the baseline is recorded with the optional reason |
| `ProjectBaseline` (static, `Application/Features/Projects`) | P-4b rule 1: `Has(project)`, `CaptureAsync(db, project)` (project + live milestones + live items, through `IgnoreQueryFilters`; false and nothing changed when a baseline exists), `VarianceDays(value, baseline)` (calendar days, + = later). Called by `ProjectWorkflowService` on the final approval and the operational submit |
| `ScheduleChangeLog` (static, `Application/Features/Projects`) | P-4b rule 6: `Record(db, projectHasBaseline, …, cause, reason, workflowRequestId)` — adds a `ProjectScheduleChange` when the project has a baseline and a day changed, `ChangedByUserId` = the request user; `CleanReason` (trim, ≤ 1,000 or 400); `ReasonRequiredForLaterEnd` (D3 wording). **Every code path that changes a planned date of a project, milestone or item must record through it.** Client copy of D3: `reasonRequiredForProjectEnd` in `schedule-baseline.util.ts` |
| `ProjectContentRules` (static, `Application/Features/Projects`) | P-4 open / closed rules; P-4b `PlannedDatesEditable(status, managesProject)` (Draft, or a manager on Active / On Hold) and `PlannedDatesClosedReason(status)` (the 409 wording for Pending Approval / Completed / Cancelled) |
| `DateChangeRequestRules` (static, `Application/Features/ActionItems`) | P-4b: `ItemStatusAccepts(status)` — a date request is accepted while the item is not Done / Deferred / Cancelled; shared by the request guard and the `canRequestDateChange` flag |
| `IProjectRiskService` | CRUD per project, risk stats, scoring; every method under the route's live, visible project and on a risk of that project (AM-9) |
| `IWorkspaceService` | CRUD, summary stats, admin assignment, **member CRUD (add/remove/list)**, **strategic-plan link/unlink**, enriched active-users + strategic-plans dropdowns |
| `IWorkspaceAccessResolver` | Returns the set of workspace IDs visible to a user; `null` means unrestricted (Admin / PMO Head / PMO Analyst). Drives workspace + project + action-item list filtering. Includes the sub-workspaces of the user's divisions (WO-2026-16 SW-2). Private workspaces are additionally hidden from non-members by the global query filters, even for unrestricted roles. WO-2026-11 P-2: `GetProjectRoleProjectIdsAsync(userId)` (live projects where the user is lead PM, sponsor or a project member — the lists, My Projects and the dashboards add them) and `IsWorkspaceLevelVisibleAsync(userId, workspaceId)` (the workspace-level rule). |
| `ICurrentUserService` | Request user id from `ClaimTypes.NameIdentifier` (`null` outside HTTP requests). Injected into `AppDbContext` and exposed as `IAppDbContext.CurrentUserId`; drives the private-workspace query filters on `Workspace`, `Project`, `Milestone`, `ActionItem`, `ProjectRisk`, `ActionItemSubItem` and `ActionItemSubItemAssignee` (combined with their soft-delete filters). `null` = system context, unrestricted. Queries that call `IgnoreQueryFilters()` (include-deleted lists, restores, workflow requests) re-apply the rule via `PrivateWorkspaceQueryExtensions.WhereWorkspaceVisibleTo(db)` (P-2: takes the db context; overloads for ActionItem, ActionItemSubItem, ActionItemTag, Project, Milestone, ProjectRisk). **Project people (WO-2026-11 P-2):** `AppDbContext.ProjectRoleProjectIds` / `ProjectRoleWorkspaceIds` (live projects where the request user is lead PM, sponsor or a project member, and their workspaces; worked out once per context and user, reset after a save that touches projects, sponsors or project members) are filter parameters: projects, milestones, risks, action items (only in the project's own workspace), sub-items and their assignees, action updates and tag links of those projects are visible to them; the Workspace row too, **only** so joins keep the rows — reads of a workspace's own data use `WhereWorkspaceLevelVisibleTo(userId)` (the rule as before P-2) and the routes that take a workspace id carry `[WorkspaceLevelAccess]`; a classification only when it is their project's own. They cannot be navigations inside the filters: Workspace → Project → Workspace is a cycle EF Core does not detect (verified: stack overflow) |
| `IDashboardService` | KPI metrics, management dashboard, team workload |
| `IDashboardAnalyticsService` | Scoped aggregations for the Overview, Action Items, Projects and Strategy dashboards (`GetMyActionsAsync`, `GetTeamActivityAsync`, `GetActionItemsAsync`, `GetProjectsAsync`, `GetStrategyAsync`). WO-2026-11 D-2: an overload of each taking a `DashboardNarrowing` (`GetActionItemsAsync` also the trend's weeks); the old ones delegate with none. WO-2026-11 D-5: `GetStaffPerformanceAsync(narrowing, periodDays, reliableFrom)` (own slim projection; the existing queries are unchanged) and `GetKpiMeasuresAsync(kpiId, year)` (null when the KPI is not among the caller's strategy figures). WO-2026-15 DB-2: `GetStrategyAsync(year, narrowing)` and `GetKpiMeasuresAsync(kpiId, year, narrowing)` read the plans in view (scope ∩ linked to the narrowing's workspaces) |
| `IWidgetDataService` | WO-2026-11 D-2 (`Features/Dashboards/Widgets/WidgetDataService.cs`). `GetWidgetDataAsync`, `GetDashboardDataAsync` (one `IWidgetSources` per distinct scope), `GetDrilldownItemsAsync`; dashboard, widget and scope from `IDashboardViewerService.GetShownWidgetsAsync`. D-5: `GetDrilldownItemsAsync(…, measure)` and `GetDrilldownStatusCountsAsync` — the measure's predicate built on the server from the widget's stored `periodDays` and `StaffPerformanceOptions` |
| `IWidgetDrillService` | WO-2026-11 D-5 (`Features/Dashboards/Widgets/WidgetDrillService.cs`). The drill-down levels no widget's data holds: `GetProjectMilestonesAsync` (project in the widget's scope, milestones as `milestonesTotal` counts them, `actionCount` from the list's own filter) and `GetKpiMeasuresAsync` (via `IDashboardAnalyticsService.GetKpiMeasuresAsync`, a list the caller may not open left out with the reason) |
| `IWidgetSourceFactory` / `IWidgetSources` / `IWidgetDataProvider` | WO-2026-11 D-2. Request-scoped sources (each computed once per scope and year) and one provider per catalogue key (`Widgets/Providers`). `WidgetScopeFilters.ApplyListScopeAsync` — the server-set scope of the Recent widget and the drill-down route; since WO-2026-12 W-2 `WidgetScopeFilters.PortfolioItemScopeAsync` — a portfolio widget's item scope (the drill-down route and the office list; `DashboardContextRules.ItemPredicate` over the kept projects and departments, the office as `workspaceId` cleared) — and `IWidgetSources.PortfolioItemsAsync(filter, also)`, the action-item list in that scope (portfolio widgets only). WO-2026-12 W-3 (`WidgetSources.Project.cs`, partial): `ProjectFactsAsync`, `PendingDecisionsAsync`, `ProjectHistoryAsync`, `ProjectRisksAsync` — each read once per request and project. WO-2026-12 W-4 (`WidgetSources.OfficeActions.cs`, partial): `OfficeActionFactsAsync` — the source, priority, owners, pending extension request and last submitted update of each office action of the row set, through the query filters, once per request (portfolio widgets only) |
| `IDashboardViewerService` | WO-2026-11 D-1 (`Application/Features/Dashboards/Services/DashboardViewerService.cs`). `GetMineAsync`, `GetAsync(dashboardId)` (404 unless assigned, active and live), `GetScopeAsync(dashboardId, widgetId?)`, `GetShownWidgetsAsync(dashboardId, widgetId?)` (D-2: the shown widgets with config and scope, link rows read once; a widget not shown 404, shown to the audience but missing its permission `DashboardWidgetForbiddenException` → 403), `GetCatalog`. Reads the request user from `IAppDbContext.CurrentUserId`; uses `IWorkspaceAccessResolver` and `IEffectivePermissionService`. D-3: `GetMineAsync` with the widgets shown, `GetShownWidgetsAsync(…, workspaceId)` (one more link) and `GetWorkspaceOptionsAsync` (what can be chosen) |
| `IDashboardAdminService` | WO-2026-11 D-1. Dashboard CRUD, active flag, soft delete / restore, clone, widgets (add / update / delete / reorder / audience / workspaces), assignments, workspace links; the system lock (`DashboardConflictException.SystemLocked`, 409) on everything but assignments. D-4: `SaveDefinitionAsync` — the whole builder in one transaction (see `PUT /{id}/definition`), with `IEffectivePermissionService` for the Edit / Assign split and `IDashboardVersionLock` for the version |
| `IDashboardPreviewService` | WO-2026-11 D-4 (`Features/Dashboards/Services/DashboardPreviewService.cs`). The builder's preview: layout for the person asked for (`IDashboardViewerService.LoadViewerAsync` / `GetDashboardsForAsync`, the pure `DashboardAudience` rules), figures for the caller only (`GetCallerScopesAsync` + `IWidgetDataService.GetDataAsync`) |
| `IDashboardVersionLock` | WO-2026-11 D-4. Interface in Application, `Infrastructure/Services/DashboardVersionLock.cs`: opens the save's transaction and stamps the dashboard row with `ExecuteUpdate … WHERE COALESCE(UpdatedAt, CreatedAt) = @expected` (the row stays locked until commit / rollback); 0 rows = 409 or 404. On the InMemory provider it only compares (no transactions there). Checked on a throwaway LocalDB: 20 rounds of two concurrent saves, one winner each; a save waiting on the row gets 409 after the first commits |
| `IUserGroupService` | WO-2026-11 D-1. Group CRUD, soft delete / restore, members (active users only) |
| `WidgetCatalog` / `WidgetSettings` (static, `Features/Dashboards/Widgets`) | WO-2026-11 D-1. The catalogue keys (32 of Appendix A + 3 of D-2: `actions.summary`, `projects.portfolio` — `Workspaces.View` —, `projects.behind-baseline`; + 6 of WO-2026-12 W-1 in the categories `Portfolio` / `OfficeActions`: `portfolio.stats`, `.department-health`, `.attention`, `.type-split`, `.upcoming-gates` — `Projects.View` — and `office.actions-by-department` — `Dashboard.View` —, each `WorkspaceFilter = Office`; + 3 of W-2; + 7 of WO-2026-12 W-3 in the category `Project`: `portfolio.project-table`, `.baseline-vs-forecast` — `Projects.View` — and `office.actions-list` — `Dashboard.View` —, each `WorkspaceFilter = Office`; `project.header`, `.stats`, `.milestones`, `.progress-history`, `.decisions`, `.risks-issues`, `.latest-status` — `Projects.View`, `WorkspaceFilter = Office`; + 5 of WO-2026-12 W-4 in the category `OfficeActions`: `office.actions-stats`, `.actions-tracker`, `.actions-by-owner`, `.actions-by-source`, `.actions-closed-per-week` — `Dashboard.View`, `WorkspaceFilter = Office`, settings in `OfficeTrackerWidgetSettings`; + 3 of WO-2026-12 W-5 in the category `Roadmap`: `roadmap.gantt`, `.load-by-month`, `.watch-list` — `Projects.View`, `WorkspaceFilter = Office`: 59) with category, required permission (`WidgetPermissions`, equal to `PermissionPolicies`), default span and settings schema; `Find(key)` (exact); `WidgetSettings.Normalize` (400 on a broken schema) and `ToElement` |
| `DashboardNameRules` / `DashboardAudience` / `DashboardScopeRules` (static, `Features/Dashboards/DashboardDefinitionRules.cs`) | WO-2026-11 D-1 pure rules: names (clean, normalize, 1–100, "Copy of …"), target matching and the User → Group → Role rank, the widget audience rule, the link intersection. `DashboardConflictException` (409). `DashboardWorkspaceAccess.VisibleAsync` (internal) is the one "which of these workspaces does the caller see" rule for the scope and for naming links |
| `INotificationService` | CRUD notifications, read/unread tracking, summary |
| `IEmailTemplateService` | CRUD templates, delivery logging |
| `IMailServerConfigService` | Read / upsert the active mail-server configuration; encrypts the password on save (via `ISecretProtector`) and decrypts at send time. `EmailSender` calls `GetActiveSmtpSettingsAsync()` and falls back to bound `SmtpSettings` from `appsettings.json` when no row exists. |
| `ISecretProtector` | Symmetric-encryption wrapper over `IDataProtectionProvider` (purpose `ActionTracker.MailServerConfig.Password.v1`) used to protect SMTP passwords (and any future secrets at rest). |
| `ISecretProtector` keyed `SecretPurposes.DocumentAiApiKey` → `ConfiguredKeySecretProtector` | WO-2026-14 MM-1 (owner decision 1, option B). AES-256-GCM with the server's `SecretProtection:Key`; a sub-key per purpose (HKDF-SHA256); values `v<version>:` + Base64 of nonce, tag and cipher text, the version and the purpose bound in as associated data; older keys read from `SecretProtection:PreviousKeys:<version>`. `UnavailableReason` (a new default member of `ISecretProtector`, null for the Data Protection one) says why it cannot protect — the key missing, not 256 bits, a bad version. It never logs a key |
| `IDocumentAiConfigService` | WO-2026-14 MM-1. The settings row: `GetAsync` (defaults, `problems`), `UpdateAsync` (missing keeps; the key protected, never answered), `TestAsync`, `IsActiveAsync`, `EnsureAvailableAsync` — the only way MM-2 gets the connection (503 while off or unusable) |
| `IDocumentExtractionClient` → `ConverterApiClient` | WO-2026-14 MM-1. The ConverterAPI's six calls over the named HttpClient `ConverterApi`; the key only in the `X-API-Key` header; each failure a `ConverterFailureKind` with the application's sentence; reads retried once on a connection failure, a file never sent twice |
| `IProjectMeetingService` | WO-2026-14 MM-2. The meetings of a project: list, one, upload (202; checks in the work order's order), retry (the uploader of a Failed import), soft delete; marks a meeting Failed that is still Processing 135 minutes after its attempt started |
| `IProjectMeetingReviewService` | WO-2026-14 MM-3. The review of a meeting that was read and its convert: review (owner suggestions from `MeetingOwnerMatcher`, the existing date rules' sentences as flags), corrections, skip / complete / re-open, convert through the web create route's DTO, validation and `CreateAsync` (one transaction and one item per row; refusals through the controller's `MeetingConvertHooks`), an item's meeting |
| `IMeetingExtractionQueue` → `HangfireMeetingExtractionQueue` (Testing: `RecordingMeetingExtractionQueue`) | WO-2026-14 MM-2. Enqueues / schedules `MeetingExtractionHangfireJob.Run(meetingId, attempt)` on the Data Sync Hangfire server (queue "default") — nothing of a document in the arguments |
| `IMeetingExtractionJob` → `MeetingExtractionJob` | WO-2026-14 MM-2. One step of an import: start (file sent once), poll, read the answer (`MinutesReader`), propose the actions, notify the uploader. Outside a request only; never creates an action item or assigns anyone |
| `IProjectMeetingImportLock` → `ProjectMeetingImportLock` | WO-2026-14 MM-2. `sp_getapplock` on the user and the project inside the upload's / retry's transaction, so the one-running and hourly checks cannot be passed twice at once |
| `IDataSyncService` | Admin Data Sync operations: list jobs (with Hangfire next-run + running flag), update schedule (validates cron/time zone, re-registers), trigger immediate run (409 if already running), probe, run history, and `EnsureJobsRegisteredAsync()` at startup. |
| `IDataSyncJobHandler` | One per sync job (`JobKey`, defaults incl. `DefaultTimeZoneId` / `DefaultEnabled` (F-7), `ExecuteAsync`, `ProbeAsync`). Implementations: `EmployeeInfoSyncJobHandler` (`employee-info-sync`), `PortfolioSnapshotJobHandler` (`portfolio-snapshot`, WO-2026-12 F-7 — see DataSyncController). |
| `IDataSyncJobRunner` | Invoked by Hangfire via `DataSyncHangfireJob`; writes the `DataSyncJobRuns` row, resolves the handler, records outcome and updates the job's last-run summary. |
| `IDataSyncScheduler` | Scheduler abstraction (`AddOrUpdate` / `Remove` / `TriggerNow` / `GetNextExecutionUtc` / validation). `HangfireDataSyncScheduler` in normal environments, `NoOpDataSyncScheduler` under `Testing`. |
| `IWorkCalendarService` | Work calendars (WO-2026-11 C-1). Admin CRUD, `SetDefaultAsync`, `RestoreAsync`, `GetUsageAsync`, and the calculation API for other features: `GetDefaultAsync()` / `GetForWorkspaceAsync(workspaceId)` return a `ResolvedWorkCalendar` (the workspace's own calendar, or the default when it has none or the caller cannot see the workspace). Implementation `WorkCalendarService` lives in `Application/Features/Calendars/Services`. Throws `KeyNotFoundException` (404), `ArgumentException` (400), `InvalidOperationException` (409). C-3 adds the working-day rule `EnsureWorkingDaysAsync(workspaceId, checks)` (throws `NonWorkingDateException`) and the workspace setting: `GetWorkspaceCalendarAsync(workspaceId, from, to)`, `SetWorkspaceCalendarAsync(workspaceId, dto, userId)` (validated by `SetWorkspaceCalendarDtoValidator`), `GetWorkspaceCalendarOptionsAsync()`. Changing a workspace's calendar needs no cache clear — the cache is keyed by calendar and the workspace → calendar link is read from the database each time. |
| `WorkingDateCheck` / `NonWorkingDateException` | `Application/Features/Calendars`. One date being saved with the value it replaces (`New(field, value)` on create, `Changed(field, value, current)` on update; `IsChanged` compares calendar days), and the 400 raised when a checked date is not a working day (`CalendarName`, `Dates` = field, date, next working day). |
| `ResolvedWorkCalendar` | Immutable in-memory snapshot of one calendar — no database access. `IsWorkingDay(date)`, `NextWorkingDay(date)` (the date itself when it is already a working day), `PreviousWorkingDay(date)`, `AddWorkingDays(date, n)` (start date not counted; negative moves back; 0 = unchanged), `WorkingDaysBetween(start, end)` (both ends counted; 0 when end < start), `GetWorkingHours(date)`. An exception overrides the weekly pattern; when several cover a date the most specific wins, in this order (C-3 — the result no longer depends on database order): shortest range; non-working before working; a working exception with hours of its own before one without; shorter working day; earlier start time; name (ordinal); earlier start date. The client copy in `work-calendar.util.ts` uses the same order. |
| `WorkCalendarCache` | Singleton cache of resolved calendars. Cleared after every calendar write; a version stamp stops a calendar read before a concurrent write from being cached after it; entries also expire after 10 minutes so a second app instance cannot serve a stale calendar for long. |
| `IAuthService` | Login, Azure AD validation, token refresh, logout |
| `IUserManagementService` | CRUD users, role assignment (with Strategy Editor org-unit-level guard), KU employee search, activation |
| `EmailSender` (`IEmailSender`) | Resolves a template by key and sends it (MailKit; DB mail settings, `Smtp` fallback; logs to `EmailLogs`). Placeholder values go into the HTML **body as they are** — callers HTML-encode user text. For the **subject** (plain text) `ResolveSubject` HTML-decodes the values first (2026-11-25), so one encoded value reads correctly in both; a raw value is unchanged. Unknown `{{…}}` placeholders are removed |
| `ICommentService` | CRUD polymorphic comments on `ActionItem` (read only since A-3), `Project`, `Milestone`, `ProjectRisk`; every call checks the parent through the query filters (A-3, fix 3) |
| `IDocumentService` | List / upload / download / delete documents for the eight supported types, each call taking a `DocumentCaller` (user + `ActionItems.View` / `Edit`); parent visibility (404), locks (`DocumentLockedException`, 409), delete rights, caps (10 per KPI target / actual, action item, sub-item, update); strategic-scope-aware for KPI evidence (WO-2026-11 A-4) |
| `IActionItemTagService` | WO-2026-11 A-5 (`Application/Features/Tags/Services/ActionItemTagService.cs`). `ResolveAsync(workspaceId, names)` — the workspace's tags for those names, created there when missing (saved on their own; a unique-index clash with a request creating the same tag at once is retried and links the other tag); `ReplaceItemTagsAsync` (tracked; refuses a tag of another workspace); `GetItemTagNamesAsync` (workspace move); `FillTagsAsync` (responses; never a tag of another workspace); `GetWorkspaceTagsAsync` (404 when the workspace is hidden); `GetMyActionTagsAsync`; `IsAvailableAsync` / `EnsureAvailableAsync` (`TagsUnavailableException` → 503). Used by `ActionItemService` (create, update incl. the carry-over, list filter, responses) and `TagsController` |
| `TagRules` (static) | A-5 rules: `Clean`, `Normalize`, `Problem` (server wording), `CleanAll` (throws `TagRuleException`, an `ArgumentException` → 400). Client copy: `tag-rules.util.ts` |
| `ITagSchemaState` / `TagSchemaState` | A-5. Whether the tag tables exist (`INFORMATION_SCHEMA.COLUMNS` for `Tags` / `ActionItemTags`, compared with the model by `EfDatabaseSchemaOperations.FindMissing`). Singleton: once found the answer is kept; while missing the database is asked again at most once a minute (`RecheckInterval`), so applying `Add_ActionItemTags` takes effect without a restart; the InMemory provider always has them. Logs one warning while they are missing |
| `IUserRoleService` | WO-2026-11 A-4. `IsInRoleAsync(userId, role)` from ASP.NET Identity (`UserRoleService` in Infrastructure) — used for the Admin delete right on action-item files |
| `IStrategicObjectiveService` | CRUD by org unit, soft delete/restore — all reads/writes go through `IStrategicScopeService` |
| `IStrategicPlanService` | CRUD strategic plans, active-plan lookup, soft delete with delete-while-children block, uniqueness enforcement, in-app + email fan-out to in-scope Strategy Editors on creation. Update/Delete now lock-guarded (CR-001-E). |
| `IStrategicPlanWorkflowService` | Submit / Request Revision / Review for strategic plans. Resolves reviewer via `IApprovalAuthorityResolver`, fires submit/review notifications, exposes `GetLockStateAsync` (CR-001-D + CR-001-E). **CR-001-G**: revision requests now point at a draft plan (not the published row). On final-level approval of a Revision the service calls `IStrategicPlanDraftService.PromoteDraftAsync` to merge the draft back into the published row. |
| `IStrategicPlanDraftService` | **CR-001-G**. `OpenDraftAsync` (clone published graph), `GetCurrentDraftIdAsync` (peek), `CancelDraftAsync` (hard-delete), `PromoteDraftAsync` (atomic merge into published — field-level update on rows with `Original*Id`, new rows rebranded by re-parenting FKs and clearing the draft flag, removed published rows soft-deleted with the linked-project guard rerun, draft graph then hard-deleted). |
| `IStrategicPlanLockGuard` | `EnsureNotLockedAsync(planId)` / `EnsureNotLockedForOrgUnitAsync(orgUnitId)` (throwing) and `IsLockedAsync(planId)` / `IsLockedForOrgUnitAsync(orgUnitId)` (non-throwing) — sprinkled across plan/objective/KPI/target mutation handlers. **Post CR-001-G semantics**: published plans in Approved / PendingApproval / Archived are *permanently locked* (no temporary unlock during revision — drafts are the working copy). Draft plans are editable while `Status = Draft` and locked once submitted (`Status = PendingApproval`). The guard reads with `IgnoreQueryFilters()` so it can answer for draft rows. The non-throwing variants enable field-level lock decisions: `KpiService.BulkUpsertTargetsAsync` calls `IsLockedForOrgUnitAsync` and, when locked, pins `Target` / `Baseline` / `DataSource` / `CalculationNotes` / `Direction` to their stored values while accepting incoming `Actual` + `Notes` (per CR-001-F §4.5: actuals stay editable on locked plans). New month rows still throw, and any Target-value change still throws. |
| `IApprovalAuthorityResolver` | Walks org-unit chain to closest level-3 ancestor and returns its head as the configured plan approver, or null when unconfigured (CR-001-H). |
| `IKpiService` | CRUD, monthly targets, bulk upsert (extended with Baseline/DataSource/CalculationNotes/Direction; null-means-no-change) — all reads/writes scope-checked via parent objective's org unit, mutations lock-guarded (CR-001-E). |
| `IKpiActualService` | CR-001-F. CRUD for KPI actuals, period-aware grid (`GetGridAsync`), per-slot history, cross-target list by KPI. Computes direction-aware achievement %. Scope-checked via parent KPI's org unit. **Does NOT call the plan lock guard** — actuals stay editable on Approved plans. |
| `IKpiActualWorkflowService` | CR-001-F. Submit / Review for KPI actuals. Period-end gate via `KpiPeriodCalendar`. Reviewer resolved via `IApprovalAuthorityResolver` (level-3 head). Fires `KpiActual.Submitted` / `KpiActual.Reviewed` notifications + email + PMO Head cc. |
| `IStrategicScopeService` | Resolves role-based org-unit visibility — Admin / PMO Head / PMO Analyst / Project Manager / Workspace Admin → unrestricted; Strategy Editor → user's level-2 ancestor + descendants; enforces write scope for strategic items |
| `IOrgUnitService` | Tree, CRUD, soft delete hierarchy |
| `IReportService` | CSV export, summary statistics |
| `IRoleManagementService` | CRUD roles, user assignment, permission matrix |
| `IPermissionCatalogService` | CRUD areas, actions, mappings |
| `IRolePermissionService` | CRUD role permissions, matrix queries |
| `IUserPermissionOverrideService` | CRUD user overrides |
| `IEffectivePermissionService` | Calculate merged effective permissions |
| `IOrgUnitScopeResolver` | Resolve visible org units for user |
| `IUserLookupService` | User lookup and KU employee directory integration |

---

## Middleware

| Middleware | Purpose |
|-----------|---------|
| `RequestLoggingMiddleware` | Logs every HTTP request: `[Method] Path responded StatusCode in {N}ms` |
| `ExceptionMiddleware` | Catches unhandled exceptions, returns RFC 7807 ProblemDetails JSON, suppresses stack traces in production. WO-2026-11 P-4: `ProjectRuleConflictException` → 409 (before the general `InvalidOperationException` mapping); exceptions marked `IUserFacingException` carry their text in `message` in every environment |
| `PermissionEnforcement` | Extension point for permission-audit middleware |

---

## Middleware Pipeline Order

1. RequestLoggingMiddleware
2. ExceptionMiddleware
3. HTTPS Redirection (non-dev only)
4. CORS
5. Authentication
6. Authorization
7. PermissionEnforcement
8. Swagger
9. Controllers & SignalR Hubs

---

## Database Seeding (Startup)

1. **Migrate on startup — switchable** (WO-2026-11 A-3, fix 0; `Infrastructure/Data/Startup/DatabaseStartup.cs` + `EfDatabaseSchemaOperations`). `Database:MigrateOnStartup` (default **true** when missing): true → `MigrateAsync`, logging the migrations it applies; false → nothing applied, a warning names each pending migration and the API still starts (the git-ignored local `appsettings.json` sets false). `EnsureCreatedAsync` when the integration-test host swaps in the EF InMemory provider. While migrations are pending, every seeder below runs through `DatabaseStartup.RunSeederAsync`: it compares the tables / columns the seeder needs with `INFORMATION_SCHEMA.COLUMNS` and skips it with a warning when one is missing, and also skips (warning) when the seeder fails with SQL error 207 / 208; any other error still stops the start. Covered by `DatabaseStartupTests`
2. **RoleSeeder** — seeds the 11 application roles (Admin, Workspace Admin, PMO Head, PMO Analyst, Project Sponsor, Project Manager, Project Coordinator, Team Member, Strategy Editor, Viewer, VP — WO-2026-12 F-5); idempotent (an existing role of the same name is kept). Also deletes deprecated **Manager** and **User** roles when they are still present
3. **PermissionCatalogSeeder** — seeds permission areas, actions, area-action mappings
4. **DefaultRolePermissionsSeeder** — seeds default permissions for each role (idempotent — only inserts keys with no row at all, soft-deleted rows included, so grants removed in the role UI stay removed; covered by `DefaultRolePermissionsSeederTests`). Team Member → ActionItems View / Create / Edit (Create since A-1b). Includes the Strategy Editor permission set (View/Create/Edit/Delete on Strategic Objectives + KPIs, View on Dashboard / OrgChart / Notifications). WO-2026-12 F-5: the **VP** role's ten rows (View on Dashboard, Workspaces, Projects, Milestones, ActionItems, StrategicObjectives, KPIs, StrategicPlans, KpiActuals; ActionItems.Create) — `VpRoleSeedTests`
5. **EmailTemplateSeeder** — **insert-only** since WO-2026-11 A-3 (fix 1): inserts the templates whose key is missing (a soft-deleted template counts as existing) and never changes an existing template's subject or body, edited or not. 37 templates since WO-2026-12 F-3 (`Project.DecisionRaised` / `Project.DecisionDecided` added; F-2 added `Project.StatusUpdateRequested`; P-4b added `Project.PlannedEndChanged`; P-2 added `Project.PersonAdded`; A-3 added `ActionItem.UpdateSubmitted`; A-2 added `ActionItem.SubItemAssigned` / `ActionItem.SubItemCompleted`). Before A-3 a missing key also made it overwrite every existing body that differed from the seed — that pass is gone, so a wording change to an existing template needs its own explicit update (touching a template only while its body still equals the old seed). `SeedTemplates()` exposes the seed list to tests. Pinned by `EmailTemplateSeederTests`
6. **WorkCalendarSeeder** — inserts the default calendar "KU Standard" (Monday–Friday 08:00–17:00, Saturday–Sunday off, `Asia/Dubai`) when no calendar exists, so it runs once on a clean database and once on an existing database after `Add_WorkCalendars`; promotes the oldest active calendar if calendars exist but none is the default. Idempotent
7. **SystemDashboardSeeder** (WO-2026-11 D-3) — **insert-only**: the standard dashboards (`Application/Features/Dashboards/SystemDashboards.cs`) that are missing, each with its widgets and one assignment to everyone — on a new database 5 dashboards, 30 widgets, 5 assignments, 1 widget audience (`projects.portfolio` → the Admin role). **WO-2026-11 D-5:** "Staff performance" (`staff`, sort order 5: `staff.on-time-ranking` 2 + `staff.overdue-by-person` 2, `staff.scorecard` 3, settings `{}`); on production (the four D-3 dashboards seeded 2026-12-03) the next API start inserts exactly 5 rows — 1 `Dashboards`, 3 `DashboardWidgets`, 1 `DashboardAssignments` (Everyone, `*`) — and changes nothing else. Its widgets need `ManagementDashboard.View`, which no role holds, so nobody has the tab until it is granted. Found by `SystemKey` in any state (a deleted one counts as existing); an existing dashboard is never changed, so an assignment an administrator removed stays removed; a name a live dashboard has taken becomes "… (standard)"; one save per dashboard, and an instance that loses a race with another start goes on. Skipped with a warning while its tables are missing (`RequiredEntities`). A change to `SystemDashboards.All` reaches new databases only. **WO-2026-12 W-6:** five executive dashboards: `exec-overview` (sort 6, 6 widgets), `exec-department` (7, 4), `exec-project` (8, 7), `exec-actions` (9, 5) and `exec-roadmap` (10, 3). Each has its F-8 context settings and the four drill targets, and is assigned to the **VP** role (`SystemDashboardDefinition.ForRole`, by `AspNetRoles.Id`). While the role is missing, the definition is skipped with a warning and inserted at a later start. The targets are set only on dashboards inserted in the same run, after the first save and before the commit of one transaction. On a database with the five standard dashboards, the next start inserts exactly 35 rows: 5 `Dashboards`, 25 `DashboardWidgets`, 5 `DashboardAssignments` (Role VP); no audience, no workspace link. In ActionsCenter they were inserted on 2026-12-10 at 06:49:41 UTC
8. **AdminBootstrapSeeder** — seeds the bootstrap admin user

### Developer Experience (Startup)
- In **Development** environment, the host registers an `ApplicationStarted` callback that opens the system browser to `{baseUrl}/swagger` automatically. Works regardless of `dotnet run` / Visual Studio / VS Code launch path. `launchSettings.json` keeps `launchBrowser=false` to prevent duplicate tabs.

---

## Key Architectural Decisions

| Decision | Rationale |
|----------|-----------|
| Soft Deletes | Preserves audit trail, recoverable via restore endpoints |
| Denormalized Permissions | Stores AreaName/ActionName for fast reads without FK joins |
| Polymorphic Relationships | Documents/Comments use string type discriminators |
| Org Unit Scoping | Multi-tenant data isolation via org unit hierarchy |
| Auto-Seeding | Permission catalog seeded on startup for consistency |
| UTC Everywhere | All datetimes internally UTC with EF value converters |
| Hybrid Auth | Dual JWT schemes (local + Azure AD) routed via tid claim |
| FluentValidation | Auto-validated DTOs before handlers run |
| Async All the Way | All I/O operations use async/await |
| Auto-Generated Codes | ActionId (ACT-001), ProjectCode (PRJ-YYYY-001), MilestoneCode (MS-YYYY-001), RiskCode (RISK-001), ObjectiveCode (SO-001) |
| Progress Clamping | ActionItem.Progress auto-clamped to 0-100 |
| Token Rotation | Refresh tokens invalidated on use for security |
| Cascade Deletes | Soft-deleting projects cascades to milestones and action items |
| SignalR | Real-time communication hub for notifications |
| Centralized Role Constants | All role names live in `AppRoles` — no magic strings |
| Two-Layer Org Scoping | `IOrgUnitScopeResolver` (data-tier visibility) + `IStrategicScopeService` (role-driven Strategy/KPI scope) |
| Per-Entity Document Caps | Document attachments throttled per entity type (KPI target / actual, action item, sub-item, update → 10 files) |
| Tags belong to one workspace | A tag is a row of one workspace (unique name per workspace); names are only looked up in the item's own workspace and lists filter by tag id, so a tag name never crosses workspaces; moving an item re-resolves its tag names in the new workspace (WO-2026-11 A-5) |
| Features that survive a pending migration | The action-item queries never join the tag tables and `TagSchemaState` switches tags off until they exist, so the API can run with `Add_ActionItemTags` pending: items read and save as before, tag calls get 503 (WO-2026-11 A-5) |
| Documents follow their parent | Every document request resolves the owning record through that record's own visibility rule, so private-workspace files, other users' drafts and deleted records never leak through a document id (WO-2026-11 A-4) |
| Working Calendars | Date maths goes through `IWorkCalendarService` → `ResolvedWorkCalendar` (pure, cached) rather than ad-hoc weekend checks; one default calendar is guaranteed by a filtered unique index plus the startup seeder |
| Planned vs actual dates | `StartDate` / `DueDate` stay the planned dates (freeze, date requests, working-day rule, filters and `DashboardRules` depend on them); `ActualStartDate` / `ActualEndDate` are recorded facts outside all three date rules, maintained by one shared rule (`ActionItemActualDates`) on every status path |
| Standalone flag is derived | `ActionItem.IsStandalone` is set by the server from `ProjectId` (`ActionItemStandalone`), never from the client, so a client cannot detach an item from its project by accident (WO-2026-11 A-1b) |
| Action Updates keep the comments table | `ActionItemUpdate` maps to the existing `ActionItemComments` table (no rename, no data move inside it); draft privacy lives in the query filter, so no endpoint can leak a draft; a submitted update is immutable for every role (WO-2026-11 A-3) |
| Switchable startup migration | `Database:MigrateOnStartup` lets a developer run the API against a shared database with a migration in the working tree without applying it; seeders that need a missing table are skipped, not fatal (WO-2026-11 A-3) |
| Migrate before restarting (P-1) | `Project.InternalClassificationId` is a column on an existing, heavily used table. Keeping the API alive while it is pending would need a second EF model switched at runtime; instead the order is "migrate, then restart" — older code ignores the new nullable column, so there is no outage (WO-2026-11 P-1, decision 1) |
| Project roles widen the filters, never the workspace | WO-2026-11 P-2: a project role makes that project and everything under it visible through the same query filters as before (role ids as filter parameters — navigation from Workspace to Project inside the filters would be a cycle EF Core does not detect); the Workspace row is let through only for joins, and every read of a workspace's own data keeps the old rule (`[WorkspaceLevelAccess]`, `WhereWorkspaceLevelVisibleTo`), proved for every workspace route by a reflection test. Rights through a role are a ceiling (`IProjectAccessService`) on top of the permission policies; callers who see the workspace keep exactly the rights they had |
| Writes follow the link, reads follow the filters | WO-2026-11 P-2b: visibility is unchanged (query filters, `[WorkspaceLevelAccess]`); every write asks `IProjectAccessService` whether the caller's link (PM, workspace admin, Admin / PMO Head, creator, assignee) allows it, and the response flags come from batch versions of the same rule, so the UI never offers what the server refuses. One rule for all workspaces; project-only callers keep the P-2 ceiling; no switch |
| Widget data = today's code path | WO-2026-11 D-2: a widget's figures come from the method today's endpoint calls (an overload with a `DashboardNarrowing`, which the endpoint calls with none), so parity is by construction and tested per persona; a link is applied after today's scope and only narrows. New figures that have no endpoint follow the same scope (`InDashboardScope` + `NarrowedTo`) and their rules live in `DashboardRules.cs` as new classes. A drill-down takes its scope from the server, never from the query |
| Dashboards show, resolvers decide | WO-2026-11 D-1: a dashboard assignment, a widget audience or a workspace link decides what is *shown*; every number still comes from the existing resolvers and query filters. The scope is the caller's own access, narrowed by the links — never widened (an empty intersection is empty, not "all"); links are read without the Workspace filter and are never dropped by an administrator who cannot see them, and a clone copies them all |
| Sub-items are not action items | `ActionItemSubItem` lives in its own table with its own assignee table, so `DashboardRules`, `/my-stats`, `/my-actions`, reports and every assignee-based count stay as they were; a user assigned only to a sub-item gets a separate My Actions list (WO-2026-11 A-2) |
| One overdue rule | An action item is overdue only while open (To Do, In Progress, In Review, Overdue) and flagged Overdue or past its planned end by date — `ActionItemRules` in `Features/Dashboard/DashboardRules.cs`, reused (never copied) by `ActionItemResponseDto.IsOpen` / `IsOverdue`, the overdue job, `PATCH /{id}/status`, `/my-stats`, `DashboardService` (KPIs, workload, at-risk = open items) and the dashboards, so a red row, a count and a drill-down agree; the frontend reads `isOpen` / `isOverdue` instead of working them out (2026-12-06). The status distributions still count the stored status |

---

## Configuration (appsettings.json)

| Key | Description |
|-----|-------------|
| `ConnectionStrings:DefaultConnection` | SQL Server connection string (`ActionTrackerDb`) |
| `Jwt:Key` | HS256 symmetric signing key |
| `Jwt:Issuer` | JWT issuer |
| `Jwt:Audience` | JWT audience |
| `Jwt:ExpiryMinutes` | Access token expiry |
| `Jwt:RefreshTokenExpiryDays` | Refresh token expiry |
| `AzureAd:TenantId` | Microsoft Entra tenant ID |
| `AzureAd:ClientId` | Azure AD application client ID |
| `AzureAd:ClientSecret` | Azure AD client secret |
| `AzureAd:Instance` | Azure AD instance URL |
| `AllowedOrigins` | CORS allowed origins (development since 2026-12-28: `https://localhost:4200` — the web app serves HTTPS only; `http://localhost:4200` is no longer listed) |
| `App:FrontendBaseUrl` | Frontend base URL for deep links (e-mails, notifications, the add-in's `context`); default `https://localhost:4200` (`AppSettings`, since 2026-12-28), production sets its own |
| `Smtp:Host/Port/UseSsl/FromEmail/FromName/Username/Password` | SMTP email configuration |
| `FileStorage:Path/MaxFileSizeMB/AllowedExtensions` | File storage settings |
| `DataSync:EmployeeInfo:SourceConnectionString` | SQL connection string to the HR source (KU1ICDDWV008 / KU_BOT_PROD). Contains credentials — `appsettings.json` is git-ignored; never commit it |
| `DataSync:EmployeeInfo:SourceTable` / `TargetTable` | Schema-qualified table names (default `dbo.ku_employee_info` on both sides) |
| `DataSync:EmployeeInfo:MinRowRatio` | Safety guard: abort when source rows < ratio × target rows (default 0.9; 0 disables) |
| `DataSync:EmployeeInfo:CommandTimeoutSeconds` | Per-command timeout for the sync (default 120) |
| `Dashboards:StaffPerformance:ActualDatesReliableFrom` | WO-2026-11 D-5 (`StaffPerformanceOptions`). The first day whose actual end dates the staff widgets judge on time or late; earlier actual ends (the A-1 backfill took them from each Done item's last-edited day) count as completed only. Missing or empty = 2026-11-24 (the day A-1 was applied to production); to judge every actual end set an early date such as `2000-01-01`. The local `appsettings.json` sets 2026-11-24 |
| `Portfolio:StaleAfterDays` | WO-2026-12 F-2 (`PortfolioOptions`). A watched project (Active / On Hold) is stale when its last submitted status update — with none yet its `ActualStartDate`, else its `CreatedAt` — lies more than this many whole UTC days back. Missing or below 1 = 14 |
| `Portfolio:DecisionOldAfterDays` | WO-2026-12 F-3 (`PortfolioOptions`). A pending decision is old when it was raised more than this many whole UTC days ago (`DecisionRules.IsOld`). Missing or below 1 = 10 |
| `Portfolio:AmberFromWorkingDays` / `Portfolio:RedAboveWorkingDays` | WO-2026-12 F-6 (`PortfolioOptions`, AM-3). The system RAG thresholds: amber from 1 working day behind the baseline, red above 10. A workspace may set its own pair (Workspace Settings); a project always uses its own workspace's. A pair that breaks the rule (each 0–365, amber below red) falls back to 1 / 10 |
| `Portfolio:MilestoneLoadThreshold` | WO-2026-12 F-6 (`PortfolioOptions`). More than this many milestones due in one department in one month is a load peak (the roadmap widgets, W-5). Missing or below 1 = 8 |
| `Hangfire:SchemaName` | 2026-12-09 (`HangfireStorageSchema`). The SQL Server schema of the API's Hangfire storage; missing or blank = `HangFireKUmmand`. Letters, digits and underscores, starting with a letter or an underscore, at most 128 characters; `HangFire` (any case — the schema KU.AlumniAwards uses) is refused at start-up. Changing it moves the API to an empty storage: the next start registers the recurring jobs again from `DataSyncJobs`; anything queued or scheduled in the old storage stays there. The local `appsettings.json` sets `HangFireKUmmand` |
| `Database:MigrateOnStartup` | WO-2026-11 A-3. `true` (default when missing) applies pending EF migrations at startup; `false` applies nothing and logs a warning naming the pending migrations. The local (git-ignored) `appsettings.json` sets `false` |
| `SecretProtection:Key` | WO-2026-14 MM-1 (`ConfiguredKeySecretProtector`). 32 random bytes in Base64 (44 characters); protects the ConverterAPI key saved in `DocumentAiConfigs`. **The same value on every server that shares the database; never in the repository or a log.** Missing or not 256 bits: the API starts, the AI document parsing settings say why and cannot be switched on. As an environment variable `SecretProtection__Key`. See "Deployment notes — AI document parsing" |
| `SecretProtection:KeyVersion` | The version written into new values (`v<version>:…`); a whole number 1–999999, default 1 |
| `SecretProtection:PreviousKeys:<version>` | Older keys, used only to read values saved with them — kept while rotating |
| `Serilog` | Structured logging configuration (Console + File with daily rolling) |

---

## ActionsCenter clean-up before go-live (RESET-1, 2026-12-28)

ActionsCenter was emptied of every workspace, project and action item (with everything under them and their files, comments, e-mail links and notifications) on 2026-12-28 at 07:04:49 UTC, the owner's one-time hard delete before go-live; the dashboards' workspace links were removed and their office pins cleared. Users, roles, permissions, org units, calendars, strategy, dashboards, settings, e-mail logs, Hangfire, the chatbot views, the migration history, `ku_employee_info` and `CMT_ActionsInbox` were not changed. Scripts and results: `Docs/RESET-1` — a one-off, not a migration and never part of a deployment (a second run refuses). What follows for the API:

- The next codes are `ACT-001` (`ActionItemService` counts every `ActionItems` row), `PRJ-2026-001` and `MS-2026-001`.
- `EmailLogs.RelatedEntityId` of 519 of the 544 kept rows names a record that no longer exists.

---

## Deployment notes — workspace reads (WO-2026-16 SW-2b)

**Deploy the API and the web app together, from the same commit.** The previous web app asks the workspace routes for the calendar, the
assignees and the project managers of every project and item: against this API, project people and assignees who are not in the workspace
get "Resource not found." messages, no working-day hints and empty pickers. The new web app needs the three new routes. No migration, no setting.

## Deployment notes — AI document parsing (WO-2026-14)

MM-1 started these notes and MM-6 completed them: the protection key (MM-1), the import (MM-2), then switching it on in production (MM-6) — the order of the steps, the settings to enter, the outbound HTTPS rule to the ConverterAPI host, request-size limits for a 10 MB upload, the IIS application pool, and what users see while the feature is off. The drills behind them are in `Docs/WO-2026-14-Test-Record.md`.

### The protection key `SecretProtection:Key` (MM-1)

**Production needs the key before this code is deployed.** Without it the API starts, but the AI document parsing settings say the protection key is missing: no ConverterAPI key can be saved and the feature cannot be switched on.

- **One key for every server that uses the same database.** A saved ConverterAPI key can be read only with the key it was protected with. The row in ActionsCenter was saved on 2026-12-10 with the key made on the owner's PC (its User environment variable `SecretProtection__Key`), so production needs that same value. With another key the settings say "The saved API key cannot be read on this server: … Enter the API key again."
- 32 random bytes in Base64, 44 characters. Never in the repository, a ticket, a chat, an e-mail or a log. Keep one copy in the team's password vault; if every copy is lost, set a new key and enter the ConverterAPI key again.

**Make a key** (once, only where none exists yet) — PowerShell; it prints only the length:

```powershell
$b = [byte[]]::new(32); $r = [Security.Cryptography.RandomNumberGenerator]::Create(); $r.GetBytes($b); $r.Dispose()
[Environment]::SetEnvironmentVariable('SecretProtection__Key', [Convert]::ToBase64String($b), 'User'); [Array]::Clear($b, 0, 32)
([Environment]::GetEnvironmentVariable('SecretProtection__Key', 'User')).Length   # 44
```

**Put it on a server** without showing it:

1. **Windows clipboard history keeps copies.** Before copying, on the PC and on the server: Settings → System → Clipboard → turn **Clipboard history** off (Win + V otherwise keeps every copied text until it is cleared) and **Sync across devices** off (it sends copied text to the account's other devices). In a Remote Desktop session the clipboard is shared with the server, so the server's clipboard and its history get the key too.
2. On the PC that holds the key: `[Environment]::GetEnvironmentVariable('SecretProtection__Key', 'User') | Set-Clipboard`
3. On the server, paste it where the API reads it: the server's git-ignored `appsettings.json` (beside the connection string) as `"SecretProtection": { "Key": "<paste>" }`, or the application pool's environment variable `SecretProtection__Key`. The file stays readable only by the pool's identity and the administrators, as for the connection string.
4. Clear the clipboard on both machines: `cmd /c "type nul | clip"` — and, if clipboard history was on, Win + V → **Clear all**.
5. Restart the application pool. `GET /api/document-ai-config` (Admin) then lists no `SecretProtection` problem and no "cannot be read on this server" problem.

**Rotate** (a new key, e.g. after someone who had it leaves):

1. Make a new key (above, on one PC).
2. On every server at the same time: `SecretProtection:PreviousKeys:1` = the current key, `SecretProtection:Key` = the new key, `SecretProtection:KeyVersion` = `2`; restart.
3. Enter the ConverterAPI key again in the settings — it is saved as `v2:…`.
4. Remove `PreviousKeys:1` from every server and the old key from the vault.

### The import of minutes (MM-2)

Nothing new to set on the server: the extraction runs on the Hangfire server the Data Sync jobs use (schema `HangFireKUmmand`, queue "default", two workers), and the upload route accepts requests up to 11 MB (`ProjectMeetingsController.RequestLimitBytes`; IIS's default `maxAllowedContentLength` of 30 MB is above it). A step that waits for the service holds one of the two workers for at most the HTTP client's timeout. While the feature is switched off, uploads and retries answer 503 and reading the meetings works.

### Switching it on in production (MM-6)

**Order.** (1) `SecretProtection:Key` on every server (above). (2) Deploy, with the feature still off. (3) The outbound rule and the request limits below. (4) Enter the settings without switching on, then press **Test connection**. (5) Switch on. (6) One TEST import of a file that is not confidential, then remove it. (7) Tell users (`Docs/Meeting-Minutes-User-Guide.md`). Both migrations (`Add_DocumentAiConfig`, `Add_ProjectMeetings`) are already applied to ActionsCenter; MM-3 … MM-6 added none.

**The settings** — Admin Panel → **AI document parsing** (`DocumentAi.View` / `Edit`, by default the Admin role only):

| Field | What to enter |
|---|---|
| Address | The production ConverterAPI's address, `https://<host>/OConverter` — the service's base address; the application adds `/api/OBaseConverter/…` itself. **Not decided yet (WO-2026-14 Q1).** `https://devbot.ku.ac.ae/OConverter` is the development host. It must be `https` and must not redirect: redirects are not followed, so the address is the final one |
| API key | The key the ConverterAPI's administrator issues for KUmmand Center. It is typed once and never shown again ("A key is saved"). **Enter it again whenever the address changes** — today the saved key is kept and sent to the new address (test record, Finding 1) |
| Longest wait | 30 minutes (5–120). An import still reading after this fails with "Reading the document took too long. Press Retry." Revisit after the scanned sample (test record, Finding 9) |
| Imports per person an hour | 10 (1–100); removed meetings count |
| Switched on | Last, after Test connection answers that the key was accepted and PDF and Word are read |

**Test connection** makes two calls: GetServerTime (is the server reached) and GetCapabilities (is the key accepted, are PDF and Word read). It sends no document, so whether the service's job calls are set up shows only on the first import. A 503 on StartExtractData is handled by one direct ExtractData call. An unreachable or hanging service makes Test connection wait up to 100 s before it answers.

**Outbound HTTPS from the application server.** Only the API's server calls the ConverterAPI; the browser never does.

- **Firewall:** from every server that runs the API (the IIS server behind `https://apps.ku.ac.ae/actiontracker`) to the ConverterAPI host, TCP 443, outbound. Nothing inbound.
- **Proxy:** the client uses .NET's default proxy — the `HTTPS_PROXY` / `NO_PROXY` environment variables of the process when they are set, otherwise the system proxy settings. If the host is reached through a proxy, set the variables in the `<environmentVariables>` of the API's `web.config` (beside `ASPNETCORE_ENVIRONMENT`), then recycle the pool. The drill bench used exactly these variables.
- **Certificate:** the host's TLS certificate must be trusted by the server — a public certificate authority, or KU's internal one in the server's Local Computer → Trusted Root Certification Authorities. An untrusted certificate, a closed port or a wrong name all look the same in Test connection: "The document service could not be reached. Check its address, and that this server may connect to it."
- **Traffic per import:** one upload of the file (at most 10 MB), a GetJob every 10 s while it is read, one GetJobResult. The file is sent as `minutes.pdf` / `minutes.docx`, never under its own name.
- **Check:** `Test-NetConnection <host> -Port 443` on the server, then Test connection in the Admin Panel on the production site.

**Request size for a 10 MB upload** — the limits from the browser to the upload route, all above what the route needs:

| Limit | Value | Where |
|---|---|---|
| The upload route | 11 MB (11,534,336 bytes) for the whole request and for the multipart body | `[RequestSizeLimit]` and `[RequestFormLimits]` on `ProjectMeetingsController` (`RequestLimitBytes`). They replace ASP.NET's defaults for this route: `IISServerOptions.MaxRequestBodySize` / Kestrel's 30,000,000 bytes and the form's 128 MB |
| The file itself | 10 MB (10,485,760 bytes) | `ProjectMeetingRules` — "The file is larger than 10 MB." The dialog checks it before sending |
| IIS request filtering | `maxAllowedContentLength`, default 30,000,000 bytes | The API's `web.config` sets none, so the default applies unless the server or the site sets a lower one. Check with `%windir%\system32\inetsrv\appcmd.exe list config "<site>/<the API's application>" -section:system.webServer/security/requestFiltering` (no `maxAllowedContentLength` = 30,000,000). A lower value refuses the upload with IIS's 404.13 before the API sees it |
| Anything in front of IIS | — | A reverse proxy, load balancer or web application firewall must accept a request body of at least 11 MB (11,534,336 bytes) to `/actiontracker/api/projects/*/meetings` |

On the drill bench (Kestrel): a file of exactly 10 MB (10,506,023 bytes on the wire) was accepted and read; 10 MB + 1 byte was refused with the sentence above; 12 MB got ASP.NET's 400 "One or more validation errors occurred."; 27.8 MB had its connection cut. **On IIS: one 10 MB TEST upload after deployment**, step 6 above — it is the only check of IIS and anything in front of it.

**The IIS application pool.** The extraction runs on the Hangfire server inside the API's process, together with the Data Sync jobs (schema `HangFireKUmmand`, queue "default", two workers). Set the pool's **Start Mode AlwaysRunning** and **Idle Time-out 0**, and the application's **Preload Enabled** true. Otherwise IIS stops an idle pool, and running imports (and Data Sync) wait until the next request starts it again. A recycle or a restart in the middle of an import: between two polls, the import goes on once the process is back. While the file is being sent, the import fails after about 5 minutes (Hangfire's invisibility time) with "The import was interrupted while the file was being sent. Press Retry." — the file is never sent twice in one attempt. After more than the longest wait it fails at once with "Reading the document took too long. Press Retry." A step that waits for a hanging service holds one of the two workers for up to 100 s, so a Data Sync job can start up to 100 s late. The drill measured 14 s.

**While the feature is switched off** (the state after deployment, and whenever an administrator switches it off):

- The project page shows no **Import meeting minutes** button. The Meetings view is offered only on a project that already has meetings, or when an address names it. The rest of the application is unchanged.
- Meetings already imported stay readable, with their minutes file, and their proposals can still be reviewed and created: converting does not use the service.
- An upload or a Retry sent anyway is answered 503: "Reading meeting minutes is not available at the moment: AI document parsing is switched off or not set up. Ask an administrator." Nothing is stored and nothing is sent.
- An import that was being read when the feature was switched off fails at its next poll: "Reading meeting minutes was switched off before this document was read. Press Retry once it is available again." Retry is shown again once the feature is on. The service's job for that file is not cancelled (it has no cancel call).

**The Hangfire dashboard** (`/hangfire`, from the server itself only) lists each step as "Meeting minutes: <meeting id> (attempt n)" in `HangFireKUmmand`, beside the Data Sync jobs. The job carries the meeting id and the attempt number only; the file stays in the database.
