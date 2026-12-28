/* =====================================================================================
   RESET-1-proof.sql  (RESET-1, 2026-12-23) — read-only evidence; the recount before the
   delete and the result after it. Writes nothing (everything inside a transaction that is
   rolled back; only temporary objects). Run only through Invoke-Reset1.ps1.
   sqlcmd variables: Mode (PRODUCTION — same guard as the delete), Phase (a label).
   Shows:
     P1 the database, recovery model, time;
     P2 the row count of every table, by category;
     P3 the plan: rows each step would change now, the gate-1 count and the accepted count,
        and one line of the counts found, for RESET-1-counts.sql;
     P3b the record types in Documents, Comments and AppNotifications, and which go;
     P3c the dashboards that lose a workspace link or their office pin;
     P4 fingerprints of every table of ours that stays (the guard's list; the other
        applications' tables are counted in P2 only, never read);
     P5 references from the rows that stay to records that exist nowhere (columns without a
        foreign key), per column;
     P6 DBCC CHECKCONSTRAINTS (foreign key and check constraint violations; none expected);
     P7 CMT_ActionsInbox: rows 1, 2, 10, 11 and how many rows the committees system holds;
     P8 the next codes the application would give (ACT-, PRJ-<year>-, MS-<year>-).
   ===================================================================================== */
:on error exit
:r RESET-1-common.sql
:r RESET-1-counts.sql

BEGIN TRANSACTION;
DECLARE @db sysname = DB_NAME(), @phase nvarchar(40) = N'$(Phase)';

/* P1 */
RAISERROR(N'DB %s | P1 identity', 0, 1, @db) WITH NOWAIT;
SELECT N'P1' AS Part, @db AS DatabaseName, @phase AS Phase, N'$(Mode)' AS Mode,
       DATABASEPROPERTYEX(@db, 'Recovery') AS RecoveryModel,
       CONVERT(varchar(23), SYSUTCDATETIME(), 121) AS AtUtc;

/* P2 */
RAISERROR(N'DB %s | P2 row counts', 0, 1, @db) WITH NOWAIT;
DECLARE @counts TABLE (SchemaName sysname, TableName sysname, Category varchar(12), RowsNow bigint);
DECLARE @s sysname, @t sysname, @sql nvarchar(max), @n bigint;
DECLARE tc CURSOR LOCAL FAST_FORWARD FOR
    SELECT s.name, tb.name FROM sys.tables tb JOIN sys.schemas s ON s.schema_id = tb.schema_id
     WHERE tb.is_ms_shipped = 0 ORDER BY s.name, tb.name;
