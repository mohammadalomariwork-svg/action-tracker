# RESET-1 — one-time clean-up of ActionsCenter (2026-12-23)

The owner's one-time hard delete before go-live. The owner decided it explicitly; for this one
run it overrides the "never hard delete" rule. The owner took the backup before the run.

**Goes:** every workspace with its own configuration (members, admins, project-manager lists,
approver chains, classifications, office staff, tags, workspace–strategy links); every project
and everything under it (milestones, people, sponsors, risks, decisions, status updates and
requests, dependencies, schedule changes, snapshots, approval requests, meetings and their
proposed actions); every action item with its sub-items, updates, assignees, tag links,
escalations and workflow requests; and the files, comments, e-mail links and notifications
that belong to those records.

**Stays:** users (the seven TEST accounts too), roles, permissions and overrides, org units,
calendars and planning periods, strategy (plans, objectives, KPIs, targets, actuals and their
files), dashboards with their widgets and assignments, user groups, saved layouts, mail, AI
parsing and data-sync settings, e-mail logs, Hangfire, the chatbot views, the migration
history, `ku_employee_info` and `CMT_ActionsInbox`. The only change to something that stays:
the dashboards' links to workspaces are removed and their office-workspace pins cleared,
because they point at workspaces that go.

**This is not a migration, not part of any build or deployment, and cannot run twice by
accident** — a second run finds the counts changed and refuses. Nothing here changes the
schema, the application code or Hangfire.

## Files

| File | What it does |
|---|---|
| `Invoke-Reset1.ps1` | Runs one step with sqlcmd and keeps its output in `results\` |
| `RESET-1-check.sql` | Read-only: is an API of ours running (Hangfire heartbeats, latest sign-in tokens, data-sync runs)? |
| `RESET-1-common.sql` | Included by proof and delete: the guard, the plan (38 steps), the kept parts, the fingerprints |
| `RESET-1-counts.sql` | The accepted count of every step — written by `Invoke-Reset1.ps1 -Step counts` from the recount's result file (its name and SHA-256 are in the header) |
| `RESET-1-proof.sql` | Read-only evidence (inside a transaction that is rolled back): P1 identity, P2 row counts, P3 the plan now and the counts line, P3b the record types of files / comments / notifications and which go, P3c the dashboards that lose a link or pin, P4 fingerprints of what stays, P5 references that resolve nowhere, P6 `DBCC CHECKCONSTRAINTS`, P7 `CMT_ActionsInbox`, P8 the next codes |
| `RESET-1-delete.sql` | The clean-up in one transaction, ending in ROLLBACK (dry run) or COMMIT |

## Safeguards

- **Only ActionsCenter.** The connection opens with ActionsCenter as its initial catalogue; the
  scripts refuse any other database; there is no `USE`; every step prints `DB <name> | …`
  first, and the step helper stops if the database changed.
- **Same script for the dry run and the real run.** `-Finish ROLLBACK` with the phrase
  `DRY RUN RESET-1 IN ActionsCenter`, `-Finish COMMIT` with `DELETE FOR GOOD IN ActionsCenter`
  (case-sensitive; the COMMIT statement checks both again). The SHA-256 of every script is
  in each result's header.
- **One transaction** (`XACT_ABORT ON`): locks every table the plan changes; refuses if a
  `HangFireKUmmand` server reported in the last 5 minutes; counts every step first and refuses
  unless every count equals the accepted count (the recount, confirmed by the dry run); each
  step must change exactly its count; afterwards the emptied tables are empty, no office pin is
  left and every remaining row of a partly emptied table lies in its kept part. **Every table
  that stays** (dbo and HangFireKUmmand, not the CT_ / AA_ applications) has its row count and
  a SHA-256 of every row taken before the first step and again just before the end, with the
  schema's fingerprint; any difference rolls everything back.
- **Before and after the transaction** every table of ours is counted and fingerprinted whole:
  after the dry run each must be exactly as it was; after the commit the emptied tables are
  empty, the partly emptied ones lost exactly their deleted rows, Dashboards kept every row,
  and everything else is as it was.
- **Connection.** Read from the API's git-ignored settings file as it is, passed to sqlcmd only
  through process environment variables — never a command line, the screen or a file. The
  server's and login's names are blanked out of everything kept here.

## Steps

```powershell
.\Invoke-Reset1.ps1 -Step proof  -Mode PRODUCTION -Phase recount        # 1. the recount (read-only)
.\Invoke-Reset1.ps1 -Step counts -FromResult .\results\<recount>.txt     #    RESET-1-counts.sql from it
.\Invoke-Reset1.ps1 -Step check                                          # 2. no API of ours running
.\Invoke-Reset1.ps1 -Step delete -Mode PRODUCTION -Finish ROLLBACK -Confirm 'DRY RUN RESET-1 IN ActionsCenter'
                                                                         # 3. the dry run
