# Executive dashboards — setup guide

*For KUmmand Center administrators. Work order WO-2026-12, package W-6. Last updated: 10 December 2026.*

The executive dashboards are five system dashboards for the people who lead an office: a vice president and the office's staff. They show the office's projects by department, one department, one project, the action items the office created, and the office's roadmap. The five dashboards are linked to each other, so a viewer can go from the overview down to a department, then to a project, and back.

This guide covers what an administrator sets up so that the figures are complete.

## 1. The five dashboards

| Tab | System key | What it shows | Needs | Filter bar | Paper |
|---|---|---|---|---|---|
| **Portfolio overview** | `exec-overview` | Figures, department health, projects needing attention, office actions by department, project types, gates ahead | — | departments, type, RAG, period | A4 landscape |
| **Department view** | `exec-department` | One department: figures, its projects, baseline against forecast, its most urgent office actions | a department | departments, type, RAG, period | A4 landscape |
| **Project view** | `exec-project` | One project: header, figures, milestones, progress history, decisions, risks and issues, latest status | a project | — | A4 landscape |
| **Office action tracker** | `exec-actions` | The office's action items: figures against their targets, the tracker, owners, sources, closures per week | — | departments | A4 landscape |
| **Portfolio roadmap** | `exec-roadmap` | The office's projects on a timeline with gates, dependencies and planning periods, the milestone load by month, the watch-list | — | departments, RAG | A3 landscape |

**Who sees them.** The five are assigned to the **VP** role. Anyone who holds that role gets the five tabs after their usual ones, in the order above. Nobody else's tabs changed when they were added.

**What is in the database.** The API's startup seeder inserts what is missing and never changes an existing dashboard. In ActionsCenter the five were inserted on **10 December 2026 at 06:49:41 UTC**. That came to 5 `Dashboards`, 25 `DashboardWidgets` and 5 `DashboardAssignments` (role VP), with no widget audiences and no workspace links. On another database, the first start with this version inserts the same rows. A dashboard or an assignment that an administrator later removes is never added back.

## 2. Before you start: what a dashboard does not do

**A dashboard never grants access to data.** Each viewer sees only the projects and action items they already have access to: as an admin or member of the workspace, or through a role on the project (lead or additional PM, sponsor, viewer, team member). Every figure, list and drill-down counts only those. If someone lacks access to a project, it is left out of every number. Private workspaces stay private.

The **VP role** also grants no data. It has eleven read and create grants: View on Dashboard, Workspaces, Projects, Milestones, ActionItems, StrategicObjectives, KPIs, StrategicPlans and KpiActuals, plus `ActionItems.Create` and `OutlookAddin.Use`.

## 3. Set up an office, step by step

### Step 1 — Give the VP role

**Admin Panel → Roles Management → VP → Add Users.** The five tabs appear at the person's next page load. Most VPs also hold other roles, and their permissions are merged as usual.

### Step 2 — Make sure the office has a workspace with the office's org unit

The dashboards work on an **office workspace**. This is a workspace whose **Organization Unit** is the office's unit, set in the workspace form (Workspaces → Edit). The VP must be an **admin or member** of it: Workspace Settings → **Workspace Members**.

- The office workspace is the workspace the viewer picks in the dashboard's workspace filter. If they have only one, it is chosen for them. If they have several and none is chosen, the dashboard shows **"Choose a workspace"** with buttons for each, instead of figures.
- A workspace with no org unit still works, but only its own projects are shown, ungrouped, with the note **"This workspace has no org unit yet."**

### Step 3 — Departments are the child units of the office's unit

**Admin Panel → Organization Chart.** The office's **departments** are the org units directly under the office workspace's unit. They become the tabs of the filter bar ("All departments", then each department by name). A last tab, **Other**, named after the office workspace, holds the projects that belong to no department.

Which projects belong to the office:

- the projects of the office workspace;
- the projects of its **sub-workspaces**: any workspace whose org unit lies under the office's unit. There is no parent field to set; a workspace's org unit decides it;
- every project whose **Owning org unit** lies under the office's unit, whatever its workspace.

A project's department is its **Owning org unit** when that lies under the office's unit. Otherwise it is its workspace's org unit. A project placed directly on the office's unit, or outside every department, goes to **Other**.

A department tab appears only when it holds at least one project the viewer can see.

### Step 4 — Give the VP access to the departments' workspaces

**This step is the one most often missed.** If a VP is a member of the office workspace only, they see the departments' figures as empty. Add the VP as a **member of each sub-workspace**: Workspace Settings → **Workspace Members** in each department's workspace. A role on a project (sponsor, viewer) also works, project by project.

This is the rule the owner chose (WO-2026-12 AM-1, option a). No code reads the office's workspaces on the VP's behalf.

### Step 5 — Office staff (optional)

**Office actions** are the action items the office created. The rules:

- **Who counts as the office:** the item's creator holds the VP role **now** and is an admin or member of the office workspace.
- **Office staff:** people listed under Workspace Settings → **Office staff** count as well, while they are an admin or member of it.
- **Which items:** the item must lie in the office's projects or be a standalone item of the office workspace or one of its sub-workspaces.

Add office staff when assistants create items on the VP's behalf. Someone who leaves the VP role, or is removed from the list or the workspace, stops counting, and so do their past items. The dashboards say so in their notes.

### Step 6 — Owning org unit on projects

