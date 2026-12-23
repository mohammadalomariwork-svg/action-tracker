# The demo database (DEMO-1)

A separate database, **KUmmandDemo** on LocalDB on this PC, filled with an invented office (the Office of Campus
Operations and four departments), 22 demo people, 24 projects, 371 actions, a strategic plan with KPIs and twelve
weeks of history, so every widget of the ten system dashboards shows figures. It is used only for demonstrations.

- **ActionsCenter is never touched.** The tool and the API's Demo environment refuse any database whose name does
  not start with `KUmmandDemo`, refuse the name ActionsCenter wherever it appears, and refuse any server but
  LocalDB. No connection to ActionsCenter is ever opened.
- **Nothing leaves the PC.** In the Demo environment no mail server can be configured: every e-mail is written to
  `EmailLogs` with the status "Not sent (demo)". Data Sync jobs (HR sync, snapshot job) and AI document parsing are
  switched off at every start; Hangfire keeps its jobs in the demo database.
- **Only demo people.** Every name starts with "DEMO —", every address ends in `@demo.invalid`. The API's start-up
  admin account is not created in the Demo environment.
- The settings file and the manifest live outside the repository, in `%USERPROFILE%\KUmmandDemo\`
  (`appsettings.Demo.json`, `demo-manifest.json`). The tool refuses to write either inside a git working tree.
  The manifest holds the people, ids and counts, never a password.

## Scripts

All in `backend/ActionTracker/ActionTracker.Tools.DemoData/`. Run them from PowerShell.

| Script | What it does |
|---|---|
| `Invoke-DemoData.ps1 create` | First time only: writes the settings file (when missing), creates KUmmandDemo, migrates it to the end and runs the normal seeders |
| `Invoke-DemoData.ps1 load` | Fills the database with the story (creates it first when missing). Refused when it already holds demo data |
| `Invoke-DemoData.ps1 load --replace` | Drops the database, creates it again and loads the story, aimed at today. **Use this to refresh the dates** |
| `Invoke-DemoData.ps1 check` | Signs in as the demo VP and the demo Admin and lists every widget and demo screen: OK, or EMPTY / NO DATA / FAILED with the reason |
| `Invoke-DemoData.ps1 drop` | Removes the database and the manifest (the settings file stays) |
| `Start-DemoApi.ps1` | The API in the Demo environment on **http://localhost:5390** |
| `Start-DemoWeb.ps1` | The web app on **http://localhost:4390**, with the orange DEMO banner and "DEMO" in the tab title |

The tools build into `%LOCALAPPDATA%\KUmmandDemo\`, so a Visual Studio run of the normal API is not disturbed. The
normal API (Visual Studio, port 7135) and the demo (5390 / 4390) can run side by side.

## Starting the demo

1. `Invoke-DemoData.ps1 load --replace` (about a minute). At the end it prints the sign-in of **DEMO — VP 1** and
   **DEMO — Admin 1** once. The passwords are stored nowhere. To choose them yourself, set
   `KUMMAND_DEMO_VP_PASSWORD` and `KUMMAND_DEMO_ADMIN_PASSWORD` before the load (at least 8 characters with an
   upper-case letter and a digit).
2. `Invoke-DemoData.ps1 check`: it should end with "All 64 widgets and screens show figures."
3. `Start-DemoApi.ps1` in one window, `Start-DemoWeb.ps1` in another.
4. Open http://localhost:4390 and sign in with the e-mail and password (Microsoft sign-in is not offered in the
   demo).

The other 20 accounts have passwords nobody knows. They are the people in the story.

## What to show

| Where | As | Notes |
|---|---|---|
| Overview, Action Items, Projects, Strategy, Staff performance | VP 1 | The VP has ManagementDashboard.View, so Staff performance shows |
| Portfolio overview, Office action tracker, Portfolio roadmap | VP 1 | Choose **Office of Campus Operations** in the Workspace list (a system dashboard cannot be pinned to an office) |
| Department view | VP 1 | The office, then a department tab (Facilities & Estates has the most) |
| Project view | VP 1 | The office, then a project. HVAC Modernisation Programme slipped this week (Red); the Contract Management System recovered part of its delay (Procurement's trend: Better) |
| Roadmap scenario | VP 1 | Scenario switch on the roadmap; nothing is saved |
| My Actions → From committees (3) | VP 1 | Create action or Dismiss |
| Created from e-mail | VP 1 | "Supplier portal: request for a demonstration to the finance team" and "Library refurbishment: noise complaints from the reading rooms" (Office action tracker, source E-mail). The other E-mail actions were typed in, so they have no e-mail line |
| Wi-Fi 7 Campus Upgrade → Meetings | VP 1 or Admin 1 | Meeting 5 is ready for review, meeting 4 is completed (3 actions created, 2 skipped) |
| Meeting review and convert | **Admin 1** | Review is a project manager's screen; the VP sees the meetings but not the review |
| From meeting | VP 1 | Meeting 4's three actions, for example "Order the remaining access points for the science buildings" |
| Admin Panel, Dashboards Management (builder) | **Admin 1** | |
| A notifying button | VP 1 | For example "Request status update" on a project: the project manager gets an in-app notification in the demo database, and the e-mail is written to `EmailLogs` as "Not sent (demo)" |

No meeting is read by AI: the two meetings were inserted directly, as if their minutes had been read.

## If the demonstration moves

Every date in the story is counted from the day of the load: due dates, overdue actions, this week's slip, the
twelve weeks of snapshots, the quarters of KPI actuals. Run `Invoke-DemoData.ps1 load --replace` on the day before
the demonstration (or that morning), then `check`. A load more than a few days old still works but drifts: actions
become overdue that were due "next week", and "this week" on the trend is no longer this week.

The passwords change with every load unless the two variables above are set.

## Removing it

`Invoke-DemoData.ps1 drop`. Nothing else holds demo data. To remove the settings too, delete
`%USERPROFILE%\KUmmandDemo\`.
