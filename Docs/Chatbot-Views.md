# Reporting views for the chatbot

10 December 2026 · KUmmand Center (KU Action Tracker) · WO-2026-15 RV-1 · database ActionsCenter on PRDSQL16BADBE

For the chatbot's developers and the DBA who creates its login.

## In short

- Nine read-only views in the schema **`chatbot`** of ActionsCenter: projects, the people of each project, milestones, action items, their assignees and sub-items, users, the strategies linked to each workspace, and the names of every code.
- They are created by the application's migration **`Add_ChatbotViews`**, applied to ActionsCenter on 10 December 2026 at 11:47 UTC. It adds views only: no table, column, login, user or grant.
- **Left out everywhere, also through joins:**
  - every record of a **private workspace**;
  - every **soft-deleted** record.

  The views answer every reader the same way and know nobody's rights, so what not everyone may see is not in them. A linked record that is deleted (an org unit, objective, plan, classification or milestone) shows as empty, its id included.
- The strategies of a workspace come from the workspace's linked plans (`WorkspaceStrategicPlans`, several per workspace since WO-2026-15 ST-1), never from the old single column.
- Not in the views: comments, action updates, documents and their content, budget figures, and HR data beyond employee number, name, position and department.
- **The DBA's part:** create a login and a database user for the chatbot, and grant it `SELECT ON SCHEMA::chatbot`. Nothing else (see "For the DBA").

## Conventions

- **Codes and names.**
  - Every status, priority, phase, type or role comes twice: its number (`…Code`) and its name (`…Name`).
  - The name is the text the KUmmand Center screens show, for example "In Progress", "On Hold" or "Monitoring & Controlling".
  - `chatbot.vw_CodeNames` lists every code with its name.
  - A test compares those names with the application's enums. It fails when an enum gains a value the view does not name.
- **Dates** are as stored, in UTC.
  - Planned, baseline and actual dates are calendar days (time 00:00), except a project's `ActualStartDate` and a milestone's `ActualCompletionDate`, which can carry a time.
  - `CreatedAt` / `UpdatedAt` are moments in UTC.
