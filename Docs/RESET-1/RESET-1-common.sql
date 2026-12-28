/* =====================================================================================
   RESET-1-common.sql  (RESET-1, 2026-12-23) — included with :r by RESET-1-delete.sql and
   RESET-1-proof.sql. A one-off: not a migration, never part of a deployment.

   The owner's plan of 2026-12-23 (afternoon, replacing gate 2 and the rehearsal): clear the
   workspaces, projects and action items with everything under them, and the files, comments,
   e-mail links and notifications that belong to those records. Everything else stays — users
   (the seven TEST accounts too), roles, permissions and overrides, org units, calendars and
   planning periods, strategy, dashboards with their widgets and assignments, user groups,
   saved layouts, settings, e-mail logs, Hangfire, the chatbot views, the migration history,
   ku_employee_info and CMT_ActionsInbox. The only change to something that stays: the
   dashboards' links to workspaces are removed and their office-workspace pins cleared.

   Defines, for one session only (temporary objects in tempdb, nothing in the database):
     - the mode guard (PRODUCTION only: the database must be exactly ActionsCenter);
     - #reset1_plan   every step, in order: table, what goes (predicate on alias t), the gate-1
                      count where the step is unchanged (information only) and the accepted
                      count (Expected), which RESET-1-counts.sql sets from the recount;
     - #reset1_types  the record types whose files, comments and notifications go;
     - #reset1_mixed  for tables that keep part of their rows: the filter of the part that stays;
     - #reset1_keep   every table of ours that must not change, with that filter;
     - #reset1_fingerprint  row count + SHA-256 of every row (order-independent) per table.
   Needs: sqlcmd variable Mode; run with -I (QUOTED_IDENTIFIER ON); never with USE.
   ===================================================================================== */
:on error exit
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON;
SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET NUMERIC_ROUNDABORT OFF;

/* ---- mode guard ------------------------------------------------------------------- */
DECLARE @mode nvarchar(20) = N'$(Mode)';
DECLARE @db sysname = DB_NAME();
RAISERROR(N'DB %s | RESET-1 mode %s', 0, 1, @db, @mode) WITH NOWAIT;
IF @mode IS NULL OR @mode COLLATE Latin1_General_BIN <> N'PRODUCTION'
    THROW 51000, N'RESET-1: Mode must be PRODUCTION.', 1;
IF @db IS NULL OR @db COLLATE Latin1_General_BIN <> N'ActionsCenter'
    THROW 51002, N'RESET-1: refused: the connection''s database is not ActionsCenter.', 1;
IF @@TRANCOUNT <> 0
    THROW 51003, N'RESET-1: refused: a transaction is already open on this connection.', 1;
GO

/* ---- the plan: what goes, in order ---------------------------------------------------
   Predicate NULL = every row of the table. Action DELETE, or CLEAR_PIN (UPDATE of
   Dashboards.OfficeWorkspaceId to NULL; nothing else of the dashboard changes).
   Children are deleted before their parents; the only kept table that references a table
   emptied here is Dashboards.OfficeWorkspaceId (NO ACTION) — step 3 clears it.
   Gate1 = the count accepted at gate 1 for a step whose rows are unchanged by the new plan
   (NULL where the new plan counts differently). Expected is set by RESET-1-counts.sql.      */
IF OBJECT_ID(N'tempdb..#reset1_plan') IS NOT NULL DROP TABLE #reset1_plan;
CREATE TABLE #reset1_plan (
    Step int NOT NULL PRIMARY KEY,
    TableName sysname COLLATE DATABASE_DEFAULT NOT NULL,
    Action varchar(10) NOT NULL,
    Predicate nvarchar(max) COLLATE DATABASE_DEFAULT NULL,
    Gate1 bigint NULL,
    Expected bigint NULL,
    Note nvarchar(200) COLLATE DATABASE_DEFAULT NOT NULL);
/* the record types whose files, comments and notifications go (RelatedEntityType; the
   application's own names — DocumentEntityTypes, CommentService, the notification writers) */
IF OBJECT_ID(N'tempdb..#reset1_types') IS NOT NULL DROP TABLE #reset1_types;
CREATE TABLE #reset1_types (TableName sysname COLLATE DATABASE_DEFAULT NOT NULL,
                            RelatedEntityType nvarchar(100) COLLATE DATABASE_DEFAULT NOT NULL,
                            PRIMARY KEY (TableName, RelatedEntityType));
