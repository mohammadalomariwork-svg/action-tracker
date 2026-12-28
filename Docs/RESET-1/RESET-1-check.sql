/* =====================================================================================
   RESET-1-check.sql  (RESET-1, 2026-12-23) — read-only: is an API of ours running?
   HangFireKUmmand server heartbeats, the latest sign-in tokens and data-sync runs.
   Connection: initial catalogue ActionsCenter. Writes nothing.
   ===================================================================================== */
:on error exit
SET NOCOUNT ON;
DECLARE @db sysname = DB_NAME();
RAISERROR(N'DB %s | check for a running API', 0, 1, @db) WITH NOWAIT;
SELECT @db AS DatabaseName, CONVERT(varchar(23), GETUTCDATE(), 121) AS NowUtc;
SELECT N'HangFireKUmmand servers' AS [Check], Id AS ServerId, CONVERT(varchar(23), LastHeartbeat, 121) AS LastHeartbeatUtc,
       DATEDIFF(SECOND, LastHeartbeat, GETUTCDATE()) AS SecondsAgo,
       CASE WHEN LastHeartbeat > DATEADD(MINUTE, -5, GETUTCDATE()) THEN 'REPORTING' ELSE 'silent' END AS State
  FROM HangFireKUmmand.[Server] ORDER BY LastHeartbeat DESC;
SELECT N'servers reporting in the last 5 minutes' AS [Check],
       (SELECT COUNT(*) FROM HangFireKUmmand.[Server] WHERE LastHeartbeat > DATEADD(MINUTE, -5, GETUTCDATE())) AS Servers;
SELECT N'latest refresh token issued (UTC)' AS [Check], CONVERT(varchar(23), MAX(CreatedAt), 121) AS Latest FROM dbo.RefreshTokens;
SELECT N'latest data-sync run started (UTC)' AS [Check], CONVERT(varchar(23), MAX(StartedAt), 121) AS Latest FROM dbo.DataSyncJobRuns;
SELECT N'my own sessions visible to me' AS [Check], COUNT(*) AS Sessions FROM sys.dm_exec_sessions WHERE is_user_process = 1;
GO