- **Open** = status To Do, In Progress, In Review or Overdue.
- **Overdue** = the application's own rule, worked out when the view is read: status Overdue, or To Do / In Progress / In Review with the planned end **before** today's UTC date. An item due today is not overdue.
- **Completion by working days** (the project page's "Completion") is **not** in the views: it needs the workspace's working calendar. The views give the planned and actual dates and the counts of action items.
- **Person columns** (`…UserId`, `…UserName`, `…DisplayName`, `…Email`, `…EmployeeNumber`) mean what they mean in `vw_Users`.
- **Lists in one text** (tags, sub-item assignees) are separated by `; `.
- Inactive workspaces, completed or cancelled projects and inactive users are **kept**, and marked (`WorkspaceIsActive`, `StatusName`, `IsActive`).

## The views

### chatbot.vw_Projects — one row per project

| Column | Meaning |
|---|---|
| ProjectId | The project's id (GUID) |
| ProjectCode, ProjectName, Description | Code (PRJ-…), name, description |
| StatusCode, StatusName | Draft, Active, On Hold, Completed, Cancelled, Pending Approval |
| PriorityCode, PriorityName | Low, Medium, High, Critical |
| GlobalClassificationCode, GlobalClassificationName | Operational or Strategic ("Classification (global)" on screen) |
| InternalClassificationId, InternalClassificationName | The workspace's own classification, if any |
| WorkspaceId, WorkspaceName, WorkspaceIsActive | The project's workspace |
| OwnerOrgUnitId, OwnerOrgUnitName | The owning org unit, if any |
| PlannedStartDate, PlannedEndDate | Planned dates |
| BaselineStartDate, BaselineEndDate | The baseline taken at approval; empty before it |
| ActualStartDate, ActualEndDate | Actual dates |
| LeadPmUserId, LeadPmUserName, LeadPmDisplayName, LeadPmEmail, LeadPmEmployeeNumber | The lead project manager |
| StrategicObjectiveId, StrategicObjectiveCode, StrategicObjectiveStatement | The strategic objective, if any |
| StrategicPlanId, StrategicPlanName, StrategicPlanStatusCode, StrategicPlanStatusName | The objective's strategy (strategic plan) |
| StrategicPlanIsArchived | 1 when that plan is archived; empty when there is no plan |
| MilestonesTotal, MilestonesCompleted | Milestones (= its rows in `vw_Milestones`), of which status Completed |
| ActionItemsTotal, ActionItemsDone, ActionItemsOpen, ActionItemsOverdue | Its action items (= its rows in `vw_ActionItems`): all, Done, open, overdue |
| CreatedAt, UpdatedAt | When created / last changed |

### chatbot.vw_ProjectPeople — one row per project, person and role

| Column | Meaning |
|---|---|
| ProjectId, ProjectCode, ProjectName | The project |
| RoleKey | `LeadProjectManager`, `Sponsor`, `ProjectManager` (an additional project manager), `Viewer` or `TeamMember` |
| RoleName | Lead project manager, Sponsor, Project manager, Viewer, Team member |
| ProjectMemberRoleCode | The role's code for the last three; empty for the lead and sponsors |
| UserId, UserName, DisplayName, Email, EmployeeNumber, IsActive | The person |

A person with two roles on a project has two rows.

### chatbot.vw_Milestones — one row per milestone

| Column | Meaning |
|---|---|
| MilestoneId, MilestoneCode, MilestoneName, Description | The milestone |
| ProjectId, ProjectCode, ProjectName, WorkspaceId, WorkspaceName | Its project and workspace |
| SequenceOrder | Order in the project |
| PhaseCode, PhaseName | Initiation, Planning, Execution, Monitoring & Controlling, Closing; empty = no phase |
| StatusCode, StatusName | Not Started, In Progress, Completed, Delayed, Cancelled |
| PlannedStartDate, PlannedDueDate | Planned dates |
| BaselineStartDate, BaselineDueDate | Baseline dates; empty when added after the project's approval |
| ActualCompletionDate | When it was completed |
| CompletionPercentage | Entered by hand |
| IsDeadlineFixed, IsGate, IsKeyMilestone | Flags |
| IsGeneral | 1 = the project's "General" milestone, which holds items placed in no other milestone |
| CreatedAt, UpdatedAt | When created / last changed |

### chatbot.vw_ActionItems — one row per action item

| Column | Meaning |
|---|---|
| ActionItemId, ActionCode, Title, Description | The item |
| StatusCode, StatusName | To Do, In Progress, In Review, Done, Overdue, Deferred, Cancelled |
| PriorityCode, PriorityName | Low, Medium, High, Critical |
| IsOpen, IsOverdue | 1 / 0, by the rules under "Conventions" |
| WorkspaceId, WorkspaceName | The item's workspace |
| IsStandalone | 1 = not part of a project |
| ProjectId, ProjectCode, ProjectName | Its project; empty when standalone |
| MilestoneId, MilestoneCode, MilestoneName | Its milestone, if any |
| PlannedStartDate, PlannedEndDate | "Planned start" / "Planned end" |
| BaselineStartDate, BaselineEndDate | Baseline dates, if taken |
| ActualStartDate, ActualEndDate | Actual dates |
| Progress | 0–100 |
| IsEscalated | 1 = escalated |
| SourceCode, SourceName, SourceReference, SourceDate | Where it came from: Manual, Meeting, E-mail, Project milestone; a reference and a date |
| CreatedByUserId, CreatedByUserName, CreatedByDisplayName, CreatedByEmail, CreatedByEmployeeNumber | Who created it |
| Tags | Its tags, by name |
| SubItemsTotal, SubItemsDone | Sub-items (= its rows in `vw_ActionItemSubItems`), of which done |
| AssigneeCount | Assignees (= its rows in `vw_ActionItemAssignees`) |
| CreatedAt, UpdatedAt | When created / last changed; `UpdatedAt` is empty for some items created as Done |

### chatbot.vw_ActionItemAssignees — one row per action item and assignee

| Column | Meaning |
|---|---|
| ActionItemId, ActionCode, ActionTitle | The item |
| WorkspaceId, ProjectId, ProjectCode | Its workspace and project |
| UserId, UserName, DisplayName, Email, EmployeeNumber, IsActive | The assignee |

### chatbot.vw_ActionItemSubItems — one row per sub-item

| Column | Meaning |
|---|---|
| SubItemId | The sub-item's id |
| ActionItemId, ActionCode, ActionTitle, ProjectId, ProjectCode | Its action item and project |
| Title, Description | The sub-item |
| StartDate, EndDate | Its dates |
| SortOrder | Order under the item |
| IsDone, DoneAt, DoneByUserId, DoneByDisplayName | Done, when and by whom |
| Assignees | "Display name &lt;e-mail&gt;" of each assignee, by name |
| AssigneeCount | How many assignees |
| CreatedAt, UpdatedAt | When created / last changed |

Sub-items are not action items: KUmmand Center never counts them in its figures.

### chatbot.vw_Users — one row per KUmmand Center account

| Column | Meaning |
|---|---|
| UserId | The account's id — the `…UserId` of the other views |
| UserName, Email | Sign-in name and e-mail |
| DisplayName | The display name, else first and last name |
| IsActive | 0 = deactivated account |
| OrgUnitId, OrgUnitName | The account's org unit, if any |
| EmployeeNumber, EmployeeName, Position, Department | From the HR mirror `ku_employee_info` |
| HrMatchCount | How many HR rows match the account's e-mail |

**How a person is matched to HR:** by e-mail, ignoring case, as the application matches. With several HR rows, one is used, in this order:

1. the row not terminated;
2. then the latest effective end date;
3. then the lowest employee number.

`HrMatchCount` says how many rows matched. 0 = none, and the HR columns are empty. In ActionsCenter on 10 December 2026, of 1,698 accounts:

- 1,394 match exactly one HR row;
- 303 match none: 290 with a ku.ac.ae address, 6 with another domain, and 7 test accounts;
- 1 matches two rows, both for the same person.

### chatbot.vw_WorkspaceStrategies — one row per workspace and linked strategy

| Column | Meaning |
|---|---|
| WorkspaceId, WorkspaceName, WorkspaceIsActive | The workspace |
| StrategicPlanId, StrategicPlanName | The strategy (strategic plan) |
| PlanOrgUnitId, PlanOrgUnitName | The plan's org unit |
| StartYear, EndYear | The plan's years (end = start + duration − 1) |
| StatusCode, StatusName | Draft, Pending approval, Approved, Archived |
| IsArchived | 1 when archived. An archived plan keeps its links and projects |
| LinkedAt | When it was linked |

### chatbot.vw_CodeNames — every code with its name

| Column | Meaning |
|---|---|
| CodeSet | `ActionStatus`, `ActionPriority` (also a project's priority), `ActionSource`, `ProjectStatus`, `ProjectType`, `ProjectPhase`, `MilestoneStatus`, `ProjectMemberRole`, `StrategicPlanStatus` |
| Code | The stored number |
| Name | The name the screens show |

## Sample queries

```sql
-- Overdue action items of one project, with their assignees
SELECT a.ActionCode, a.Title, a.PlannedEndDate, a.StatusName, p.DisplayName, p.Email
FROM chatbot.vw_ActionItems a
LEFT JOIN chatbot.vw_ActionItemAssignees p ON p.ActionItemId = a.ActionItemId
WHERE a.ProjectCode = N'<project code>' AND a.IsOverdue = 1
ORDER BY a.PlannedEndDate;

-- One person's open action items, by e-mail
SELECT a.ActionCode, a.Title, a.StatusName, a.PlannedEndDate, a.ProjectName, a.WorkspaceName
FROM chatbot.vw_ActionItemAssignees x
JOIN chatbot.vw_ActionItems a ON a.ActionItemId = x.ActionItemId
WHERE x.Email = N'someone@ku.ac.ae' AND a.IsOpen = 1
ORDER BY a.PlannedEndDate;

-- Active projects with their manager, progress counts and strategy
SELECT ProjectCode, ProjectName, LeadPmDisplayName, PlannedEndDate,
       ActionItemsDone, ActionItemsTotal, ActionItemsOverdue, StrategicPlanName
FROM chatbot.vw_Projects
WHERE StatusName = N'Active'
ORDER BY PlannedEndDate;

-- Who is on a project
SELECT RoleName, DisplayName, Email, EmployeeNumber
FROM chatbot.vw_ProjectPeople
WHERE ProjectCode = N'<project code>'
ORDER BY RoleKey, DisplayName;

-- Milestones due in the next 30 days and not completed
SELECT ProjectCode, MilestoneCode, MilestoneName, PlannedDueDate, StatusName
FROM chatbot.vw_Milestones
WHERE StatusCode <> 3
  AND PlannedDueDate >= CAST(SYSUTCDATETIME() AS date)
  AND PlannedDueDate < DATEADD(day, 30, CAST(SYSUTCDATETIME() AS date))
ORDER BY PlannedDueDate;

-- The strategies of each workspace, and the projects under one of them
SELECT WorkspaceName, StrategicPlanName, StartYear, EndYear, StatusName FROM chatbot.vw_WorkspaceStrategies;
SELECT ProjectCode, ProjectName, StrategicObjectiveCode FROM chatbot.vw_Projects WHERE StrategicPlanName = N'<plan name>';
```

Filter by a code or an id where you can. The views are worked out on every read.

## For the DBA

**Before:** the migration `Add_ChatbotViews` must have been applied to the database. The schema `chatbot` does not exist before it, and a grant on it would fail.

```sql
-- 1. A login for the chatbot: SQL, Windows or Entra, as KU's rules require. The name is an example.
USE master;
CREATE LOGIN [kummand_chatbot] WITH PASSWORD = N'<strong password>', CHECK_POLICY = ON;

-- 2. Its user in ActionsCenter, and the one grant it needs.
USE ActionsCenter;
CREATE USER [kummand_chatbot] FOR LOGIN [kummand_chatbot];
GRANT SELECT ON SCHEMA::chatbot TO [kummand_chatbot];

-- 3. Check: the views read, a table does not.
EXECUTE AS USER = N'kummand_chatbot';
SELECT TOP (5) ProjectCode, ProjectName FROM chatbot.vw_Projects;  -- rows
SELECT TOP (1) Id FROM dbo.Projects;                                -- error 229 (permission denied)
REVERT;
```

**Nothing else.** Do not add this user to `db_datareader` or any other role. Do not grant it anything on `dbo`. Either would let it read private workspaces and deleted records directly.

**Why one grant is enough:** the schema `chatbot` is owned by `dbo`, like the tables. The views therefore reach the tables through SQL Server's ownership chain, without a grant on them. Keep the schema's owner as `dbo` (`ALTER AUTHORIZATION` on it would break the chain).

**If the migration is ever reverted** (its Down), the views and the schema are dropped, and the grant with them. The login and the user stay. After the migration is applied again, repeat the `GRANT`. Down keeps the schema if something else was put in it.

## For developers of KUmmand Center

- **The views read the tables directly.** A migration that renames or drops a column the views read must re-create the views in the same migration (`CREATE OR ALTER VIEW`, through `EXEC`, as `Add_ChatbotViews` does). `ChatbotViewsTests` fails otherwise. They build the views on LocalDB at compatibility level 130 (SQL Server 2016, as ActionsCenter) and read every one.
- **A change to what is hidden** (a new privacy rule or soft-delete flag) must change the views too.
- **A new enum value** must be added to `vw_CodeNames` by a migration. The enum test names the missing value.
- **SQL Server 2016:** there is no `STRING_AGG` or other 2017+ function. The lists use `FOR XML PATH` and are decoded, without an XML method, so they read whatever the session's settings, including sqlcmd without `-I`.
- **The HR mirror:** `ku_employee_info` belongs to the Data Sync job and is not created by the migrations. On a database without it (a test database built from the migrations), `vw_Users` has the same columns with the HR values empty and `HrMatchCount` 0. ActionsCenter has it.