INSERT #reset1_types (TableName, RelatedEntityType) VALUES
 (N'Documents', N'ActionItem'), (N'Documents', N'ActionItemSubItem'), (N'Documents', N'ActionItemUpdate'),
 (N'Documents', N'Project'), (N'Documents', N'Milestone'), (N'Documents', N'ProjectRisk'),
 (N'Documents', N'ProjectStatusUpdate'), (N'Documents', N'ProjectDecision'), (N'Documents', N'ProjectMeeting'),
 (N'Comments', N'ActionItem'), (N'Comments', N'Project'), (N'Comments', N'Milestone'), (N'Comments', N'ProjectRisk'),
 (N'AppNotifications', N'ActionItem'), (N'AppNotifications', N'Milestone'), (N'AppNotifications', N'Project'), (N'AppNotifications', N'Workspace');
DECLARE @docTypes nvarchar(400) = N'(' + STUFF((SELECT N', N''' + RelatedEntityType + N'''' FROM #reset1_types WHERE TableName = N'Documents' ORDER BY RelatedEntityType FOR XML PATH('')), 1, 2, N'') + N')';
DECLARE @comTypes nvarchar(400) = N'(' + STUFF((SELECT N', N''' + RelatedEntityType + N'''' FROM #reset1_types WHERE TableName = N'Comments' ORDER BY RelatedEntityType FOR XML PATH('')), 1, 2, N'') + N')';
DECLARE @notTypes nvarchar(400) = N'(' + STUFF((SELECT N', N''' + RelatedEntityType + N'''' FROM #reset1_types WHERE TableName = N'AppNotifications' ORDER BY RelatedEntityType FOR XML PATH('')), 1, 2, N'') + N')';
INSERT #reset1_plan (Step, TableName, Action, Predicate, Gate1, Note) VALUES
 -- A. dashboards off the workspaces (the dashboards, their widgets and assignments stay)
 ( 1, N'DashboardWidgetWorkspaces',  'DELETE', NULL, 0, N'widget links to workspaces'),
 ( 2, N'DashboardWorkspaces',        'DELETE', NULL, 6, N'dashboard links to workspaces'),
 ( 3, N'Dashboards',                 'CLEAR_PIN', N't.OfficeWorkspaceId IS NOT NULL', NULL, N'office-workspace pins cleared, nothing else'),
 -- B. action items and everything under them
 ( 4, N'ActionItemSubItemAssignees', 'DELETE', NULL, 2, N''),
 ( 5, N'ActionItemComments',         'DELETE', NULL, 9, N'action updates'),
 ( 6, N'ActionItemSubItems',         'DELETE', NULL, 3, N''),
 ( 7, N'ActionItemAssignees',        'DELETE', NULL, 122, N''),
 ( 8, N'ActionItemTags',             'DELETE', NULL, 6, N''),
 ( 9, N'ActionItemEscalations',      'DELETE', NULL, 3, N''),
 (10, N'ActionItemWorkflowRequests', 'DELETE', NULL, 8, N''),
 (11, N'ActionItems',                'DELETE', NULL, 105, N'live and soft-deleted'),
 -- C. projects and everything under them
 (12, N'ProjectMeetingActions',      'DELETE', NULL, 10, N''),
 (13, N'ProjectMeetings',            'DELETE', NULL, 2, N''),
 (14, N'ProjectDependencies',        'DELETE', NULL, 25, N''),
 (15, N'ProjectDecisions',           'DELETE', NULL, 19, N''),
 (16, N'ProjectStatusUpdates',       'DELETE', NULL, 7, N''),
 (17, N'ProjectStatusUpdateRequests','DELETE', NULL, 1, N''),
 (18, N'ProjectScheduleChanges',     'DELETE', NULL, 15, N''),
 (19, N'ProjectSnapshots',           'DELETE', NULL, 0, N''),
 (20, N'ProjectApprovalRequests',    'DELETE', NULL, 36, N''),
 (21, N'ProjectRisks',               'DELETE', NULL, 9, N''),
 (22, N'ProjectMembers',             'DELETE', NULL, 20, N''),
 (23, N'ProjectSponsors',            'DELETE', NULL, 78, N''),
 (24, N'Milestones',                 'DELETE', NULL, 39, N''),
 (25, N'Projects',                   'DELETE', NULL, 79, N'live and soft-deleted'),
 -- D. workspaces and their own configuration
 (26, N'Tags',                       'DELETE', NULL, 6, N''),
 (27, N'WorkspaceProjectClassifications', 'DELETE', NULL, 2, N''),
 (28, N'WorkspaceStrategicPlans',    'DELETE', NULL, 2, N'links only; the plans stay'),
 (29, N'WorkspaceStrategicProjectApprovers', 'DELETE', NULL, 5, N''),
 (30, N'WorkspaceProjectManagers',   'DELETE', NULL, 9, N''),
 (31, N'WorkspaceOfficeStaff',       'DELETE', NULL, 1, N''),
 (32, N'WorkspaceMembers',           'DELETE', NULL, 113, N''),
 (33, N'WorkspaceAdmins',            'DELETE', NULL, 7, N''),
 (34, N'Workspaces',                 'DELETE', NULL, 4, N'live and soft-deleted'),
 -- E. rows that belong to the removed records (no foreign key)
 (35, N'Documents',                  'DELETE', N't.RelatedEntityType IN ' + @docTypes, 15, N'files of items, sub-items, updates, projects, milestones, risks, status updates, decisions, meetings'),
 (36, N'Comments',                   'DELETE', N't.RelatedEntityType IN ' + @comTypes, 12, N'comments of items, projects, milestones, risks'),
 (37, N'EmailLinks',                 'DELETE', NULL, 2, N'every e-mail link is to an action item or a project'),
 (38, N'AppNotifications',           'DELETE', N't.RelatedEntityType IN ' + @notTypes, NULL, N'notifications of items, milestones, projects, workspaces');

/* ---- tables that keep part of their rows: the filter of the part that stays ---------- */
IF OBJECT_ID(N'tempdb..#reset1_mixed') IS NOT NULL DROP TABLE #reset1_mixed;
CREATE TABLE #reset1_mixed (
    Label sysname COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY,
    TableName sysname COLLATE DATABASE_DEFAULT NOT NULL,
    KeepFilter nvarchar(max) COLLATE DATABASE_DEFAULT NOT NULL,
    ExcludeCols nvarchar(400) COLLATE DATABASE_DEFAULT NULL);
INSERT #reset1_mixed (Label, TableName, KeepFilter, ExcludeCols) VALUES
 (N'Dashboards (every row, without OfficeWorkspaceId)', N'Dashboards', N'1 = 1', N'OfficeWorkspaceId'),
 (N'Documents (other types: strategy files)',  N'Documents',        N'ISNULL(t.RelatedEntityType, N'''') NOT IN ' + @docTypes, NULL),
 (N'Comments (other types)',                   N'Comments',         N'ISNULL(t.RelatedEntityType, N'''') NOT IN ' + @comTypes, NULL),
 (N'AppNotifications (other types)',           N'AppNotifications', N'ISNULL(t.RelatedEntityType, N'''') NOT IN ' + @notTypes, NULL),
 (N'CMT_ActionsInbox (rows 1, 2, 10, 11)',     N'CMT_ActionsInbox', N't.InboxId IN (1, 2, 10, 11)', NULL);

/* ---- every table of ours that must not change ----------------------------------------
   dbo and HangFireKUmmand base tables; not the other applications' CT_ / AA_ tables or the
   HangFire schema (KU.AlumniAwards); not the tables the plan empties. Mixed tables appear
   with the filter of the part that stays.                                                  */
IF OBJECT_ID(N'tempdb..#reset1_keep') IS NOT NULL DROP TABLE #reset1_keep;
CREATE TABLE #reset1_keep (
    Label sysname COLLATE DATABASE_DEFAULT NOT NULL PRIMARY KEY,
    SchemaName sysname COLLATE DATABASE_DEFAULT NOT NULL,
    TableName sysname COLLATE DATABASE_DEFAULT NOT NULL,
    KeepFilter nvarchar(max) COLLATE DATABASE_DEFAULT NULL,
    ExcludeCols nvarchar(400) COLLATE DATABASE_DEFAULT NULL);
