/* =====================================================================================
   RESET-1-delete.sql  (RESET-1, 2026-12-23) — the one-time clean-up of ActionsCenter.
   The owner's explicit decision; overrides the "never hard delete" rule for this one run.
   NOT a migration, never part of a deployment. Run only through Invoke-Reset1.ps1.

   sqlcmd variables:
     Mode     PRODUCTION (the only mode; the database must be exactly ActionsCenter)
     Finish   ROLLBACK — the dry run: the whole delete, every check, then ROLLBACK
              COMMIT   — the same, then COMMIT
     Confirm  ROLLBACK: DRY RUN RESET-1 IN ActionsCenter
              COMMIT:   DELETE FOR GOOD IN ActionsCenter
   The connection's initial catalogue is ActionsCenter; there is no USE anywhere.
   The accepted count of every step comes from RESET-1-counts.sql (the recount); the dry run
   and the commit run use the same files.

   One transaction (XACT_ABORT ON). It ends in COMMIT only if Finish is COMMIT with its phrase
   and:
     - no HangFireKUmmand server reported in the last 5 minutes;
     - every step finds and changes exactly its accepted number of rows;
     - every table that stays has the same row count and fingerprint just before the first
       step and just before the end (Dashboards without OfficeWorkspaceId; the mixed tables'
       kept parts);
     - the emptied tables are empty, no office pin is left, every remaining row of a partly
       emptied table lies in its kept part, and the schema fingerprint is unchanged.
   Anything else: THROW, everything rolled back, nothing deleted. A second run finds the
   counts changed (0 workspaces) and refuses.
   Before the transaction and after it ends, every table of ours is counted and fingerprinted
   whole: after the dry run every table must be exactly as it was.
   ===================================================================================== */
:on error exit
:r RESET-1-common.sql
:r RESET-1-counts.sql

/* ---- confirmation ------------------------------------------------------------------- */
DECLARE @finish nvarchar(20) = N'$(Finish)', @confirm nvarchar(200) = N'$(Confirm)';
DECLARE @wanted nvarchar(200) = CASE @finish COLLATE Latin1_General_BIN
        WHEN N'ROLLBACK' THEN N'DRY RUN RESET-1 IN ActionsCenter'
        WHEN N'COMMIT'   THEN N'DELETE FOR GOOD IN ActionsCenter' END;
IF @wanted IS NULL OR @confirm IS NULL OR @confirm COLLATE Latin1_General_BIN <> @wanted
    THROW 51020, N'RESET-1: Finish must be ROLLBACK or COMMIT, with its confirmation phrase; nothing done.', 1;
IF EXISTS (SELECT 1 FROM #reset1_plan WHERE Expected IS NULL)
    THROW 51013, N'RESET-1: a step has no accepted count (RESET-1-counts.sql); nothing done.', 1;
GO

/* ---- step helper: prints DB_NAME() before each step, checks it did not change --------- */
IF OBJECT_ID(N'tempdb..#reset1_done') IS NOT NULL DROP TABLE #reset1_done;
CREATE TABLE #reset1_done (Step int PRIMARY KEY, TableName sysname COLLATE DATABASE_DEFAULT, Action varchar(10),
                           Expected bigint, Changed bigint, DoneAt datetime2(3));
GO
IF OBJECT_ID(N'tempdb..#reset1_run') IS NOT NULL DROP PROCEDURE #reset1_run;
GO
CREATE PROCEDURE #reset1_run @step int, @db sysname
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @table sysname, @action varchar(10), @pred nvarchar(max), @expected bigint, @sql nvarchar(max), @rc bigint;
    SELECT @table = TableName, @action = Action, @pred = Predicate, @expected = Expected FROM #reset1_plan WHERE Step = @step;
    IF DB_NAME() COLLATE Latin1_General_BIN <> @db
        THROW 51030, N'RESET-1: the connection''s database changed; stopping.', 1;
    DECLARE @dbnow sysname = DB_NAME();
    RAISERROR(N'DB %s | step %d: %s %s (expected %I64d)', 0, 1, @dbnow, @step, @action, @table, @expected) WITH NOWAIT;
    IF @action = 'DELETE'
        SET @sql = N'DELETE t FROM dbo.' + QUOTENAME(@table) + N' AS t'
                 + CASE WHEN @pred IS NULL THEN N'' ELSE N' WHERE ' + @pred END + N'; SET @rc = @@ROWCOUNT;';
    ELSE IF @action = 'CLEAR_PIN'
        SET @sql = N'UPDATE t SET t.OfficeWorkspaceId = NULL FROM dbo.' + QUOTENAME(@table) + N' AS t WHERE ' + @pred + N'; SET @rc = @@ROWCOUNT;';
    ELSE
        THROW 51031, N'RESET-1: unknown action in the plan.', 1;
    EXEC sys.sp_executesql @sql, N'@rc bigint OUTPUT', @rc = @rc OUTPUT;
    INSERT #reset1_done VALUES (@step, @table, @action, @expected, @rc, SYSUTCDATETIME());
    IF @rc <> @expected
    BEGIN
        DECLARE @msg nvarchar(400) = CONCAT(N'RESET-1: step ', @step, N' (', @table, N') changed ', @rc,
                                            N' rows, the accepted count is ', @expected, N'. Rolled back; nothing deleted.');
        THROW 51032, @msg, 1;
    END
