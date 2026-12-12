# KUmmand Center — Backlog of Work Packages

**Every open package of WO-2026-12, 13, 14 and 15 in one list: order, hours, dependencies, and what can run at the same time**

| Field | Value |
|---|---|
| Prepared | 9 December 2026 |
| Code baseline | commit `5b5d2ba` plus WO-2026-12 F-8 step 1 (built, awaiting the owner's commit; migration `Add_DashboardContextSettings` not yet applied) |
| Work orders | `WO-2026-12-Executive-Dashboard-Widgets.md` · `WO-2026-13-Outlook-Add-in.md` · `WO-2026-14-MoM-to-Actions.md` · `WO-2026-15-Committee-Inbox-Strategy-Dashboard-Enhancements.md` |
| Hours | Estimates, not measurements: working hours for one package run by Claude Code in the usual cycle (plan, owner answers, build with tests, report, owner check, commit, migration), from the pace of WO-2026-11 and WO-2026-12. WO-2026-12 and 13 give sizes only; here S = 4–6, M = 8–10, L = 12. Waiting for an owner decision or for another system is not included |

**Update this file when a package is committed** (status column) and when a package is added.

---

## 1. Summary

| Work order | Open packages | Hours |
|---|---|---|
| WO-2026-12 — Executive dashboards (F-8 step 2, W-1 … W-6) | 7 | 74 |
| WO-2026-12 — W-7 Roadmap scenario mode (optional) | 1 | 12 |
| WO-2026-13 — Outlook add-in (O-1 … O-6) | 6 | 56 |
| WO-2026-14 — Meeting minutes to actions (MM-1 … MM-6) | 6 | 54 |
| WO-2026-15 — Committee inbox, strategy links, dashboard and reporting enhancements | 9 | 78 |
| **Total** | **29** | **274** (262 without W-7) |

| How it is run | Elapsed working hours (without W-7) |
|---|---|
| One session, one package after another | about 262 |
| Two sessions at the same time (Lane A ‖ Lanes B then C) | about 152 |
| Three sessions at the same time (Lanes A ‖ B ‖ C) | about 110 |

The owner checks, commits and migrates every package, so the owner's time is the real limit: two sessions at once is the practical maximum unless someone else reviews a lane.

---

## 2. Lanes — what can run at the same time

A lane is a chain of packages that change the same files. **Packages in different lanes can run at the same time** (under the rules of Section 4, and except for the pairs in Section 5). Packages in the same lane run one after another, in the order shown.

| Lane | What it changes | Packages, in order | Hours |
|---|---|---|---|
| **A — Dashboards** | `DashboardRules.cs`, the dashboard services and providers, `features/dashboard`, the builder | F-8 step 2 → DB-1 → PC-1 → DB-2 → W-1 → W-2 → W-3 → W-4 → W-5 → W-6 → DB-3 → W-7 | 110 (+12) |
| **B — Workspaces, actions and projects** | Workspace Settings, project forms and page, My Actions, the action pages, new controllers and tables of their own | ST-1 → CM-1 → CM-2 → ST-2 → RV-1 → MM-1 → MM-2 → MM-3 → MM-4 → MM-5 → MM-6 | 96 |
| **C — Outlook add-in** | Its own controller, its own task-pane routes, the manifest | O-1 → O-2 → O-3 → O-4 → O-5 → O-6 | 56 |

Why this order:

- **F-8 step 2 first** in Lane A — it is the package in flight in the other session, and DB-1, DB-3 and every W package build on it.
- **PC-1 before W-1** — the portfolio widgets show completion; building them on its final meaning avoids redoing their figures and fixtures.
- **ST-1 first** in Lane B — DB-2 (Lane A) and RV-1 need its table, so it must be committed before Lane A reaches DB-2 (it is: ST-1 ends at about hour 10, DB-2 starts at about hour 26).
- **ST-2 after CM-2** — ST-2 and PC-1 both change the project page; this order keeps them apart in time.
- **DB-3 at the end of Lane A** — it changes the dashboard page every W package is tested on. It can be moved earlier into a second worktree beside W-2 … W-5 (it touches the page body, not the widgets) if drag and drop is wanted sooner.
- Lane C can be swapped with the MM chain of Lane B if the Outlook add-in is wanted before the minutes import; neither depends on the other.

---

## 3. The backlog

Status at 9 December 2026. "Runs alongside" names the lanes whose packages may be in progress at the same time.

| # | ID | Package | WO | Lane | Hours | Migration | Depends on | Runs alongside | Status |
|---|---|---|---|---|---|---|---|---|---|
| – | F-8 step 1 | Dashboard context — backend | 12 | A | – | `Add_DashboardContextSettings` (pending) | – | – | Built — awaiting commit and migration |
| 1 | F-8 step 2 | Dashboard context — frontend: filter bar, parameters, breadcrumb, drill targets, print, builder settings | 12 | A | 10 | No | F-8 step 1 committed and migrated | B, C | **Next in the other session** |
| 2 | DB-1 | Workspace filter on every dashboard | 15 | A | 6 | No | F-8 step 2 | B, C | Done 2026-12-09 — committed `8b29c39` (`2026-12-09-1600-DB-1-01`), accepted (no migration) |
| 3 | PC-1 | Project completion by working days | 15 | A | 10 | No | – (before W-1) | B, C — not ST-2, not MM-4 | Done 2026-12-09 — committed (`2026-12-09-1741-PC-1-01`), accepted; step 2 "Actions done" aligned on the project page committed (`2026-12-09-1821-PC-1-02`); no migration |
| 4 | DB-2 | Strategy widgets follow the dashboard's workspaces | 15 | A | 8 | No | ST-1, DB-1 | B, C | Done 2026-12-10 — committed (`2026-12-10-1558-DB-2-01`); no migration; replaces WO-2026-11 D-2's decision 3a; live check on ActionsCenter: 837 answers over the 10 production role combinations, 814 byte-identical, 23 differing only in the intended fields, figure = drill-down in 6,965 comparisons, TEST records removed in the same run; 26 of 27 rule-removal mutations caught, the other equivalent |
| 5 | W-1 | Portfolio overview widgets (6) | 12 | A | 12 | None expected | F-6, F-8, PC-1 (trend: F-7) | B, C | Done 2026-12-09 — committed (`2026-12-09-2057-W-1-01`); on `exec-overview` since W-6; no migration |
| 6 | W-2 | Department view widgets (3) | 12 | A | 8 | None expected | W-1 | B, C | Done 2026-12-10 — committed (`2026-12-10-0033-W-2-01`); on `exec-department` since W-6; no migration |
| 7 | W-3 | Project drill-down widgets (7) | 12 | A | 12 | None expected | F-7, F-8 | B, C | Done 2026-12-10 — committed (`2026-12-10-0014-W-3-01`); on `exec-project` since W-6; no migration |
| 8 | W-4 | Office action tracker widgets (5) | 12 | A | 12 | None expected | F-5, F-8 | B, C | Done 2026-12-10 — committed (`2026-12-10-0929-W-4-01`); on `exec-actions` since W-6; no migration; 84 of 84 rule-removal mutations caught |
| 9 | W-5 | Roadmap widgets (3) | 12 | A | 12 | None expected | F-4, F-8 | B, C | Done 2026-12-10 — committed (`2026-12-10-0919-W-5-01`); on `exec-roadmap` since W-6; no migration |
| 10 | W-6 | Five system dashboards (the office dashboard set removed by AM-5) | 12 | A | 8 | Seeder rows | W-1 to W-5 | B, C | Done 2026-12-10 — committed (`2026-12-10-1156-W-6-01`); assigned to the VP role, every existing user's tabs unchanged; rows in ActionsCenter since 06:49:41 UTC (5 / 25 / 5); `Docs/Executive-Dashboards-Setup-Guide.md`; `.dash-table-wrap` fix (375 px); no migration |
| 11 | DB-3 | Drag and drop: each user's widget order; draggable lists | 15 | A | 12 | `Add_DashboardUserLayouts` | F-8 step 2 | B, C | Done 2026-12-10 — committed (`2026-12-10-2132-DB-3-01`); migration applied to ActionsCenter 2026-12-10 15:36 UTC (19:36 UTC+4); Q8 = the work order's default (each user's own order, Reset, standard dashboards too) |
| 12 | W-7 | Roadmap scenario mode (optional) | 12 | A | 12 | None | W-5 | B, C | Done 2026-12-11 — committed (`2026-12-11-0031-W-7-01`); no migration; nothing saved — the scenario is answered `no-store` and reaches no table |
| 13 | ST-1 | Several strategic plans per workspace; archived rule — backend | 15 | B | 10 | `Add_WorkspaceStrategicPlans` (applied 2026-12-10) | – | A, C | Done 2026-12-10 — committed (`2026-12-10-1208-ST-1-01`); migration applied to ActionsCenter 08:23 UTC (12:23 UTC+4), the 2 existing links copied, live check 25 of 25, docs `2026-12-10-1229-ST-1-02`; `PUT …/strategy` and `strategicPlanId` kept until ST-2; 31 of 31 rule-removal mutations caught |
| 14 | CM-1 | Committee inbox — backend | 15 | B | 10 | None (their table, excluded from migrations) | Q1 of WO-2026-15 (the table's columns) | A — not O-1 | Built 2026-12-10 — committed as `2026-12-10-1616-CM-1-01`; reads the committees system's `CMT_ActionsInbox` and writes only `IsRead` / `ReadDate` / `Notes` (no migration); places from O-1's `ICreateTargetsService` (opt-in filter, the add-in's answers byte for byte unchanged); live check with two TEST rows on ActionsCenter, both deleted in the same run; 56 of 56 rule-removal mutations caught (3 of them only by the LocalDB scratch run) |
| 15 | CM-2 | Committee inbox in My Actions | 15 | B | 8 | No | CM-1 | A, C | Built 2026-12-10 — committed as `2026-12-10-2125-CM-2-01`; frontend only, no migration; one extra request (the count) for a user with an empty inbox, places only from the inbox's target routes, "From committee" on the action page; 73 of 73 rule-removal mutations caught (one after a spec was sharpened); browser pass 92 / 92 on a mocked API; no live run and nothing written to `CMT_ActionsInbox` (the committees owner's agreement on the notes lines is still open) |
| 16 | ST-2 | Several strategic plans per workspace — frontend | 15 | B | 8 | No | ST-1 | A (not PC-1), C | Done 2026-12-10 — committed (`2026-12-10-1549-ST-2-01`), ahead of CM-1 at the owner's request; frontend only, no migration; nothing calls `PUT …/strategy` or reads `strategicPlanId` / `strategicPlanName` any more — what the API can drop is a housekeeping item (status.md section 21); 137 of 137 ST-2 specs, browser pass 124 of 124, mutations 62 of 63 killed, the other equivalent (`pd-type-change-keeps`: a type change into Strategic comes only from Operational, whose objective is already empty) |
| 17 | RV-1 | Reporting views for the chatbot | 15 | B | 6 | Views only (`Add_ChatbotViews`, applied 2026-12-10) | ST-1 | A, C | Done 2026-12-10 — committed (`2026-12-10-1530-RV-1-01`); migration applied to ActionsCenter 11:47 UTC (15:47 UTC+4), docs `2026-12-10-1548-RV-1-02`; go-live waits for the DBA's read-only login; 27 of 27 rule-removal mutations caught |
| 18 | MM-1 | ConverterAPI connection: settings, encrypted key, client | 14 | B | 6 | `Add_DocumentAiConfig` | – | A, C | Done 2026-12-10 — committed (`2026-12-10-1637-MM-1-01`); migration applied to ActionsCenter 12:10 UTC (16:10 UTC+4); devbot answered GetServerTime and GetCapabilities, the feature stays switched off; production needs `SecretProtection:Key` before deployment; 32 of 32 rule-removal mutations caught |
| 19 | MM-2 | Meeting record and the import pipeline | 14 | B | 12 | `Add_ProjectMeetings` | MM-1; the sample file in the reference folder | A, C | Done 2026-12-10 — committed (`2026-12-10-2213-MM-2-01`); migration applied to ActionsCenter 2026-12-10 17:58 UTC (21:58 UTC+4); automated tests with a fake ConverterAPI client; one live import of a synthetic minutes file on 2026-12-10 (devbot's job calls set up), the feature switched off again; 47 of 51 rule-removal mutations caught |
| 20 | MM-3 | Review and convert API | 14 | B | 8 | No | MM-2 | A, C | Done 2026-12-11 — committed (`2026-12-11-1227-MM-3-01`); backend only, no migration; live check on ActionsCenter with TEST records (cleaned up); the feature stays off |
| 21 | MM-4 | Frontend: settings page; Meetings section and upload | 14 | B | 8 | No | MM-1, MM-2 | A (not PC-1), C | Done 2026-12-11 — committed (`2026-12-11-1147-MM-4-01`); frontend only, no migration; browser pass on a mocked API 110 / 110; 93 rule-removal mutations: 90 killed, 3 equivalent; no live upload, the feature stays off; `2026-12-11-1208-MM-4-02`: the second sentence before an upload ("Do not upload minutes that are marked confidential.") |
| 22 | MM-5 | Frontend: review and convert; "from meeting" on the action item | 14 | B | 12 | No | MM-3, MM-4 | A, C — not O-5 | Done 2026-12-12 — committed (`2026-12-12-0003-MM-5-01`); review is its own route (`/projects/:projectId/meetings/:meetingId`), "From meeting" on the action item page, `meetingCount` on `GET /api/projects/{id}` (backend); no migration; browser pass on a mocked API 111 / 111; no live run, the feature stays off |
| 23 | MM-6 | Hardening, test record with real minutes, deployment notes | 14 | B | 8 | No | MM-5; Q1 and Q16 of WO-2026-14 | A, C | Built 2026-12-12 — committed as `2026-12-12-1609-MM-6-01`; documentation only: failure drills on a LocalDB bench with a stand-in ConverterAPI (each ends in a state the user can act on), deployment notes, user guide, `Docs/WO-2026-14-Test-Record.md`; **not complete: the three sample tests wait on the owner's samples (Q16), three live drills on the owner's yes per file, the production address (Q1)**; 14 findings for the owner, W-7's leave guard reported |
| 24 | O-1 | Outlook: permission, e-mail link, context and targets | 13 | C | 8 | `Add_EmailLinks` (applied 2026-12-09) | – (F-5 built) | A — not CM-1 | Done 2026-12-09 — committed `6a990b2` (`2026-12-09-1550-O-1-01`), accepted (targets service `Features/CreateTargets` shared with CM-1) |
| 25 | O-2 | Outlook: convert an e-mail into an action item or a project | 13 | C | 8 | `Add_EmailLinkBodyText` (AM-3) | O-1 | A, B | Done 2026-12-09 — migration applied to ActionsCenter 13:35 UTC (17:35 UTC+4); committed as `2026-12-09-1737-O-2-01` |
| 26 | O-3 | Outlook: task-pane shell, manifest, sign-in | 13 | C | 12 | No | O-1 | A, B | Built 2026-12-09, waiting on IT (four SPA redirect addresses, `Docs/Outlook-Addin-Deployment.md`) — committed as `2026-12-09-1917-O-3-01`; initial bundle +2.3 kB transfer (MSAL's NAA modules in the start-up chunk) accepted by the owner 2026-12-09 |
| 27 | O-4 | Outlook: pane home and reading the e-mail | 13 | C | 8 | No | O-3 | A, B | Built 2026-12-09 — committed as `2026-12-09-2051-O-4-01`; both manifests valid in Microsoft's validator; owner point: the message id in the links address reaches the IIS log (O-6) |
| 28 | O-5 | Outlook: convert forms | 13 | C | 12 | No | O-2, O-4 | A, B — not MM-5, not CM-2 | Built 2026-12-09 — committed as `2026-12-09-2357-O-5-01`; 27 of 27 rule-removal mutations caught; owner points: the sponsor search needs Projects.Edit (as on the web form), the shared dialog's Discard button 3.76:1 in dark, the message id still in the links address (O-6) |
| 29 | O-6 | Outlook: hardening, test record, deployment pack | 13 | C | 8 | No | O-5 | A, B | Built 2026-12-10 — committed as `2026-12-10-0745-O-6-01`; 29 of 29 rule-removal mutations caught; links by POST, rate limit, log line, the web app's e-mail line (`<app-email-origin>` — MM-5 / CM-2 follow its pattern), `--err-fill`; live 69 / 69 on ActionsCenter; **the real-Outlook cases of `Docs/Outlook-Addin-Test-Record.md` wait on IT's redirect addresses**; owner points: the assignees addresses still in a query string, shared mailboxes not offered (manifest). **O-6-02** built 2026-12-10 — committed as `2026-12-10-1102-O-6-02`: the assignee lookup by POST (addresses in the body, GET 405), the user guide's line on shared and delegated mailboxes, two housekeeping items listed; open: the real-Outlook cases (IT's redirect addresses), shared mailboxes not offered. **O-6-03** built 2026-12-10 — committed as `2026-12-10-1230-O-6-03`: the five add-in icons are the KUmmand Center logo's symbol (background cut out of the 156 × 128 px logo PNG; 16 and 32 px simplified), manifest version `1.0.1.0`; open: the icons from the vector logo, a hand-drawn 16 px icon (status.md section 21) |

---

## 4. Rules for running two sessions at the same time

Until now every package ran in one working folder, one at a time. Two at once only works under these rules — give them to each session with its package.

1. **Start from a commit.** A second session cannot start while the first has uncommitted work that it would also need. Today that means: commit F-8 step 1 first.
2. **One folder per session.** Each lane works in its own git worktree on its own branch (for example `lane-a`, `lane-b`), created from the latest commit of the main branch. A session never edits another lane's folder.
3. **One migration in flight.** EF Core keeps one model snapshot, so two uncommitted migrations collide. A package with a migration (see the Migration column) asks the owner before creating it; the other lanes hold their migrations until it is merged and applied. Order of application = order of merge.
4. **Merge before the report.** Before its final report a session rebases on the main branch, re-runs the builds and tests, and resolves the shared files — `CLAUDE.md`, `status.md`, `BACKEND_OVERVIEW.md`, `FRONTEND_OVERVIEW.md`, `AppDbContextModelSnapshot.cs`, the permission seeders, `app.routes.ts`. Its documentation entries are added, never rewritten over another lane's.
5. **Separate ports.** The API runs on 7135 / 5134 and the web app on 4200 for one lane; the second lane uses its own ports and says which. Neither stops the other's processes.
6. **One database.** Both lanes work on `ActionsCenter` (WO-2026-12 AM-7). Test records carry the lane in their name ("TEST A — …", "TEST B — …") and each session cleans up only its own. A lane never starts its API against the database while another lane's migration is pending for code it does not have — the package texts say what fails.
7. **Stay in the lane.** If a package finds it must change a file that belongs to another lane (Section 2), it stops and asks.

---

## 5. Pairs that must not run at the same time, although they are in different lanes

| Pair | Why | What to do |
|---|---|---|
| CM-1 ↔ O-1 | Both need the list of places where a user may create an action item ("targets") | Whichever starts first builds it as a shared service; the other reuses it. In the order above CM-1 is first |
| PC-1 ↔ ST-2, PC-1 ↔ MM-4 | All three change the project page | The lane order keeps them apart; if the order changes, keep it so |
| MM-5 ↔ O-5, CM-2 ↔ O-5 | Each adds a line about the item's origin to the action item page | Finish one before starting the other; the second follows the first one's pattern |
| Any two packages with a migration | One model snapshot | Rule 3 of Section 4 |
| Any Lane A package ↔ F-8 step 2 | The same dashboard page and services | Lane A is strictly one at a time until F-8 step 2 is committed |

---

## 6. What must come from the owner or from outside, and by when

| Needed | For | Before |
|---|---|---|
| Commit F-8 step 1 and apply `Add_DashboardContextSettings` | Everything in Lane A; any second session | Now |
| The definition of `CMT_ActionsInbox` — or confirmation that Claude Code may read it read-only — and which column names the person | CM-1 | CM-1's plan |
| Agreement with the committees system's owner on the notes formats (converted, dismissed) | CM-1, CM-2 | CM-2 goes live |
| Decision on whose order drag and drop changes (WO-2026-15 Q8) | DB-3 | DB-3's plan |
| Decision on showing completion and "Actions done" together (Q15) | PC-1 | PC-1's plan |
| Decision on private workspaces in the chatbot views (Q17); the DBA to create the read-only login | RV-1 | RV-1's plan; go-live |
| The sample file copied into `Docs/WO-2026-14-MoM-to-Actions/reference/` | MM-2 | MM-2 |
| The production address of the ConverterAPI; three sample minutes | MM-6 | MM-6 |
| Outlook: the items of WO-2026-13 Section 3 and AM-1 (redirect URIs on the app registration) | O-3 | O-3's sideload test |
