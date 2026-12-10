using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ActionTracker.Infrastructure.Data.Migrations
{
    /// <summary>
    /// WO-2026-15 RV-1 — read-only reporting views for the chatbot, in a schema of their own
    /// (<c>chatbot</c>). Views only: no table, column, index, login, user or grant. The DBA creates
    /// the chatbot's login and grants it <c>SELECT ON SCHEMA::chatbot</c> — nothing else.
    /// <para><b>Left out everywhere, also through joins:</b> records of private workspaces and
    /// soft-deleted records. A linked record that is soft-deleted (org unit, objective, plan,
    /// classification, milestone) shows as empty, its id included.</para>
    /// <para><b>The schema is owned by dbo</b> (<c>AUTHORIZATION dbo</c>): the views then reach the dbo
    /// tables through an unbroken ownership chain, so the single schema grant is enough. Without it
    /// the schema would belong to whoever runs the migration (in ActionsCenter a db_owner member that
    /// is not dbo) and the chatbot's login would be refused every table.</para>
    /// <para>The views are not schema-bound, so they never block a later migration; a later
    /// migration that renames, drops or retypes a column read here must re-create the views
    /// (<c>CREATE OR ALTER</c>) — <c>ChatbotViewsTests</c> fails otherwise. SQL Server 2016
    /// (ActionsCenter): no <c>STRING_AGG</c> or other 2017+ function.</para>
    /// </summary>
    public partial class Add_ChatbotViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF SCHEMA_ID(N'chatbot') IS NULL EXEC(N'CREATE SCHEMA [chatbot] AUTHORIZATION [dbo]');");

            migrationBuilder.Sql(Exec(@"-- chatbot.vw_CodeNames (WO-2026-15 RV-1): every code the chatbot views show, with its name.
-- CodeSet = the C# enum's name; Code = the stored number; Name = the text the screens show (the
-- member's [Description]; StrategicPlanStatus has none: the strategy screens' label). ActionPriority
-- also names a project's priority. The other views take their names from here.
CREATE OR ALTER VIEW [chatbot].[vw_CodeNames] AS
SELECT CAST(v.CodeSet AS nvarchar(50)) AS CodeSet,
       CAST(v.Code AS int)            AS Code,
       CAST(v.Name AS nvarchar(100))  AS Name
FROM (VALUES
    (N'ActionStatus', 1, N'To Do'), (N'ActionStatus', 2, N'In Progress'), (N'ActionStatus', 3, N'In Review'),
    (N'ActionStatus', 4, N'Done'), (N'ActionStatus', 5, N'Overdue'), (N'ActionStatus', 6, N'Deferred'),
    (N'ActionStatus', 7, N'Cancelled'),
    (N'ActionPriority', 1, N'Low'), (N'ActionPriority', 2, N'Medium'), (N'ActionPriority', 3, N'High'),
    (N'ActionPriority', 4, N'Critical'),
    (N'ActionSource', 0, N'Manual'), (N'ActionSource', 1, N'Meeting'), (N'ActionSource', 2, N'E-mail'),
    (N'ActionSource', 3, N'Project milestone'),
    (N'ProjectStatus', 1, N'Draft'), (N'ProjectStatus', 2, N'Active'), (N'ProjectStatus', 3, N'On Hold'),
    (N'ProjectStatus', 4, N'Completed'), (N'ProjectStatus', 5, N'Cancelled'), (N'ProjectStatus', 6, N'Pending Approval'),
    (N'ProjectType', 1, N'Operational'), (N'ProjectType', 2, N'Strategic'),
    (N'ProjectPhase', 1, N'Initiation'), (N'ProjectPhase', 2, N'Planning'), (N'ProjectPhase', 3, N'Execution'),
    (N'ProjectPhase', 4, N'Monitoring & Controlling'), (N'ProjectPhase', 5, N'Closing'),
    (N'MilestoneStatus', 1, N'Not Started'), (N'MilestoneStatus', 2, N'In Progress'), (N'MilestoneStatus', 3, N'Completed'),
    (N'MilestoneStatus', 4, N'Delayed'), (N'MilestoneStatus', 5, N'Cancelled'),
    (N'ProjectMemberRole', 1, N'Project manager'), (N'ProjectMemberRole', 2, N'Viewer'), (N'ProjectMemberRole', 3, N'Team member'),
    (N'StrategicPlanStatus', 0, N'Draft'), (N'StrategicPlanStatus', 1, N'Pending approval'),
    (N'StrategicPlanStatus', 2, N'Approved'), (N'StrategicPlanStatus', 3, N'Archived')
) AS v (CodeSet, Code, Name);"));

            // dbo.ku_employee_info is the HR mirror, kept out of the migrations (another system's
            // table). ActionsCenter has it; a database built from the migrations alone does not, and
            // SQL Server refuses a view over a missing table — there vw_Users gets the same columns
            // with the HR values empty instead of failing the migration.
            migrationBuilder.Sql(
                "IF OBJECT_ID(N'dbo.ku_employee_info', N'U') IS NOT NULL\n    " + Exec(UsersWithHr) + "\nELSE\n    " + Exec(UsersWithoutHr));

            migrationBuilder.Sql(Exec(@"-- chatbot.vw_Projects (WO-2026-15 RV-1): one row per live project of a workspace that is not private.
-- Classification: GlobalClassification = ProjectType (Operational / Strategic); InternalClassification =
-- the workspace's own classification, only a live one of the project's own workspace. The objective and
-- its strategy (the objective's plan) only while live and not a revision draft; StrategicPlanIsArchived
-- = the plan's status is Archived. A soft-deleted org unit, objective, plan or classification is empty.
-- Counts: live milestones (= rows of vw_Milestones); live action items of the project whose own
-- workspace is not private (= rows of vw_ActionItems). Done = status Done. Open = To Do, In Progress,
-- In Review or Overdue. Overdue = the application's stored rule (ActionItemRules.OverduePredicate):
-- status Overdue, or To Do / In Progress / In Review with the planned end before today's UTC date.
-- Dates as stored (UTC). Completion by working days is not computed here (it needs the calendar).
CREATE OR ALTER VIEW [chatbot].[vw_Projects] AS
SELECT p.Id                         AS ProjectId,
       p.ProjectCode,
       p.Name                       AS ProjectName,
       p.Description,
       p.Status                     AS StatusCode,
       cs.Name                      AS StatusName,
       p.Priority                   AS PriorityCode,
       cp.Name                      AS PriorityName,
       p.ProjectType                AS GlobalClassificationCode,
       ct.Name                      AS GlobalClassificationName,
       ic.Id                        AS InternalClassificationId,
       ic.Name                      AS InternalClassificationName,
       w.Id                         AS WorkspaceId,
       w.Title                      AS WorkspaceName,
       w.IsActive                   AS WorkspaceIsActive,
       ou.Id                        AS OwnerOrgUnitId,
       ou.Name                      AS OwnerOrgUnitName,
       p.PlannedStartDate,
       p.PlannedEndDate,
       p.BaselinePlannedStartDate   AS BaselineStartDate,
       p.BaselinePlannedEndDate     AS BaselineEndDate,
       p.ActualStartDate,
       p.ActualEndDate,
       pm.UserId                    AS LeadPmUserId,
       pm.UserName                  AS LeadPmUserName,
       pm.DisplayName               AS LeadPmDisplayName,
       pm.Email                     AS LeadPmEmail,
       pm.EmployeeNumber            AS LeadPmEmployeeNumber,
       so.Id                        AS StrategicObjectiveId,
       so.ObjectiveCode             AS StrategicObjectiveCode,
       so.Statement                 AS StrategicObjectiveStatement,
       sp.Id                        AS StrategicPlanId,
       sp.Name                      AS StrategicPlanName,
       sp.Status                    AS StrategicPlanStatusCode,
       csp.Name                     AS StrategicPlanStatusName,
       CAST(CASE WHEN sp.Id IS NULL THEN NULL WHEN sp.Status = 3 THEN 1 ELSE 0 END AS bit) AS StrategicPlanIsArchived,
       ms.MilestonesTotal,
       ms.MilestonesCompleted,
       ai.ActionItemsTotal,
       ai.ActionItemsDone,
       ai.ActionItemsOpen,
       ai.ActionItemsOverdue,
       p.CreatedAt,
       p.UpdatedAt
FROM dbo.Projects p
JOIN dbo.Workspaces w ON w.Id = p.WorkspaceId AND w.IsPrivate = 0
LEFT JOIN chatbot.vw_CodeNames cs ON cs.CodeSet = N'ProjectStatus' AND cs.Code = p.Status
LEFT JOIN chatbot.vw_CodeNames cp ON cp.CodeSet = N'ActionPriority' AND cp.Code = p.Priority
LEFT JOIN chatbot.vw_CodeNames ct ON ct.CodeSet = N'ProjectType' AND ct.Code = p.ProjectType
LEFT JOIN dbo.WorkspaceProjectClassifications ic
       ON ic.Id = p.InternalClassificationId AND ic.WorkspaceId = p.WorkspaceId AND ic.IsDeleted = 0
LEFT JOIN dbo.OrgUnits ou ON ou.Id = p.OwnerOrgUnitId AND ou.IsDeleted = 0
LEFT JOIN chatbot.vw_Users pm ON pm.UserId = p.ProjectManagerUserId
LEFT JOIN dbo.StrategicObjectives so ON so.Id = p.StrategicObjectiveId AND so.IsDeleted = 0 AND so.IsDraft = 0
LEFT JOIN dbo.StrategicPlans sp ON sp.Id = so.StrategicPlanId AND sp.IsDeleted = 0 AND sp.IsDraft = 0
LEFT JOIN chatbot.vw_CodeNames csp ON csp.CodeSet = N'StrategicPlanStatus' AND csp.Code = sp.Status
OUTER APPLY (
    SELECT COUNT(*) AS MilestonesTotal,
           ISNULL(SUM(CASE WHEN m.Status = 3 THEN 1 ELSE 0 END), 0) AS MilestonesCompleted
    FROM dbo.Milestones m
    WHERE m.ProjectId = p.Id AND m.IsDeleted = 0
) ms
OUTER APPLY (
    SELECT COUNT(*) AS ActionItemsTotal,
           ISNULL(SUM(CASE WHEN a.Status = 4 THEN 1 ELSE 0 END), 0) AS ActionItemsDone,
           ISNULL(SUM(CASE WHEN a.Status IN (1, 2, 3, 5) THEN 1 ELSE 0 END), 0) AS ActionItemsOpen,
           ISNULL(SUM(CASE WHEN a.Status = 5
                             OR (a.Status IN (1, 2, 3) AND a.DueDate < CAST(CAST(SYSUTCDATETIME() AS date) AS datetime2))
                           THEN 1 ELSE 0 END), 0) AS ActionItemsOverdue
    FROM dbo.ActionItems a
    JOIN dbo.Workspaces aw ON aw.Id = a.WorkspaceId AND aw.IsPrivate = 0
    WHERE a.ProjectId = p.Id AND a.IsDeleted = 0
) ai
WHERE p.IsDeleted = 0;"));

            migrationBuilder.Sql(Exec(@"-- chatbot.vw_ProjectPeople (WO-2026-15 RV-1): one row per project of vw_Projects, person and role:
-- the lead project manager (Projects.ProjectManagerUserId), each sponsor, and each project member
-- (additional project manager, viewer, team member — ProjectMemberRoleCode). A person holding two
-- roles on a project has two rows. Person columns as in vw_Users.
CREATE OR ALTER VIEW [chatbot].[vw_ProjectPeople] AS
SELECT p.ProjectId,
       p.ProjectCode,
       p.ProjectName,
       r.RoleKey,
       r.RoleName,
       r.ProjectMemberRoleCode,
       u.UserId,
       u.UserName,
       u.DisplayName,
       u.Email,
       u.EmployeeNumber,
       u.IsActive
FROM chatbot.vw_Projects p
CROSS APPLY (
    SELECT pr.ProjectManagerUserId AS UserId,
           CAST(N'LeadProjectManager' AS nvarchar(50)) AS RoleKey,
           CAST(N'Lead project manager' AS nvarchar(100)) AS RoleName,
           CAST(NULL AS int) AS ProjectMemberRoleCode
    FROM dbo.Projects pr
    WHERE pr.Id = p.ProjectId
    UNION ALL
    SELECT s.UserId, N'Sponsor', N'Sponsor', NULL
    FROM dbo.ProjectSponsors s
    WHERE s.ProjectId = p.ProjectId
    UNION ALL
    SELECT m.UserId,
           CASE m.Role WHEN 1 THEN N'ProjectManager' WHEN 2 THEN N'Viewer' WHEN 3 THEN N'TeamMember' END,
           cr.Name,
           m.Role
    FROM dbo.ProjectMembers m
    LEFT JOIN chatbot.vw_CodeNames cr ON cr.CodeSet = N'ProjectMemberRole' AND cr.Code = m.Role
    WHERE m.ProjectId = p.ProjectId
) r
JOIN chatbot.vw_Users u ON u.UserId = r.UserId;"));

            migrationBuilder.Sql(Exec(@"-- chatbot.vw_Milestones (WO-2026-15 RV-1): one row per live milestone of a project of vw_Projects.
-- PhaseCode empty = no phase. CompletionPercentage is entered by hand. IsGeneral marks the project's
-- General milestone. Dates as stored (UTC).
CREATE OR ALTER VIEW [chatbot].[vw_Milestones] AS
SELECT m.Id                         AS MilestoneId,
       m.MilestoneCode,
       m.Name                       AS MilestoneName,
       m.Description,
       p.ProjectId,
       p.ProjectCode,
       p.ProjectName,
       p.WorkspaceId,
       p.WorkspaceName,
       m.SequenceOrder,
       m.Phase                      AS PhaseCode,
       cph.Name                     AS PhaseName,
       m.Status                     AS StatusCode,
       cs.Name                      AS StatusName,
       m.PlannedStartDate,
       m.PlannedDueDate,
       m.BaselinePlannedStartDate   AS BaselineStartDate,
       m.BaselinePlannedDueDate     AS BaselineDueDate,
       m.ActualCompletionDate,
       m.CompletionPercentage,
       m.IsDeadlineFixed,
       m.IsGate,
       m.IsKeyMilestone,
       m.IsGeneral,
       m.CreatedAt,
       m.UpdatedAt
FROM dbo.Milestones m
JOIN chatbot.vw_Projects p ON p.ProjectId = m.ProjectId
LEFT JOIN chatbot.vw_CodeNames cph ON cph.CodeSet = N'ProjectPhase' AND cph.Code = m.Phase
LEFT JOIN chatbot.vw_CodeNames cs ON cs.CodeSet = N'MilestoneStatus' AND cs.Code = m.Status
WHERE m.IsDeleted = 0;"));

            migrationBuilder.Sql(Exec(@"-- chatbot.vw_ActionItems (WO-2026-15 RV-1): one row per live action item of a workspace that is not
-- private; a project item only while its project is in vw_Projects (live, workspace not private).
-- IsOpen = To Do, In Progress, In Review or Overdue. IsOverdue = the application's stored rule
-- (ActionItemRules.OverduePredicate): status Overdue, or To Do / In Progress / In Review with the
-- planned end before today's UTC date. The milestone only while it is live and of the item's project.
-- Tags = the item's tags of its own workspace, by name, separated by '; ' (built with FOR XML PATH
-- and decoded — SQL Server 2016 has no STRING_AGG; no XML method, so it reads under any session
-- setting, QUOTED_IDENTIFIER OFF included). Sub-item counts = live sub-items. AssigneeCount = rows of vw_ActionItemAssignees. UpdatedAt 0001-01-01 (items created as
-- Done) is shown empty. Dates as stored (UTC).
CREATE OR ALTER VIEW [chatbot].[vw_ActionItems] AS
SELECT a.Id                         AS ActionItemId,
       a.ActionId                   AS ActionCode,
       a.Title,
       a.Description,
       a.Status                     AS StatusCode,
       cs.Name                      AS StatusName,
       a.Priority                   AS PriorityCode,
       cp.Name                      AS PriorityName,
       CAST(CASE WHEN a.Status IN (1, 2, 3, 5) THEN 1 ELSE 0 END AS bit) AS IsOpen,
       CAST(CASE WHEN a.Status = 5
                   OR (a.Status IN (1, 2, 3) AND a.DueDate < CAST(CAST(SYSUTCDATETIME() AS date) AS datetime2))
                 THEN 1 ELSE 0 END AS bit) AS IsOverdue,
       w.Id                         AS WorkspaceId,
       w.Title                      AS WorkspaceName,
       a.IsStandalone,
       p.ProjectId,
       p.ProjectCode,
       p.ProjectName,
       m.MilestoneId,
       m.MilestoneCode,
       m.MilestoneName,
       a.StartDate                  AS PlannedStartDate,
       a.DueDate                    AS PlannedEndDate,
       a.BaselineStartDate,
       a.BaselineDueDate            AS BaselineEndDate,
       a.ActualStartDate,
       a.ActualEndDate,
       a.Progress,
       a.IsEscalated,
       a.Source                     AS SourceCode,
       csr.Name                     AS SourceName,
       a.SourceReference,
       a.SourceDate,
       cb.UserId                    AS CreatedByUserId,
       cb.UserName                  AS CreatedByUserName,
       cb.DisplayName               AS CreatedByDisplayName,
       cb.Email                     AS CreatedByEmail,
       cb.EmployeeNumber            AS CreatedByEmployeeNumber,
       tg.Tags,
       si.SubItemsTotal,
       si.SubItemsDone,
       asg.AssigneeCount,
       a.CreatedAt,
       CASE WHEN a.UpdatedAt < '19000101' THEN NULL ELSE a.UpdatedAt END AS UpdatedAt
FROM dbo.ActionItems a
JOIN dbo.Workspaces w ON w.Id = a.WorkspaceId AND w.IsPrivate = 0
LEFT JOIN chatbot.vw_Projects p ON p.ProjectId = a.ProjectId
LEFT JOIN chatbot.vw_Milestones m ON m.MilestoneId = a.MilestoneId AND m.ProjectId = a.ProjectId
LEFT JOIN chatbot.vw_CodeNames cs ON cs.CodeSet = N'ActionStatus' AND cs.Code = a.Status
LEFT JOIN chatbot.vw_CodeNames cp ON cp.CodeSet = N'ActionPriority' AND cp.Code = a.Priority
LEFT JOIN chatbot.vw_CodeNames csr ON csr.CodeSet = N'ActionSource' AND csr.Code = a.Source
LEFT JOIN chatbot.vw_Users cb ON cb.UserId = a.CreatedByUserId
OUTER APPLY (
    SELECT REPLACE(REPLACE(REPLACE(REPLACE(STUFF((
               SELECT N'; ' + t.Name
               FROM dbo.ActionItemTags x
               JOIN dbo.Tags t ON t.Id = x.TagId
               WHERE x.ActionItemId = a.Id AND t.WorkspaceId = a.WorkspaceId
               ORDER BY t.Name, t.Id
               FOR XML PATH('')), 1, 2, N''),
           N'&lt;', N'<'), N'&gt;', N'>'), N'&#x0D;', NCHAR(13)), N'&amp;', N'&') AS Tags
) tg
OUTER APPLY (
    SELECT COUNT(*) AS SubItemsTotal,
           ISNULL(SUM(CASE WHEN s.IsDone = 1 THEN 1 ELSE 0 END), 0) AS SubItemsDone
    FROM dbo.ActionItemSubItems s
    WHERE s.ActionItemId = a.Id AND s.IsDeleted = 0
) si
OUTER APPLY (
    SELECT COUNT(*) AS AssigneeCount
    FROM dbo.ActionItemAssignees x
    JOIN dbo.AspNetUsers u ON u.Id = x.UserId
    WHERE x.ActionItemId = a.Id
) asg
WHERE a.IsDeleted = 0
  AND (a.ProjectId IS NULL OR p.ProjectId IS NOT NULL);"));

            migrationBuilder.Sql(Exec(@"-- chatbot.vw_ActionItemAssignees (WO-2026-15 RV-1): one row per action item of vw_ActionItems and
-- assignee. Person columns as in vw_Users.
CREATE OR ALTER VIEW [chatbot].[vw_ActionItemAssignees] AS
SELECT a.ActionItemId,
       a.ActionCode,
       a.Title                      AS ActionTitle,
       a.WorkspaceId,
       a.ProjectId,
       a.ProjectCode,
       u.UserId,
       u.UserName,
       u.DisplayName,
       u.Email,
       u.EmployeeNumber,
       u.IsActive
FROM chatbot.vw_ActionItems a
JOIN dbo.ActionItemAssignees x ON x.ActionItemId = a.ActionItemId
JOIN chatbot.vw_Users u ON u.UserId = x.UserId;"));

            migrationBuilder.Sql(Exec(@"-- chatbot.vw_ActionItemSubItems (WO-2026-15 RV-1): one row per live sub-item of an action item of
-- vw_ActionItems. Assignees = 'Display name <e-mail>' of each assignee, by name, separated by '; '
-- (built like vw_ActionItems.Tags).
-- Dates as stored (UTC).
CREATE OR ALTER VIEW [chatbot].[vw_ActionItemSubItems] AS
SELECT s.Id                         AS SubItemId,
       a.ActionItemId,
       a.ActionCode,
       a.Title                      AS ActionTitle,
       a.ProjectId,
       a.ProjectCode,
       s.Title,
       s.Description,
       s.StartDate,
       s.EndDate,
       s.SortOrder,
       s.IsDone,
       s.DoneAt,
       db.UserId                    AS DoneByUserId,
       db.DisplayName               AS DoneByDisplayName,
       sa.Assignees,
       sa.AssigneeCount,
       s.CreatedAt,
       s.UpdatedAt
FROM dbo.ActionItemSubItems s
JOIN chatbot.vw_ActionItems a ON a.ActionItemId = s.ActionItemId
LEFT JOIN chatbot.vw_Users db ON db.UserId = s.DoneByUserId
OUTER APPLY (
    SELECT REPLACE(REPLACE(REPLACE(REPLACE(STUFF((
               SELECT N'; ' + u.DisplayName + ISNULL(N' <' + u.Email + N'>', N'')
               FROM dbo.ActionItemSubItemAssignees x
               JOIN chatbot.vw_Users u ON u.UserId = x.UserId
               WHERE x.SubItemId = s.Id
               ORDER BY u.DisplayName, u.UserId
               FOR XML PATH('')), 1, 2, N''),
           N'&lt;', N'<'), N'&gt;', N'>'), N'&#x0D;', NCHAR(13)), N'&amp;', N'&') AS Assignees,
           (SELECT COUNT(*)
            FROM dbo.ActionItemSubItemAssignees x
            JOIN dbo.AspNetUsers u ON u.Id = x.UserId
            WHERE x.SubItemId = s.Id) AS AssigneeCount
) sa
WHERE s.IsDeleted = 0;"));

            migrationBuilder.Sql(Exec(@"-- chatbot.vw_WorkspaceStrategies (WO-2026-15 RV-1): the strategies (strategic plans) linked to each
-- workspace that is not private, from WorkspaceStrategicPlans (WO-2026-15 ST-1) — never the old
-- Workspaces.StrategicPlanId. A link to a soft-deleted plan or a revision draft is left out.
-- IsArchived = the plan's status is Archived (an archived plan keeps its links). EndYear = StartYear +
-- DurationYears - 1. A soft-deleted org unit is empty.
CREATE OR ALTER VIEW [chatbot].[vw_WorkspaceStrategies] AS
SELECT w.Id                         AS WorkspaceId,
       w.Title                      AS WorkspaceName,
       w.IsActive                   AS WorkspaceIsActive,
       sp.Id                        AS StrategicPlanId,
       sp.Name                      AS StrategicPlanName,
       ou.Id                        AS PlanOrgUnitId,
       ou.Name                      AS PlanOrgUnitName,
       sp.StartYear,
       sp.StartYear + sp.DurationYears - 1 AS EndYear,
       sp.Status                    AS StatusCode,
       cs.Name                      AS StatusName,
       CAST(CASE WHEN sp.Status = 3 THEN 1 ELSE 0 END AS bit) AS IsArchived,
       l.LinkedAt
FROM dbo.WorkspaceStrategicPlans l
JOIN dbo.Workspaces w ON w.Id = l.WorkspaceId AND w.IsPrivate = 0
JOIN dbo.StrategicPlans sp ON sp.Id = l.StrategicPlanId AND sp.IsDeleted = 0 AND sp.IsDraft = 0
LEFT JOIN dbo.OrgUnits ou ON ou.Id = sp.OrgUnitId AND ou.IsDeleted = 0
LEFT JOIN chatbot.vw_CodeNames cs ON cs.CodeSet = N'StrategicPlanStatus' AND cs.Code = sp.Status;"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The views, then the schema — only while it holds nothing else (an object the DBA put
            // there is never dropped). Dropping the schema also removes any grant on it; the
            // chatbot's login and database user stay.
            migrationBuilder.Sql("DROP VIEW IF EXISTS [chatbot].[vw_WorkspaceStrategies];");
            migrationBuilder.Sql("DROP VIEW IF EXISTS [chatbot].[vw_ActionItemSubItems];");
            migrationBuilder.Sql("DROP VIEW IF EXISTS [chatbot].[vw_ActionItemAssignees];");
            migrationBuilder.Sql("DROP VIEW IF EXISTS [chatbot].[vw_ActionItems];");
            migrationBuilder.Sql("DROP VIEW IF EXISTS [chatbot].[vw_Milestones];");
            migrationBuilder.Sql("DROP VIEW IF EXISTS [chatbot].[vw_ProjectPeople];");
            migrationBuilder.Sql("DROP VIEW IF EXISTS [chatbot].[vw_Projects];");
            migrationBuilder.Sql("DROP VIEW IF EXISTS [chatbot].[vw_Users];");
            migrationBuilder.Sql("DROP VIEW IF EXISTS [chatbot].[vw_CodeNames];");
            migrationBuilder.Sql(@"IF SCHEMA_ID(N'chatbot') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.objects WHERE schema_id = SCHEMA_ID(N'chatbot'))
   AND NOT EXISTS (SELECT 1 FROM sys.types WHERE schema_id = SCHEMA_ID(N'chatbot'))
   AND NOT EXISTS (SELECT 1 FROM sys.xml_schema_collections WHERE schema_id = SCHEMA_ID(N'chatbot'))
    EXEC(N'DROP SCHEMA [chatbot]');");
        }

        /// <summary>
        /// The statement run through <c>EXEC</c>, so it starts a batch of its own wherever the migration
        /// runs: <c>CREATE VIEW</c> must, and the script of <c>dotnet ef migrations script</c> puts a
        /// whole migration into one batch (no <c>GO</c> between operations).
        /// </summary>
        private static string Exec(string sql) => "EXEC(N'" + sql.Replace("'", "''") + "');";

        // vw_Users in its two shapes. Same columns and types in both; the shape without the HR mirror
        // leaves the HR values empty.
        private const string UsersWithHr = @"-- chatbot.vw_Users (WO-2026-15 RV-1): one row per KUmmand Center account (AspNetUsers), active or not.
-- DisplayName = the account's display name, else first and last name (the portfolio's rule). HR columns
-- from dbo.ku_employee_info (the HR mirror) and no others: employee number, name, position, department.
-- Matched by e-mail without regard to case, as the application matches; HrMatchCount = how many HR
-- rows match (0 = none: HR columns empty). With several, one row is used: not terminated first, then
-- the latest EffectiveEndDate, then the lowest EmpNo. A soft-deleted org unit is empty.
CREATE OR ALTER VIEW [chatbot].[vw_Users] AS
SELECT u.Id                         AS UserId,
       u.UserName,
       CASE WHEN LTRIM(RTRIM(ISNULL(u.DisplayName, N''))) = N''
            THEN LTRIM(RTRIM(ISNULL(u.FirstName, N'') + N' ' + ISNULL(u.LastName, N'')))
            ELSE u.DisplayName END  AS DisplayName,
       u.Email,
       u.IsActive,
       o.Id                         AS OrgUnitId,
       o.Name                       AS OrgUnitName,
       CAST(hr.EmpNo AS nvarchar(255))         AS EmployeeNumber,
       CAST(hr.EmployeeName AS nvarchar(4000)) AS EmployeeName,
       CAST(hr.Position AS nvarchar(960))      AS Position,
       CAST(hr.Department AS nvarchar(960))    AS Department,
       CAST(hc.HrMatchCount AS int)            AS HrMatchCount
FROM dbo.AspNetUsers u
LEFT JOIN dbo.OrgUnits o ON o.Id = u.OrgUnitId AND o.IsDeleted = 0
OUTER APPLY (
    SELECT TOP (1) e.EmpNo, e.EmployeeName, e.Position, e.Department
    FROM dbo.ku_employee_info e
    WHERE e.EmailAddress = u.Email
    ORDER BY CASE WHEN e.TerminationDate IS NULL THEN 0 ELSE 1 END, e.EffectiveEndDate DESC, e.EmpNo
) hr
OUTER APPLY (
    SELECT COUNT(*) AS HrMatchCount
    FROM dbo.ku_employee_info e
    WHERE e.EmailAddress = u.Email
) hc;";

        private const string UsersWithoutHr = @"-- chatbot.vw_Users (WO-2026-15 RV-1): one row per KUmmand Center account (AspNetUsers), active or not.
-- DisplayName = the account's display name, else first and last name (the portfolio's rule).
-- This database had no dbo.ku_employee_info (the HR mirror) when the view was created: the HR columns
-- are empty and HrMatchCount is 0. A soft-deleted org unit is empty.
CREATE OR ALTER VIEW [chatbot].[vw_Users] AS
SELECT u.Id                         AS UserId,
       u.UserName,
       CASE WHEN LTRIM(RTRIM(ISNULL(u.DisplayName, N''))) = N''
            THEN LTRIM(RTRIM(ISNULL(u.FirstName, N'') + N' ' + ISNULL(u.LastName, N'')))
            ELSE u.DisplayName END  AS DisplayName,
       u.Email,
       u.IsActive,
       o.Id                         AS OrgUnitId,
       o.Name                       AS OrgUnitName,
       CAST(NULL AS nvarchar(255))  AS EmployeeNumber,
       CAST(NULL AS nvarchar(4000)) AS EmployeeName,
       CAST(NULL AS nvarchar(960))  AS Position,
       CAST(NULL AS nvarchar(960))  AS Department,
       CAST(0 AS int)               AS HrMatchCount
FROM dbo.AspNetUsers u
LEFT JOIN dbo.OrgUnits o ON o.Id = u.OrgUnitId AND o.IsDeleted = 0;";
    }
}