# 4. only on the owner's yes:
.\Invoke-Reset1.ps1 -Step delete -Mode PRODUCTION -Finish COMMIT -Confirm 'DELETE FOR GOOD IN ActionsCenter'
.\Invoke-Reset1.ps1 -Step proof  -Mode PRODUCTION -Phase after           # 5. the result, the next codes
```

Before step 2 and step 4, this PC must have no connection to the database server's port and no
API process running.

## Tested on LocalDB (2026-12-23, schema only; nothing touched a server)

On an empty copy of the schema (the application's migrations plus the two foreign tables) with a
few synthetic rows: the delete refused an empty counts file, a wrong or wrong-case phrase,
COMMIT with the dry-run phrase and the reverse, a connection to another database, a second run,
and — in a test-only copy whose plan also deleted a kept notification — a change to a kept
table (rolled back, nothing deleted). The dry run rolled back with all 80 tables exactly as
before; the commit emptied what goes, the partly emptied tables lost exactly their deleted rows,
the dashboards kept every row with their pins cleared, everything else stayed as it was, and the
next codes were ACT-001, PRJ-2026-001 and MS-2026-001. The test database was dropped.

## The run on ActionsCenter

| When (UTC) | Step | Result file (`results\`) | Outcome |
|---|---|---|---|
| 2026-12-23 11:14 | 1. recount | `20261223-111428-proof-PRODUCTION-recount.txt` | Not reached: SQL error 53 (the server name did not resolve from this PC) |
| 2026-12-23 13:34 | 1. recount | `20261223-133434-proof-PRODUCTION-recount.txt` | 38 steps: 1,114 rows to delete, 17 pins to clear; `RESET-1-counts.sql` written from it |
| 2026-12-23 13:35 | 2. check | `20261223-133541-check.txt` | Nothing connected; no `HangFireKUmmand` server reporting |
| 2026-12-23 13:35 | 3. dry run | `20261223-133548-delete-PRODUCTION-finish-ROLLBACK.txt` | Every step as counted, 56 kept fingerprints the same, rolled back; all 90 tables as before |
| 2026-12-23 13:40 | 2. check, after the owner's yes | `20261223-134057-check.txt` | As before |
| 2026-12-24 14:03 | 2. check | `20261224-140300-check.txt` | A sign-in at 11:47 UTC that day: held back, the owner told |
| 2026-12-24 14:03 | recheck (read-only) | `20261224-140322-proof-PRODUCTION-recheck.txt` | Every delete count as in the dry run; RefreshTokens and one AspNetUsers row changed by the sign-in |
| 2026-12-28 06:53 / 06:58 | 2. check (this PC) | — | An API (and SSMS) connected: held back twice; the owner stopped them |
| 2026-12-28 06:59 | 2. check | `20261228-065921-check.txt` | The stopped API's last heartbeat 40 s old: waited 5 minutes |
| 2026-12-28 07:04 | 2. check | `20261228-070426-check.txt` | Nothing connected; no server reporting in 5 minutes; no sign-in since 06:50 |
| 2026-12-28 07:04 | 4. **COMMIT** | `20261228-070446-delete-PRODUCTION-finish-COMMIT.txt` | **Committed 2026-12-28 07:04:49 UTC.** Every step as counted, 56 kept fingerprints the same inside the transaction, all 90 tables as wanted after it |
| 2026-12-28 07:04 | 5. proof | `20261228-070456-proof-PRODUCTION-after.txt` | The 34 emptied tables at 0, 0 pins, the 56 kept parts exactly as at the start of the commit's transaction, `CMT_ActionsInbox` rows 1, 2, 10, 11 unchanged (none higher), next codes ACT-001, PRJ-2026-001, MS-2026-001 |

The scripts of the dry run and the commit are the same files (same SHA-256 in both headers).

**Deleted:** 1,114 rows by 37 delete steps (35 tables held rows; action items 105 with 122 assignee rows, projects 79, milestones 39,
workspaces 4 with 113 member rows, 332 notifications, 15 files, 12 comments, …; the per-table list is
in the commit's result) and the office pin cleared on 17 dashboards, all of them already soft-deleted.
**Kept, partly emptied:** 17 notifications (strategic plans 16, a strategic objective 1), 5 KPI-target
files, all 42 dashboards.

**Changed between the dry run and the commit, not by RESET-1** (the API runs of 2026-12-24 11:47 and
2026-12-28 06:49–06:58 UTC): RefreshTokens 3,095 → 3,100, one AspNetUsers row, an
`employee-info-sync` run (DataSyncJobRuns 148 → 149, DataSyncJobs, `ku_employee_info` refreshed
1,696 → 1,693), and Hangfire's own housekeeping in `HangFireKUmmand` (Job, JobParameter, State,
AggregatedCounter, Hash, Set, and the stopped server's row). The delete counts never changed.

**After the run, as expected:** the 544 e-mail log rows are all kept, so 519 of them (was 37) name a
record that no longer exists (`RelatedEntityId`). Action and project codes
start again at ACT-001 and PRJ-2026-001, milestone codes at MS-2026-001.

A second run refuses: the counts file no longer matches (every step counts 0 now).