END
GO

/* ---- every table of ours, whole, before the transaction ------------------------------ */
DECLARE @db sysname = DB_NAME();
RAISERROR(N'DB %s | every table of ours, whole, before the transaction', 0, 1, @db) WITH NOWAIT;
EXEC #reset1_fingerprint @phase = 'outside-before', @scope = 'whole';
GO

/* =====================================================================================
   The transaction.
   ===================================================================================== */
DECLARE @db sysname = DB_NAME();
DECLARE @mode nvarchar(20) = N'$(Mode)', @finish nvarchar(20) = N'$(Finish)';
DECLARE @startUtc varchar(23) = CONVERT(varchar(23), SYSUTCDATETIME(), 121);
RAISERROR(N'DB %s | RESET-1 %s, finish %s: start %s UTC', 0, 1, @db, @mode, @finish, @startUtc) WITH NOWAIT;
SELECT @startUtc AS StartedUtc, @db AS DatabaseName, @mode AS Mode, @finish AS Finish;

SET LOCK_TIMEOUT 30000;
BEGIN TRANSACTION;

/* 1. exclusive locks on every table the plan changes, held to the end */
DECLARE @t sysname, @sql nvarchar(max), @dummy int;
DECLARE lk CURSOR LOCAL FAST_FORWARD FOR SELECT DISTINCT TableName FROM #reset1_plan ORDER BY TableName;
OPEN lk; FETCH NEXT FROM lk INTO @t;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @d = COUNT(*) FROM dbo.' + QUOTENAME(@t) + N' WITH (TABLOCKX, HOLDLOCK);';
    EXEC sys.sp_executesql @sql, N'@d int OUTPUT', @d = @dummy OUTPUT;
    FETCH NEXT FROM lk INTO @t;
END
CLOSE lk; DEALLOCATE lk;
RAISERROR(N'DB %s | locks taken', 0, 1, @db) WITH NOWAIT;

/* 2. no Hangfire server of ours may be running */
IF OBJECT_ID(N'HangFireKUmmand.Server', N'U') IS NOT NULL
   AND EXISTS (SELECT 1 FROM HangFireKUmmand.[Server] WHERE LastHeartbeat > DATEADD(MINUTE, -5, GETUTCDATE()))
    THROW 51040, N'RESET-1: a HangFireKUmmand server reported in the last 5 minutes; an API is running. Nothing deleted.', 1;

/* 3. fingerprint of everything that stays, before */
RAISERROR(N'DB %s | fingerprints of what stays, before the steps', 0, 1, @db) WITH NOWAIT;
EXEC #reset1_fingerprint @phase = 'before';

/* 4. the counts of every step, all at once, before changing anything */
IF OBJECT_ID(N'tempdb..#reset1_pre') IS NOT NULL DROP TABLE #reset1_pre;
CREATE TABLE #reset1_pre (Step int PRIMARY KEY, Found bigint);
DECLARE @s int, @tb sysname, @pr nvarchar(max), @n bigint;
DECLARE pc CURSOR LOCAL FAST_FORWARD FOR SELECT Step, TableName, Predicate FROM #reset1_plan ORDER BY Step;
OPEN pc; FETCH NEXT FROM pc INTO @s, @tb, @pr;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @n = COUNT_BIG(*) FROM dbo.' + QUOTENAME(@tb) + N' AS t' + CASE WHEN @pr IS NULL THEN N'' ELSE N' WHERE ' + @pr END;
    EXEC sys.sp_executesql @sql, N'@n bigint OUTPUT', @n = @n OUTPUT;
    INSERT #reset1_pre VALUES (@s, @n);
    FETCH NEXT FROM pc INTO @s, @tb, @pr;