INSERT #reset1_keep (Label, SchemaName, TableName, KeepFilter, ExcludeCols)
SELECT ISNULL(m.Label, s.name + N'.' + tb.name), s.name, tb.name, m.KeepFilter, m.ExcludeCols
  FROM sys.tables tb
  JOIN sys.schemas s ON s.schema_id = tb.schema_id
  LEFT JOIN #reset1_mixed m ON m.TableName = tb.name AND s.name = N'dbo'
 WHERE tb.is_ms_shipped = 0
   AND (s.name = N'HangFireKUmmand'
        OR (s.name = N'dbo' AND tb.name NOT LIKE N'CT[_]%' AND tb.name NOT LIKE N'AA[_]%'))
   AND NOT (s.name = N'dbo'
            AND tb.name IN (SELECT TableName FROM #reset1_plan)
            AND tb.name NOT IN (SELECT TableName FROM #reset1_mixed));

/* every table the plan names must exist, and every mixed table must have its keep filter */
IF EXISTS (SELECT 1 FROM #reset1_plan p WHERE OBJECT_ID(N'dbo.' + QUOTENAME(p.TableName), N'U') IS NULL)
    THROW 51010, N'RESET-1: a table named in the plan does not exist here; the schema differs from the plan.', 1;
IF EXISTS (SELECT 1 FROM #reset1_plan p WHERE p.Predicate IS NOT NULL
                                          AND p.TableName NOT IN (SELECT TableName FROM #reset1_mixed))
    THROW 51011, N'RESET-1: a partly changed table has no keep filter.', 1;
IF EXISTS (SELECT 1 FROM #reset1_mixed m WHERE OBJECT_ID(N'dbo.' + QUOTENAME(m.TableName), N'U') IS NULL)
    THROW 51012, N'RESET-1: a kept table named in the keep list does not exist here.', 1;
GO

/* ---- fingerprints ----------------------------------------------------------------------
   For each table: the row count and one SHA-256 over the sorted SHA-256 of every row's
   columns as JSON (all columns but ExcludeCols, NULLs included). Order-independent.
   @scope 'ours'  = #reset1_keep (with the keep filters);
          'whole' = every table of ours (dbo without CT_ / AA_, and HangFireKUmmand), whole
                    tables, no filter, no column left out — the plan's tables too.          */
IF OBJECT_ID(N'tempdb..#reset1_fp') IS NOT NULL DROP TABLE #reset1_fp;
CREATE TABLE #reset1_fp (
    Phase varchar(20) NOT NULL,
    Label sysname COLLATE DATABASE_DEFAULT NOT NULL,
    Category varchar(10) NOT NULL,
    RowsCounted bigint NOT NULL,
    Fingerprint char(64) NOT NULL,
    PRIMARY KEY (Phase, Label));
GO
IF OBJECT_ID(N'tempdb..#reset1_fingerprint') IS NOT NULL DROP PROCEDURE #reset1_fingerprint;
GO
CREATE PROCEDURE #reset1_fingerprint @phase varchar(20), @scope varchar(10) = 'ours'
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @list TABLE (Label sysname, Category varchar(10), SchemaName sysname, TableName sysname,
                         KeepFilter nvarchar(max), ExcludeCols nvarchar(400));
    IF @scope = 'whole'
        INSERT @list
        SELECT s.name + N'.' + tb.name,
               CASE WHEN s.name = N'dbo' AND tb.name IN (SELECT TableName FROM #reset1_plan)
                         AND tb.name NOT IN (SELECT TableName FROM #reset1_mixed) THEN 'emptied'
                    WHEN s.name = N'dbo' AND tb.name IN (SELECT TableName FROM #reset1_plan) THEN 'partly'
                    ELSE 'stays' END,
               s.name, tb.name, NULL, NULL
          FROM sys.tables tb JOIN sys.schemas s ON s.schema_id = tb.schema_id
         WHERE tb.is_ms_shipped = 0
           AND (s.name = N'HangFireKUmmand'
                OR (s.name = N'dbo' AND tb.name NOT LIKE N'CT[_]%' AND tb.name NOT LIKE N'AA[_]%'));
    ELSE
        INSERT @list SELECT Label, 'ours', SchemaName, TableName, KeepFilter, ExcludeCols FROM #reset1_keep;

    DECLARE @label sysname, @cat varchar(10), @schema sysname, @table sysname, @filter nvarchar(max),
            @excl nvarchar(400), @cols nvarchar(max), @sql nvarchar(max), @n bigint, @h char(64);
    DECLARE c CURSOR LOCAL FAST_FORWARD FOR
        SELECT Label, Category, SchemaName, TableName, KeepFilter, ExcludeCols FROM @list ORDER BY Label;
    OPEN c;
    FETCH NEXT FROM c INTO @label, @cat, @schema, @table, @filter, @excl;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @cols = STUFF((
            SELECT N', ' + CASE WHEN TYPE_NAME(col.system_type_id) IN (N'geography', N'geometry', N'hierarchyid')
                                THEN N'CAST(t.' + QUOTENAME(col.name) + N' AS varbinary(max))'
                                WHEN TYPE_NAME(col.system_type_id) = N'sql_variant'
                                THEN N'CAST(t.' + QUOTENAME(col.name) + N' AS nvarchar(max))'
                                ELSE N't.' + QUOTENAME(col.name) END
                         + N' AS ' + QUOTENAME(N'c' + CAST(col.column_id AS nvarchar(10)))
              FROM sys.columns col
             WHERE col.object_id = OBJECT_ID(QUOTENAME(@schema) + N'.' + QUOTENAME(@table))
               AND CHARINDEX(N',' + col.name + N',', N',' + ISNULL(@excl, N'') + N',') = 0
             ORDER BY col.column_id
               FOR XML PATH('')), 1, 2, N'');
        SET @sql = N'WITH r AS (SELECT CONVERT(char(64), HASHBYTES(''SHA2_256'', (SELECT ' + @cols
                 + N' FOR JSON PATH, WITHOUT_ARRAY_WRAPPER, INCLUDE_NULL_VALUES)), 2) AS h FROM '
                 + QUOTENAME(@schema) + N'.' + QUOTENAME(@table) + N' AS t'
                 + CASE WHEN @filter IS NULL THEN N'' ELSE N' WHERE ' + @filter END + N') '
                 + N'SELECT @n = (SELECT COUNT_BIG(*) FROM r), '
                 + N'@h = CONVERT(char(64), HASHBYTES(''SHA2_256'', ISNULL(CAST((SELECT h AS [text()] FROM r ORDER BY h FOR XML PATH('''')) AS varchar(max)), '''')), 2);';
        SELECT @n = NULL, @h = NULL;   /* a table that cannot be read leaves NULL, and the NOT NULL insert below stops the run */
        EXEC sys.sp_executesql @sql, N'@n bigint OUTPUT, @h char(64) OUTPUT', @n = @n OUTPUT, @h = @h OUTPUT;
        INSERT #reset1_fp (Phase, Label, Category, RowsCounted, Fingerprint) VALUES (@phase, @label, @cat, @n, @h);
        FETCH NEXT FROM c INTO @label, @cat, @schema, @table, @filter, @excl;
    END
    CLOSE c; DEALLOCATE c;

    /* the schema: tables, columns, indexes, keys, constraints, views, schemas, database properties */
    DECLARE @s nvarchar(max) = (
        SELECT
          (SELECT s.name AS s, o.name AS o, o.type AS t, c.column_id AS i, c.name AS c, TYPE_NAME(c.user_type_id) AS ty,
                  c.max_length AS ml, c.precision AS p, c.scale AS sc, c.is_nullable AS nu, c.is_identity AS id,
                  c.collation_name AS co, OBJECT_DEFINITION(c.default_object_id) AS df
             FROM sys.objects o JOIN sys.schemas s ON s.schema_id = o.schema_id
             LEFT JOIN sys.columns c ON c.object_id = o.object_id
            WHERE o.is_ms_shipped = 0 ORDER BY s.name, o.name, o.type, c.column_id FOR JSON PATH) AS objects,
          (SELECT OBJECT_SCHEMA_NAME(ix.object_id) AS s, OBJECT_NAME(ix.object_id) AS o, ix.name AS n, ix.type AS t,
                  ix.is_unique AS u, ix.filter_definition AS f, ic.key_ordinal AS k, ic.is_included_column AS inc,
                  COL_NAME(ic.object_id, ic.column_id) AS c
             FROM sys.indexes ix JOIN sys.objects o ON o.object_id = ix.object_id
             LEFT JOIN sys.index_columns ic ON ic.object_id = ix.object_id AND ic.index_id = ix.index_id
            WHERE o.is_ms_shipped = 0 ORDER BY 1, 2, 3, ic.key_ordinal, 9 FOR JSON PATH) AS indexes,
          (SELECT fk.name AS n, OBJECT_NAME(fk.parent_object_id) AS p, OBJECT_NAME(fk.referenced_object_id) AS r,
                  fk.delete_referential_action AS d, fk.is_disabled AS x, fk.is_not_trusted AS nt
             FROM sys.foreign_keys fk ORDER BY fk.name FOR JSON PATH) AS fks,
          (SELECT OBJECT_SCHEMA_NAME(m.object_id) AS s, OBJECT_NAME(m.object_id) AS o, m.definition AS d
             FROM sys.sql_modules m ORDER BY 1, 2 FOR JSON PATH) AS modules,
          (SELECT name AS n FROM sys.schemas ORDER BY name FOR JSON PATH) AS schemas,
          (SELECT name AS n, CONVERT(nvarchar(4000), value) AS v FROM sys.extended_properties WHERE class = 0 ORDER BY name FOR JSON PATH) AS dbprops
        FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    INSERT #reset1_fp (Phase, Label, Category, RowsCounted, Fingerprint)
    VALUES (@phase, N'(schema)', 'schema', 0, CONVERT(char(64), HASHBYTES('SHA2_256', @s), 2));
END
GO