OPEN tc; FETCH NEXT FROM tc INTO @s, @t;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @n = COUNT_BIG(*) FROM ' + QUOTENAME(@s) + N'.' + QUOTENAME(@t);
    EXEC sys.sp_executesql @sql, N'@n bigint OUTPUT', @n = @n OUTPUT;
    INSERT @counts VALUES (@s, @t,
        CASE WHEN @s = N'dbo' AND @t IN (SELECT TableName FROM #reset1_plan)
                  AND @t NOT IN (SELECT TableName FROM #reset1_mixed) THEN 'emptied'
             WHEN @s = N'dbo' AND @t IN (SELECT TableName FROM #reset1_plan) THEN 'partly'
             WHEN EXISTS (SELECT 1 FROM #reset1_keep k WHERE k.SchemaName = @s AND k.TableName = @t) THEN 'stays'
             ELSE 'other app' END, @n);
    FETCH NEXT FROM tc INTO @s, @t;
END
CLOSE tc; DEALLOCATE tc;
SELECT N'P2' AS Part, Category, SchemaName + N'.' + TableName AS TableName, RowsNow FROM @counts ORDER BY Category, SchemaName, TableName;
SELECT N'P2 totals' AS Part, Category, COUNT(*) AS Tables, SUM(RowsNow) AS RowsNow FROM @counts GROUP BY Category ORDER BY Category;

/* P3 */
RAISERROR(N'DB %s | P3 the plan', 0, 1, @db) WITH NOWAIT;
DECLARE @plan TABLE (Step int, TableName sysname, Action varchar(10), Gate1 bigint, Expected bigint, FoundNow bigint);
DECLARE @st int, @pr nvarchar(max), @ac varchar(10), @g1 bigint, @ex bigint;
DECLARE pc CURSOR LOCAL FAST_FORWARD FOR SELECT Step, TableName, Action, Predicate, Gate1, Expected FROM #reset1_plan ORDER BY Step;
OPEN pc; FETCH NEXT FROM pc INTO @st, @t, @ac, @pr, @g1, @ex;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @n = COUNT_BIG(*) FROM dbo.' + QUOTENAME(@t) + N' AS t' + CASE WHEN @pr IS NULL THEN N'' ELSE N' WHERE ' + @pr END;
    EXEC sys.sp_executesql @sql, N'@n bigint OUTPUT', @n = @n OUTPUT;
    INSERT @plan VALUES (@st, @t, @ac, @g1, @ex, @n);
    FETCH NEXT FROM pc INTO @st, @t, @ac, @pr, @g1, @ex;
END
CLOSE pc; DEALLOCATE pc;
SELECT N'P3' AS Part, Step, TableName, Action, Gate1, Expected, FoundNow,
       CASE WHEN Gate1 IS NULL THEN '' WHEN Gate1 = FoundNow THEN 'as gate 1' ELSE 'not as gate 1' END AS SinceGate1
  FROM @plan ORDER BY Step;
SELECT N'P3 totals' AS Part, Action, SUM(Expected) AS Expected, SUM(FoundNow) AS FoundNow FROM @plan GROUP BY Action;
/* nvarchar(4000), not max: sqlcmd cuts max values at 256 characters */
SELECT N'P3 counts' AS Part,
       CAST(STUFF((SELECT N', (' + CAST(Step AS nvarchar(10)) + N', ' + CAST(FoundNow AS nvarchar(20)) + N')'
                     FROM @plan ORDER BY Step FOR XML PATH('')), 1, 2, N'') AS nvarchar(4000)) AS StepAndCountFound;

/* P3b */
RAISERROR(N'DB %s | P3b record types of files, comments and notifications', 0, 1, @db) WITH NOWAIT;
SELECT N'P3b' AS Part, x.TableName, ISNULL(x.RelatedEntityType, N'(none)') AS RelatedEntityType, x.RowsNow,
       CASE WHEN EXISTS (SELECT 1 FROM #reset1_types y WHERE y.TableName = x.TableName AND y.RelatedEntityType = x.RelatedEntityType)
            THEN 'goes' ELSE 'stays' END AS Fate
  FROM (SELECT N'Documents' AS TableName, RelatedEntityType, COUNT_BIG(*) AS RowsNow FROM dbo.Documents GROUP BY RelatedEntityType
        UNION ALL
        SELECT N'Comments', RelatedEntityType, COUNT_BIG(*) FROM dbo.Comments GROUP BY RelatedEntityType
        UNION ALL
        SELECT N'AppNotifications', RelatedEntityType, COUNT_BIG(*) FROM dbo.AppNotifications GROUP BY RelatedEntityType) x
 ORDER BY x.TableName, Fate, x.RelatedEntityType;

/* P3c */
RAISERROR(N'DB %s | P3c dashboards that lose a workspace link or their office pin', 0, 1, @db) WITH NOWAIT;
SELECT N'P3c' AS Part, d.Id, d.Name, d.IsSystem, d.IsActive, d.IsDeleted,
       CASE WHEN d.OfficeWorkspaceId IS NULL THEN 0 ELSE 1 END AS Pinned,
       (SELECT COUNT(*) FROM dbo.DashboardWorkspaces l WHERE l.DashboardId = d.Id) AS WorkspaceLinks,
       (SELECT COUNT(*) FROM dbo.DashboardWidgetWorkspaces l JOIN dbo.DashboardWidgets w ON w.Id = l.DashboardWidgetId WHERE w.DashboardId = d.Id) AS WidgetWorkspaceLinks
  FROM dbo.Dashboards d
 WHERE d.OfficeWorkspaceId IS NOT NULL
    OR EXISTS (SELECT 1 FROM dbo.DashboardWorkspaces l WHERE l.DashboardId = d.Id)
    OR EXISTS (SELECT 1 FROM dbo.DashboardWidgetWorkspaces l JOIN dbo.DashboardWidgets w ON w.Id = l.DashboardWidgetId WHERE w.DashboardId = d.Id)
 ORDER BY d.Name;

/* P4 */
RAISERROR(N'DB %s | P4 fingerprints', 0, 1, @db) WITH NOWAIT;
EXEC #reset1_fingerprint @phase = 'proof', @scope = 'ours';
SELECT N'P4' AS Part, Category, Label, RowsCounted, Fingerprint FROM #reset1_fp WHERE Phase = 'proof' ORDER BY Category DESC, Label;

/* P5 */
RAISERROR(N'DB %s | P5 references to records that exist nowhere', 0, 1, @db) WITH NOWAIT;
CREATE TABLE #ids (Id uniqueidentifier NOT NULL);
CREATE TABLE #strids (Id nvarchar(450) COLLATE DATABASE_DEFAULT NOT NULL);
DECLARE ic CURSOR LOCAL FAST_FORWARD FOR
    SELECT s.name, tb.name FROM sys.tables tb JOIN sys.schemas s ON s.schema_id = tb.schema_id
      JOIN sys.columns c ON c.object_id = tb.object_id AND c.name = N'Id' AND TYPE_NAME(c.system_type_id) = N'uniqueidentifier'
     WHERE tb.is_ms_shipped = 0 AND s.name = N'dbo' AND tb.name NOT LIKE N'CT[_]%' AND tb.name NOT LIKE N'AA[_]%';
OPEN ic; FETCH NEXT FROM ic INTO @s, @t;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'INSERT #ids (Id) SELECT Id FROM ' + QUOTENAME(@s) + N'.' + QUOTENAME(@t);
    EXEC sys.sp_executesql @sql;
    FETCH NEXT FROM ic INTO @s, @t;
END
CLOSE ic; DEALLOCATE ic;
CREATE INDEX IX_ids ON #ids (Id);
INSERT #strids (Id) SELECT Id FROM dbo.AspNetUsers;
INSERT #strids (Id) SELECT Id FROM dbo.AspNetRoles;
INSERT #strids (Id) VALUES (N'*');
INSERT #strids (Id) SELECT DISTINCT CONVERT(nvarchar(36), Id) FROM #ids;
CREATE INDEX IX_strids ON #strids (Id);

DECLARE @refs TABLE (Label sysname, ColumnName sysname, Kind varchar(10), Unresolved bigint);
DECLARE @label sysname, @filter nvarchar(max), @col sysname, @kind varchar(10);
DECLARE rc CURSOR LOCAL FAST_FORWARD FOR
    SELECT k.Label, k.SchemaName, k.TableName, k.KeepFilter, c.name,
           CASE WHEN TYPE_NAME(c.system_type_id) = N'uniqueidentifier' THEN 'guid' ELSE 'text id' END
      FROM #reset1_keep k
      JOIN sys.columns c ON c.object_id = OBJECT_ID(QUOTENAME(k.SchemaName) + N'.' + QUOTENAME(k.TableName))
     WHERE k.SchemaName = N'dbo' AND k.TableName NOT IN (N'ku_employee_info', N'__EFMigrationsHistory', N'CMT_ActionsInbox')
       AND (   (TYPE_NAME(c.system_type_id) = N'uniqueidentifier'
                AND NOT EXISTS (SELECT 1 FROM sys.index_columns x JOIN sys.indexes i ON i.object_id = x.object_id AND i.index_id = x.index_id
                                 WHERE i.is_primary_key = 1 AND x.object_id = c.object_id AND x.column_id = c.column_id)
                AND NOT EXISTS (SELECT 1 FROM sys.foreign_key_columns f WHERE f.parent_object_id = c.object_id AND f.parent_column_id = c.column_id))
            OR (TYPE_NAME(c.system_type_id) IN (N'nvarchar', N'varchar') AND c.max_length BETWEEN 72 AND 900
                AND (c.name LIKE N'%UserId' OR c.name LIKE N'%By' OR c.name LIKE N'%ById' OR c.name = N'TargetId')
                AND NOT EXISTS (SELECT 1 FROM sys.foreign_key_columns f WHERE f.parent_object_id = c.object_id AND f.parent_column_id = c.column_id)))
     ORDER BY k.Label, c.column_id;
OPEN rc; FETCH NEXT FROM rc INTO @label, @s, @t, @filter, @col, @kind;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @n = COUNT_BIG(*) FROM ' + QUOTENAME(@s) + N'.' + QUOTENAME(@t) + N' AS t WHERE t.' + QUOTENAME(@col) + N' IS NOT NULL'
             + CASE WHEN @kind = 'guid'
                    THEN N' AND NOT EXISTS (SELECT 1 FROM #ids i WHERE i.Id = t.' + QUOTENAME(@col) + N')'
                    ELSE N' AND t.' + QUOTENAME(@col) + N' <> N'''' AND NOT EXISTS (SELECT 1 FROM #strids i WHERE i.Id = t.' + QUOTENAME(@col) + N')' END
             + CASE WHEN @filter IS NULL THEN N'' ELSE N' AND (' + @filter + N')' END;
    EXEC sys.sp_executesql @sql, N'@n bigint OUTPUT', @n = @n OUTPUT;
    INSERT @refs VALUES (@label, @col, @kind, @n);
    FETCH NEXT FROM rc INTO @label, @s, @t, @filter, @col, @kind;
END
CLOSE rc; DEALLOCATE rc;
SELECT N'P5' AS Part, Label, ColumnName, Kind, Unresolved FROM @refs ORDER BY Label, ColumnName;

/* P6 */
RAISERROR(N'DB %s | P6 DBCC CHECKCONSTRAINTS', 0, 1, @db) WITH NOWAIT;
DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS, NO_INFOMSGS;
SELECT N'P6' AS Part, N'DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS ran; any violation is listed just above this line' AS Result;

/* P7 */
RAISERROR(N'DB %s | P7 CMT_ActionsInbox', 0, 1, @db) WITH NOWAIT;
SELECT N'P7' AS Part, InboxId, IsRead, CONVERT(varchar(23), ReadDate, 121) AS ReadDate,
       CASE WHEN Notes LIKE N'%KUMMAND%' THEN 1 ELSE 0 END AS HasKummandLine
  FROM dbo.CMT_ActionsInbox WHERE InboxId IN (1, 2, 10, 11) ORDER BY InboxId;
SELECT N'P7 totals' AS Part, COUNT_BIG(*) AS RowsAll, SUM(CASE WHEN InboxId > 11 THEN 1 ELSE 0 END) AS RowsAbove11,
       MAX(InboxId) AS HighestInboxId FROM dbo.CMT_ActionsInbox;

/* P8 — as the application numbers them (ActionItemService: all rows + 1; ProjectService:
   rows coded PRJ-<UTC year>- + 1; MilestoneCodes: the highest MS-<UTC year>- number + 1) */
RAISERROR(N'DB %s | P8 the next codes', 0, 1, @db) WITH NOWAIT;
DECLARE @year nvarchar(4) = CAST(YEAR(SYSUTCDATETIME()) AS nvarchar(4));
DECLARE @prj nvarchar(20) = N'PRJ-' + @year + N'-', @ms nvarchar(20) = N'MS-' + @year + N'-';
SELECT N'P8' AS Part, v.Item, v.Basis, v.NextCode FROM (VALUES
  (1, N'action item', CONCAT(N'ActionItems rows (deleted included): ', (SELECT COUNT_BIG(*) FROM dbo.ActionItems)),
      N'ACT-' + FORMAT((SELECT COUNT_BIG(*) FROM dbo.ActionItems) + 1, '000', 'en-US')),
  (2, N'project', CONCAT(N'Projects coded ', @prj, N'… (deleted included): ', (SELECT COUNT_BIG(*) FROM dbo.Projects WHERE ProjectCode LIKE @prj + N'%')),
      @prj + FORMAT((SELECT COUNT_BIG(*) FROM dbo.Projects WHERE ProjectCode LIKE @prj + N'%') + 1, '000', 'en-US')),
  (3, N'milestone', CONCAT(N'highest ', @ms, N'… number (deleted included): ',
                           ISNULL((SELECT MAX(ISNULL(TRY_CAST(SUBSTRING(MilestoneCode, LEN(@ms) + 1, 50) AS int), 0)) FROM dbo.Milestones WHERE MilestoneCode LIKE @ms + N'%'), 0)),
      @ms + FORMAT(ISNULL((SELECT MAX(ISNULL(TRY_CAST(SUBSTRING(MilestoneCode, LEN(@ms) + 1, 50) AS int), 0)) FROM dbo.Milestones WHERE MilestoneCode LIKE @ms + N'%'), 0) + 1, '000', 'en-US'))
  ) v(N, Item, Basis, NextCode) ORDER BY v.N;

ROLLBACK TRANSACTION;
RAISERROR(N'DB %s | proof done (read-only; rolled back)', 0, 1, @db) WITH NOWAIT;
GO