END
CLOSE pc; DEALLOCATE pc;
SELECT p.Step, p.TableName, p.Action, p.Gate1, p.Expected, r.Found,
       CASE WHEN r.Found = p.Expected THEN 'ok' ELSE 'DIFFERS' END AS [Check]
  FROM #reset1_plan p JOIN #reset1_pre r ON r.Step = p.Step ORDER BY p.Step;
/* no two steps of the plan touch the same rows */
IF EXISTS (SELECT 1 FROM #reset1_plan p JOIN #reset1_pre r ON r.Step = p.Step WHERE r.Found <> p.Expected)
    THROW 51041, N'RESET-1: the rows found differ from the accepted counts (listed above). Rolled back; nothing deleted.', 1;

/* 5. the steps */
DECLARE @step int = 1;
WHILE @step <= (SELECT MAX(Step) FROM #reset1_plan)
BEGIN
    EXEC #reset1_run @step = @step, @db = @db;
    SET @step += 1;
END

/* 6. after: emptied tables empty, no pin left, nothing outside the kept parts */
RAISERROR(N'DB %s | checks after the steps', 0, 1, @db) WITH NOWAIT;
IF OBJECT_ID(N'tempdb..#reset1_post') IS NOT NULL DROP TABLE #reset1_post;
CREATE TABLE #reset1_post (Item nvarchar(200) COLLATE DATABASE_DEFAULT PRIMARY KEY, Value bigint, Wanted bigint);
DECLARE pe CURSOR LOCAL FAST_FORWARD FOR
    SELECT DISTINCT TableName FROM #reset1_plan WHERE TableName NOT IN (SELECT TableName FROM #reset1_mixed);
OPEN pe; FETCH NEXT FROM pe INTO @tb;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @n = COUNT_BIG(*) FROM dbo.' + QUOTENAME(@tb);
    EXEC sys.sp_executesql @sql, N'@n bigint OUTPUT', @n = @n OUTPUT;
    INSERT #reset1_post VALUES (N'rows left in ' + @tb, @n, 0);
    FETCH NEXT FROM pe INTO @tb;
END
CLOSE pe; DEALLOCATE pe;
/* only the tables the plan partly empties (not CMT_ActionsInbox: rows above 11 are the committees system's) */
DECLARE pm CURSOR LOCAL FAST_FORWARD FOR
    SELECT DISTINCT TableName FROM #reset1_mixed WHERE TableName IN (SELECT TableName FROM #reset1_plan);
OPEN pm; FETCH NEXT FROM pm INTO @tb;
WHILE @@FETCH_STATUS = 0
BEGIN
    DECLARE @all bigint, @kept bigint = 0, @f nvarchar(max), @k bigint;
    SET @sql = N'SELECT @n = COUNT_BIG(*) FROM dbo.' + QUOTENAME(@tb);
    EXEC sys.sp_executesql @sql, N'@n bigint OUTPUT', @n = @all OUTPUT;
    DECLARE pf CURSOR LOCAL FAST_FORWARD FOR SELECT KeepFilter FROM #reset1_mixed WHERE TableName = @tb;
    OPEN pf; FETCH NEXT FROM pf INTO @f;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @sql = N'SELECT @n = COUNT_BIG(*) FROM dbo.' + QUOTENAME(@tb) + N' AS t WHERE ' + @f;
        EXEC sys.sp_executesql @sql, N'@n bigint OUTPUT', @n = @k OUTPUT;
        SET @kept += @k;
        FETCH NEXT FROM pf INTO @f;
    END
    CLOSE pf; DEALLOCATE pf;
    INSERT #reset1_post VALUES (N'rows of ' + @tb + N' outside its kept part', @all - @kept, 0);
    SET @kept = 0;
    FETCH NEXT FROM pm INTO @tb;
END
CLOSE pm; DEALLOCATE pm;
INSERT #reset1_post VALUES (N'office pins left on dashboards',
    (SELECT COUNT_BIG(*) FROM dbo.Dashboards WHERE OfficeWorkspaceId IS NOT NULL), 0);
INSERT #reset1_post VALUES (N'rows deleted in all', (SELECT SUM(Changed) FROM #reset1_done WHERE Action = 'DELETE'),
                                                    (SELECT SUM(Expected) FROM #reset1_plan WHERE Action = 'DELETE'));
INSERT #reset1_post VALUES (N'rows updated in all (pins cleared)', ISNULL((SELECT SUM(Changed) FROM #reset1_done WHERE Action = 'CLEAR_PIN'), 0),
                                                    ISNULL((SELECT SUM(Expected) FROM #reset1_plan WHERE Action = 'CLEAR_PIN'), 0));
SELECT Item, Value, Wanted, CASE WHEN Value = Wanted THEN 'ok' ELSE 'DIFFERS' END AS [Check] FROM #reset1_post ORDER BY Item;
IF EXISTS (SELECT 1 FROM #reset1_post WHERE Value <> Wanted OR Value IS NULL)
    THROW 51050, N'RESET-1: a check after the steps failed (listed above). Rolled back; nothing deleted.', 1;

/* 7. fingerprint again; every table that stays must be identical */
RAISERROR(N'DB %s | fingerprints of what stays, after the steps', 0, 1, @db) WITH NOWAIT;
EXEC #reset1_fingerprint @phase = 'after';
SELECT COALESCE(b.Label, a.Label) AS Label, b.RowsCounted AS RowsBefore, a.RowsCounted AS RowsAfter,
       b.Fingerprint AS Before, a.Fingerprint AS After,
       CASE WHEN b.RowsCounted = a.RowsCounted AND b.Fingerprint = a.Fingerprint THEN 'same' ELSE 'CHANGED' END AS [Check]
  FROM (SELECT * FROM #reset1_fp WHERE Phase = 'before') b
  FULL JOIN (SELECT * FROM #reset1_fp WHERE Phase = 'after') a ON a.Label = b.Label
 ORDER BY 1;
IF EXISTS (SELECT 1
             FROM (SELECT * FROM #reset1_fp WHERE Phase = 'before') b
             FULL JOIN (SELECT * FROM #reset1_fp WHERE Phase = 'after') a ON a.Label = b.Label
            WHERE b.Label IS NULL OR a.Label IS NULL OR b.RowsCounted <> a.RowsCounted OR b.Fingerprint <> a.Fingerprint)
    THROW 51060, N'RESET-1: a table that stays changed (listed above). Rolled back; nothing deleted.', 1;

/* 8. the steps as run */
SELECT d.Step, d.TableName, d.Action, d.Expected, d.Changed, CONVERT(varchar(23), d.DoneAt, 121) AS DoneAtUtc
  FROM #reset1_done d ORDER BY d.Step;

IF @@TRANCOUNT <> 1 OR DB_NAME() COLLATE Latin1_General_BIN <> @db
    THROW 51070, N'RESET-1: unexpected state before the end of the transaction. Rolled back.', 1;

/* 9. the end: COMMIT only with Finish COMMIT and its phrase (checked again here) */
IF N'$(Finish)' COLLATE Latin1_General_BIN = N'COMMIT'
   AND N'$(Confirm)' COLLATE Latin1_General_BIN = N'DELETE FOR GOOD IN ActionsCenter'
BEGIN
    COMMIT TRANSACTION;
    RAISERROR(N'DB %s | RESET-1 %s: COMMITTED', 0, 1, @db, @mode) WITH NOWAIT;
    SELECT CONVERT(varchar(23), SYSUTCDATETIME(), 121) AS CommittedUtc, @db AS DatabaseName, N'COMMITTED' AS Outcome;
END
ELSE
BEGIN
    ROLLBACK TRANSACTION;
    RAISERROR(N'DB %s | RESET-1 %s: dry run ROLLED BACK', 0, 1, @db, @mode) WITH NOWAIT;
    SELECT CONVERT(varchar(23), SYSUTCDATETIME(), 121) AS RolledBackUtc, @db AS DatabaseName, N'ROLLED BACK' AS Outcome;
END
GO

/* ---- every table of ours, whole, after the transaction --------------------------------
   Dry run: every table exactly as before the transaction.
   Commit:  emptied tables 0 rows; a partly emptied table lost exactly its deleted rows;
            Dashboards kept every row (only pins changed); every other table exactly as before. */
DECLARE @db sysname = DB_NAME(), @committed bit =
    CASE WHEN N'$(Finish)' COLLATE Latin1_General_BIN = N'COMMIT' AND @@TRANCOUNT = 0
              AND EXISTS (SELECT 1 FROM #reset1_done) THEN 1 ELSE 0 END;
IF @@TRANCOUNT <> 0
    THROW 51071, N'RESET-1: a transaction is still open after the end; it is rolled back when this connection closes.', 1;
RAISERROR(N'DB %s | every table of ours, whole, after the transaction', 0, 1, @db) WITH NOWAIT;
EXEC #reset1_fingerprint @phase = 'outside-after', @scope = 'whole';
IF OBJECT_ID(N'tempdb..#reset1_cmp') IS NOT NULL DROP TABLE #reset1_cmp;
SELECT COALESCE(b.Label, a.Label) AS Label, COALESCE(b.Category, a.Category) AS Category,
       b.RowsCounted AS RowsBefore, a.RowsCounted AS RowsAfter,
       ISNULL((SELECT SUM(d.Changed) FROM #reset1_done d WHERE d.Action = 'DELETE' AND N'dbo.' + d.TableName = COALESCE(b.Label, a.Label)), 0) AS RowsDeleted,
       CASE WHEN b.Fingerprint = a.Fingerprint THEN 'same' ELSE 'different' END AS Fingerprint,
       CAST(NULL AS varchar(40)) AS [Check]
  INTO #reset1_cmp
  FROM (SELECT * FROM #reset1_fp WHERE Phase = 'outside-before') b
  FULL JOIN (SELECT * FROM #reset1_fp WHERE Phase = 'outside-after') a ON a.Label = b.Label;
UPDATE #reset1_cmp SET [Check] =
    CASE WHEN RowsBefore IS NULL OR RowsAfter IS NULL THEN 'TABLE ADDED OR GONE'
         WHEN @committed = 0 THEN CASE WHEN RowsAfter = RowsBefore AND Fingerprint = 'same' THEN 'as it was' ELSE 'NOT AS IT WAS' END
         WHEN Category = 'emptied' THEN CASE WHEN RowsAfter = 0 AND RowsBefore = RowsDeleted THEN 'emptied' ELSE 'DIFFERS' END
         WHEN Category = 'partly' AND RowsDeleted = 0 THEN CASE WHEN RowsAfter = RowsBefore THEN 'every row kept (pins cleared)' ELSE 'DIFFERS' END
         WHEN Category = 'partly'  THEN CASE WHEN RowsAfter = RowsBefore - RowsDeleted THEN 'lost exactly its deleted rows' ELSE 'DIFFERS' END
         WHEN Label = N'(schema)'  THEN CASE WHEN Fingerprint = 'same' THEN 'as it was' ELSE 'NOT AS IT WAS' END
         ELSE CASE WHEN RowsAfter = RowsBefore AND Fingerprint = 'same' THEN 'as it was' ELSE 'NOT AS IT WAS' END END;
SELECT Category, Label, RowsBefore, RowsAfter, RowsDeleted, Fingerprint, [Check]
  FROM #reset1_cmp ORDER BY CASE Category WHEN 'emptied' THEN 1 WHEN 'partly' THEN 2 WHEN 'stays' THEN 3 ELSE 4 END, Label;
SELECT CASE WHEN @committed = 1 THEN N'after COMMIT' ELSE N'after ROLLBACK' END AS [Whole tables],
       COUNT(*) AS Tables, SUM(CASE WHEN [Check] IN ('as it was', 'emptied', 'lost exactly its deleted rows', 'every row kept (pins cleared)') THEN 1 ELSE 0 END) AS AsWanted,
       SUM(CASE WHEN [Check] IN ('as it was', 'emptied', 'lost exactly its deleted rows', 'every row kept (pins cleared)') THEN 0 ELSE 1 END) AS NotAsWanted
  FROM #reset1_cmp;
IF EXISTS (SELECT 1 FROM #reset1_cmp WHERE [Check] NOT IN ('as it was', 'emptied', 'lost exactly its deleted rows', 'every row kept (pins cleared)'))
    THROW 51080, N'RESET-1: after the transaction a table is not as wanted (listed above). The transaction itself already ended; see the in-transaction checks.', 1;
RAISERROR(N'DB %s | RESET-1 done', 0, 1, @db) WITH NOWAIT;
GO