On the project forms, **Owning org unit** places a project in a department regardless of its workspace. Set it on projects that live in a shared workspace but belong to one department.

### Step 7 — Department heads

The department health table shows each department's **head** when its org unit has one. **There is no screen to set a head yet.** An administrator with `OrgChart.AssignHead` (Admin, PMO Head) sets it through the API: `PUT /api/orgunits/{id}/head` with `{ "userId": "…" }`, for example in Swagger. Without a head, the column is empty.

### Step 8 — Project health thresholds

Workspace Settings → **Project health thresholds**. These set how many working days late a project may be before it is Amber, and above how many it is Red. The system defaults are **1** and **10** working days. A workspace may set its own pair. The RAG of a project uses its own workspace's pair.

### Step 9 — What feeds the figures

The figures are only as good as the project records behind them:

| Figure | Comes from |
|---|---|
| RAG, variance, behind schedule | The project's **baseline**, taken when the project is approved (operational: submitted), and its planned dates. A project without a baseline is judged on health alone |
| Gates and key milestones | The **Gate** and **Key milestone** switches on each milestone |
| Latest status, stale projects | **Status updates** on the project page |
| Decisions pending | **Decisions** on the project page |
| Dependencies on the roadmap, the watch-list's dependency findings | **Dependencies** on the project page (milestone to milestone) |
| Shaded periods on the roadmap | **Admin Panel → Calendars → Planning periods** (Freeze periods) |
| Risks and issues | The project's risk register, with each row's **Kind** |
| Actions done | The project's action items: Done against all |

### Step 10 — History and trend (the snapshot job stays off)

The **Progress history** in the Project view and the **trend** in department health read weekly snapshots. These are recorded by the Data Sync job **portfolio-snapshot**, which is installed **disabled**. Until it runs, the history shows only the current week ("History starts …") and the trend shows none. **Enable it only on the owner's decision:** Admin Panel → Data Sync.

## 4. How the dashboards work for a viewer

- **Filter bar.** Workspace (the office), department tabs, project type, RAG, period ("This quarter" unless chosen otherwise), "Data as of" and **Refresh**. Each dashboard shows only the controls in the table in section 1.
- **Pickers.** The Department view needs a department and the Project view needs a project. Opened without one, they show a picker instead of figures. A department or project the viewer cannot see is answered with one sentence, never with its name.
- **Drill-down.** In the overview, a **department** opens the Department view of that department. A **project** opens the Project view of that project. **Open tracker** opens the Office action tracker and **Open roadmap** the Portfolio roadmap. The chosen workspace, period, department and project travel with each step.
- **Breadcrumb.** Home → Dashboard → the dashboard the walk started from → the department → the project. Each step leads back.
- **Lists.** Every number opens the list of records behind it, and that list always matches the number.
- **The address is the state.** A link copied from the address bar opens the same office, department, project and period, for anyone allowed to see them.
- **Print.** The Print button, Ctrl + P (⌘ + P) or the browser's menu prints in light colours on the dashboard's paper (A3 landscape for the roadmap, A4 landscape for the rest).

## 5. Variants: one office, other people

The five system dashboards take only **assignment** changes (Dashboards Management, permission `DashboardManagement.Assign`). Their widgets and settings cannot be changed. For anything else, make a copy.

**To give the five to someone without the VP role:** Admin Panel → **Dashboards Management** → open the dashboard → **Audience** → add the user or a user group → Save. Repeat for each of the five. Their office actions still count only creators with the VP role or on the office staff list.

**To make a set for one office** (for example, so viewers never have to choose a workspace):

1. In **Dashboards Management**, **Clone** each of the five. A clone copies the widgets, their settings, the filter bar, the paper and the drill-down targets. A target that pointed at the dashboard itself now points at the clone; the other targets still point at the system dashboards.
2. In each clone, open **Office workspace** and pin the office's workspace. A pinned dashboard shows no workspace picker.
3. In each clone, open **Filter bar, drill-down and print** and point the targets at the other clones, so that the walk stays inside the set: department → the Department view clone, project → the Project view clone, tracker → the Office action tracker clone, roadmap → the Portfolio roadmap clone.
4. Give each clone its **Audience** (users, a user group or a role), and a **sort order** that places the overview clone first among them.
5. Save each clone and use **Preview** (as a role or a user) to check the tabs and widgets.

A pin grants nothing. A viewer who cannot see the pinned workspace gets "This workspace is not available to you."

**To remove the five from the VP role**, remove the assignment in each system dashboard's Audience. The seeder never adds it back.

## 6. If something is not right

| The viewer sees | Check |
|---|---|
| No executive tabs | The person holds the VP role, or is in the audience of a clone; the page was reloaded |
| "Choose a workspace" | Expected with several workspaces: choose the office. Pin a clone to avoid it (section 5) |
| "This workspace has no org unit yet." | Step 2: set the workspace's Organization Unit |
| No department tabs, everything under "Other" | Step 3: the departments' org units lie directly under the office's unit; the projects' workspaces or Owning org units lie under a department |
| Departments with no or few projects | Step 4: the VP is a member of each department's workspace |
| Office actions at 0 | Step 5: the creator holds the VP role now or is on the office staff list, and is an admin or member of the office workspace |
| "This project is not available to you." | The project is outside the office or outside what the viewer can see — both answered alike |
| No trend, "History starts …" | Step 10: the snapshot job is disabled |
| RAG missing on a project | Only Active and On Hold projects carry a RAG |
