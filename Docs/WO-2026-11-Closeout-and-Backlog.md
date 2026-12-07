# WO-2026-11 — Close-out and Backlog

**KUmmand Center enhancements: Dashboards · Calendars · Action Items · Projects**

| Field | Value |
|---|---|
| Work order | `Docs/WO-2026-11-Kummand-Center-Enhancements.md` (with amendments AM-1 to AM-6) |
| Period | 19 November – 7 December 2026 |
| Status | All 18 work packages built. D-5 step 2 awaiting owner check and commit at the time of writing |
| Prepared | 7 December 2026 |

---

## 1. What was delivered

| Area | Packages | What users have now |
|---|---|---|
| Calendars | C-1, C-2, C-3 | Admin-managed working calendars (days, hours, holidays); a calendar per workspace; planned dates must fall on working days |
| Action items | A-1 to A-5, A-1b | Planned and actual dates; sub-items with assignees; Action Updates with draft / submitted; attachments on items, sub-items and updates; tags; edit and create permissions enforced |
| Projects | P-1, P-2, P-2b, P-4, P-4b, P-3, P-5 | Internal classification per workspace; project people (additional PMs, sponsors, viewers, team); ownership rule for every write; no phase requirement; General milestone; active projects editable; baseline with schedule-change history; Gantt as default view with drag-and-drop and draggable bars; Risks tab |
| Dashboards | D-1 to D-5 | Dashboards as assignable records (role, user, group, everyone, workspaces); 38 widgets; the four standard dashboards plus Staff performance as system dashboards; Dashboards Management in the Admin Panel with preview; multi-level drill-down |

Packages added during the work, outside the original 18: **A-1b** (isStandalone bug, edit/create permissions), **P-2b** (ownership rule in every workspace), **P-4b** (planned dates on active projects, AM-6), and several fix steps (error messages shown once, status badges reading the API's values, overdue rule, print and preview escaping).

### Database migrations applied to `PRDSQL16BADBE / ActionsCenter`

`Add_WorkCalendars` · `Add_ActionItem_ActualDates` · `Add_ActionItemSubItems` · `Add_ActionItemUpdates` · `Add_ActionItemTags` · `Add_WorkspaceProjectClassifications` · `Add_ProjectMembers` · `Add_Milestone_General_OptionalPhase` · `Add_ScheduleBaseline` · `Add_Dashboards`

All were additive. Each was applied with a before/after comparison of the existing data. Only the current build may run against this database: an older build fails once a milestone without a phase exists.

### Decisions that changed the original scope

| Decision | Effect |
|---|---|
| AM-1 | A project can be submitted with any number of milestones; phases are optional |
| AM-2 | Items added directly to a project go into its General milestone |
| AM-3 | Milestones and action items can be added and changed on Active and On Hold projects |
| AM-4 | Gantt bars can be moved and resized |
| AM-6 | Managers change planned dates on active projects directly; approved dates are kept as the baseline |
| P-2b | A person's link to a record decides what they may change, in every workspace |

---

## 2. Actions for the owner (no code needed)

| # | Action | Why |
|---|---|---|
| 1 | **Fix production e-mail.** Check Admin Panel → Mail Server Configuration and the e-mail log | Every e-mail logged in the 180 days before 24 November failed, so no assignment, approval or schedule-change e-mail is reaching anyone. In-app notifications work |
| 2 | **Decide who sees staff performance**, then grant `ManagementDashboard.View` in Roles Management | No role holds it. It opens the Staff performance dashboard and the Team Actions page. 41 of 44 open items are past their planned end, so brief managers before they look |
| 3 | **Give the four FM project leads the Project Manager role** and add them to FM Workspace's Project Managers list (alya.alshamsi, amir.alhammadi, saleh.alblooshi, salem.alefari) | They lead 16 Draft projects they can neither edit nor submit |
| 4 | **Review FM's approver chain.** saleh.alblooshi is approver 2 and also leads three FM strategic projects | He would be asked to approve his own projects |
| 5 | **Review role permissions** in production: Team Member holds ActionItems Delete and Approve (1,682 users); Workspace Admin holds Roles Create / Edit / Delete / Assign; nobody holds `Reports.Export` | Wider or narrower than probably intended |
| 6 | **Delete the trial dashboard "test"** in Dashboards Management if it is no longer needed | It was created while trying the builder |
| 7 | **If a deployed copy of the application exists**, upgrade it to the current build and re-run `A3-copy-action-item-comments.sql` (preview first) | An older build cannot run against this database, and comments written by older code are not yet shown as Action Updates |
| 8 | **Point development at a non-production database** | The development machine works directly on `ActionsCenter`. `Database:MigrateOnStartup` is off locally, which prevents accidental migrations, but every test save is a production write |
| 9 | **Review overdue planned dates** with workspace admins | Most "overdue" items look like dates nobody updated. Managers can now change planned dates on active projects, with history |

---

## 3. Backlog for a housekeeping package

### Security and correctness
- HTML-encode the remaining e-mail placeholders: action-item, workflow-request, escalation, workspace, KPI, objective and strategic-plan e-mails.
- Self-approval: on standalone items the requester can approve their own date or status request (7 cases in production). Project items are already fixed.
- The `Risks.*` permissions are checked nowhere; risk endpoints use the project permissions. Decide whether risks should be governed separately.
- Risks stay editable on Completed and Cancelled projects, unlike milestones and items.
- Remove the stale comment in `DefaultRolePermissionsSeeder` about a Strategy Editor cleanup that no code performs.

### Verification gap
- Every browser check in this work order ran against a mocked API. The mocks now match the real response shapes and a drift check guards them, but no automated test drives the real screens against the real API. Add a small end-to-end smoke test against a non-production database.
- The production `ng build` cannot run on the development machine (font download blocked by the proxy). Either turn off font inlining or build in an environment that can reach it.

### Accessibility and display
- Accessibility pass for the remaining contrast failures listed in `status.md` section 21 (drawer secondary text, late dates in dark, count pill, the shared confirm dialog's Delete button in dark, `/management` table headers).
- Dark-theme printing: headings print in light colours on white paper across the application.

### Features noted but not built
- Audit trail / activity log. A direct status change on a project item leaves no record of who did it.
- Re-baselining a project.
- Scheduled reminders, advanced search (already listed before this work order).
- Posting comments on a project, milestone or risk is limited to managers; team members and sponsors can read only. Revisit if users ask.
- Dashboard "health" is calculated from planned dates; the "Projects behind baseline" widget shows slippage. Consider adding it to the standard Projects dashboard by cloning.
- Azure AD group sync for dashboard groups.

### Repository housekeeping
- The stale frontend spec `App should render title`, failing since February.
- Two untracked files named `nul` (repo root and frontend folder).
- `npm install` needs `--legacy-peer-deps` because `@ng-select/ng-select` 21.8 expects Angular 21.

---

## 4. How this work order was run

Each package went through the same cycle: a plan with findings from the code and read-only production data; owner decisions; build with tests; a report against acceptance criteria; owner check; commit; migration with a before/after comparison; restart. From P-2 onward every rule was also proven by removing it and confirming a test failed. That cycle is worth keeping for future work orders.
