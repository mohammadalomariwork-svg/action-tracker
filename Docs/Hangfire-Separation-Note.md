# Hangfire separation — KUmmand Center and KU.AlumniAwards

9 December 2026 · KUmmand Center (KU Action Tracker API) · database ActionsCenter on PRDSQL16BADBE · all times UTC

## In short

- Until 9 December 2026, KUmmand Center and KU.AlumniAwards kept their Hangfire background jobs in **one storage**: the `HangFire` schema of ActionsCenter, both on the `default` queue.
- A Hangfire server does more than run the jobs of its queues. Its **schedulers** handle **every job in the storage**, whichever application created it:
  - the recurring-job scheduler starts recurring jobs;
  - the delayed-job scheduler moves delayed jobs and retries to the queue.

  A server without the other application's code cannot load those jobs, and marks them failed.
- That happened. **KUmmand Center's server failed KU.AlumniAwards job 952** (`integration-sync`) on 17–18 November 2026. Very probably it also stopped your five recurring jobs the same way.
- **KUmmand Center now has its own schema, `HangFireKUmmand`.** It no longer reads or writes `HangFire`.
- **Our old schedule entry in `HangFire` was removed** on 9 Dec 2026 at 03:43 (07:43 UTC+4), with the KUmmand Center owner's approval: exactly its 12 rows. Nothing else in `HangFire` changed (see "What changed on our side", point 3).
- **For KU.AlumniAwards:** your five recurring jobs are stopped. Each has an error and no next run, and needs re-registering from your application. Nothing of yours was changed by KUmmand Center.

## What was shared

| | Until 9 Dec 2026 | Now |
|---|---|---|
| Storage | Schema `HangFire` in ActionsCenter, both applications | KUmmand Center: `HangFireKUmmand`. KU.AlumniAwards: `HangFire` |
| Queue | `default`, both | Both still use `default`, but in separate storages, so the two never meet |
| Recurring jobs in `HangFire` | KUmmand Center: `employee-info-sync` (hourly). KU.AlumniAwards: `annual-draft-cleanup`, `integration-sync`, `monthly-campaign-scan`, `monthly-voting-tally`, `notification-reminders` | KU.AlumniAwards only (our entry was removed on 9 Dec) |
| Servers | KUmmand Center: `<machine>:data-sync:…`. KU.AlumniAwards: `ku1bpaawv015:…`, and in July–September an instance on `lpku1401-new` under Hangfire's default server name | Each application only in its own storage |

## Evidence

Taken from read-only queries on ActionsCenter, 8–9 December 2026.

### 1. KUmmand Center's server failed your job 952

Job 952 is `KU.AlumniAwards.Infrastructure.Integrations.Jobs.IntegrationSyncJobs.RunFullSync`. Your recurring job `integration-sync` created it on 5 Nov 2026 at 05:56:25.

| When | What happened | Server recorded with the state |
|---|---|---|
| 5 Nov 05:56:26, 05:57:41, 06:02:41 | Ran and failed inside your code (`SqlNullValueException`: "Data is Null…"). Retries "1 / 2 / 3 of 3" were scheduled | `ku1bpaawv015:14064:…` (yours) |
| 17 Nov 08:43:57, 08:45:42, 08:50:58, 09:01:44, 09:25:45, 10:08:48, 11:21:38 | Failed **before running**: "Can not change the state to 'Enqueued': target method was not found." (`FileNotFoundException: Could not resolve assembly 'KU.AlumniAwards.Infrastructure'`). Retries "4 … 10 of 10" were scheduled | `lpku1401-new:data-sync:6908:eecc25e0-…` |
| 18 Nov 06:42:03.353 | The same failure, with no retry left. Job 952 has stayed Failed since | `lpku1401-new:data-sync:6908:ba7b769c-…` |

- **Hangfire stores the id of the server that set each Failed state.** `…:data-sync:…` is the name KUmmand Center gives its Hangfire server; your servers use other names. This is direct evidence, not a guess from times.
- **It matches KUmmand Center's own run history.**
  - Its Data Sync ran on 17 Nov at 09:00, 10:00, 11:00 and 12:00.
  - On 18 Nov it ran from 06:42:03.459, 0.1 s after the last failure. That was the catch-up run of a fresh start.
  - It had not run between 24 Sep and 17 Nov.
- **The retry counter changed from "of 3" to "of 10".** Your application allows 3 attempts. Our server could not load your job, so it could not read that setting, and used Hangfire's default of 10.
- **How it happens:** a retry is a delayed job. When it fell due, our server's delayed-job scheduler, attached to the same storage, tried to move it to the queue. Doing that needs your job's type, which our server does not have.
- **Only job 952 failed this way.** Your other 78 failed jobs (31 Jul – 5 Nov, all `RunFullSync`) failed inside your own code (`SqlNullValueException`), on your own servers.

### 2. Your five recurring jobs are stopped

Each one has: retry attempt 5, no next execution, and the error `Hangfire.Common.JobLoadException: Could not load the job … ---> System.IO.FileNotFoundException: Could not resolve assembly 'KU.AlumniAwards.Infrastructure'`.

| Recurring job | Cron (UTC) | Last execution |
|---|---|---|
| `annual-draft-cleanup` | `0 3 * * *` | 5 Nov 05:56:25 |
| `integration-sync` | `0 2 * * *` | 5 Nov 05:56:25 |
| `monthly-campaign-scan` | `0 1 * * *` | 5 Nov 05:56:25 |
| `monthly-voting-tally` | `0 * * * *` | 5 Nov 06:00:11 |
| `notification-reminders` | `0 6 * * *` | 5 Nov 06:00:11 |

- A server without your code tried to start them, failed five times, and stopped scheduling them.
- Hangfire does not record which server set that error, or when.
- Your servers' last activity in the storage was 5 Nov 06:02:41. KUmmand Center's server is the only one the job history shows afterwards (from 17 Nov).
- So this was very probably KUmmand Center's server too. That is an **inference, not proof**.

### 3. What did not happen

- **Our workers never ran one of your jobs.** All 315 "Processing" records of your jobs are on your servers:
  - `ku1bpaawv015`: 277, from 11 Aug to 5 Nov;
  - `lpku1401-new:<pid>:…`: 38, from 31 Jul to 24 Sep. That is Hangfire's default server name, which KUmmand Center does not use, and those runs failed inside your code, so that server had it.
- **No sign that your server ever took one of our jobs.** No KUmmand Center job ever failed. All 10 still recorded were run by our server (succeeded jobs are kept 24 hours).
- **Both risks existed whenever both applications ran on the shared storage**, because both servers listened on `default`. The separation removes them.

## What changed on our side

1. **Code.** The API takes its Hangfire schema from the configuration key `Hangfire:SchemaName` = `HangFireKUmmand`, which is also the default when the key is missing.
   - The API refuses to start with the name `HangFire`, in any letter case.
   - Queue (`default`), worker count and every other storage option are unchanged.
   - The application's own tables are unchanged (no EF migration).
2. **Database: the first start.** The first start of the new code, on 9 Dec 2026 at 02:04 (06:04 UTC+4), let Hangfire's installer create the schema `HangFireKUmmand`: 11 tables, schema version 9, owner `accuser`.
   - KUmmand Center's server and its one recurring job (`employee-info-sync`) appeared **only there**.
   - The disabled snapshot job is not registered.
   - **`HangFire` was identical before and after that start:** the row count, checksum and SHA-256 over every row of all 11 tables, and its tables, columns and indexes.
   - The rest of the database was identical too: every other table's row count and checksum, and every column.
3. **Our old entry in `HangFire`: removed on 9 Dec 2026 at 03:43 (07:43 UTC+4)**, with the KUmmand Center owner's approval. It was KUmmand Center's recurring job `employee-info-sync`: 11 rows in `HangFire.Hash` (key `recurring-job:employee-info-sync`) and 1 row in `HangFire.Set` (key `recurring-jobs`, value `employee-info-sync`).
   - One transaction deleted exactly these 12 rows. It would have rolled back if the rows had differed from the ones read and approved (SHA-256 fingerprint) or if any other number of rows had gone.
   - Afterwards `HangFire.Hash` holds 55 rows and `HangFire.Set` 5. Both are byte-identical to what they held besides our entry before the removal (SHA-256 over every row).
   - The other 9 tables of `HangFire`, its tables, columns and indexes, and the rest of the database are unchanged.
   - A returning KU.AlumniAwards server will therefore not try to start our job and fail it.
4. **Left in `HangFire` on purpose:**
   - **The 10 succeeded KUmmand Center jobs of 8 Dec.** They expire during 9 Dec (05:37–18:00). Once they have expired, your server's expiration task deletes them, and it does not need our code for that.
   - **The row of our stopped server** `lpku1401-new:data-sync:29720:…` (last heartbeat 8 Dec 18:06:57). Your server removes it as timed out.
5. **Nothing of KU.AlumniAwards was touched:** no job, table or setting.
6. **Any KUmmand Center build from before this change still attaches to `HangFire`.** Every copy that runs against ActionsCenter, developer machines included, must get this change.

## What KU.AlumniAwards needs to do

1. **Re-register your five recurring jobs from your application.** This is the `RecurringJob.AddOrUpdate` registration your application runs, normally at start-up.
   - Then open your Hangfire dashboard → Recurring Jobs and check that each job shows a next execution and no error.
   - If one still shows the error, delete it there and let your application register it again.
2. **Your 79 failed jobs (31 Jul – 5 Nov) are still in your Failed list.** Re-queue or delete them as you see fit; KUmmand Center needs none of them. Only job 952 failed because of KUmmand Center's server.
3. **Optional:** move to a schema name of your own as well, so no third application can ever share your storage by accident.

## How the KUmmand Center change was checked

- **Tests:** 1,716 backend tests passed, 0 failed (22 new for the schema name).
- **Mutations:** eight one-at-a-time mutations of the new rule were each caught by a test. They included a default of `HangFire`, no refusal of the shared name, and a hard-coded name in the registration.
- **Before the first start:**
  - no process listened on the API ports (5000, 5001, 5134, 7135–7138);
  - no KUmmand Center API was running;
  - no Hangfire server was alive on `HangFire` (last heartbeat 8 hours earlier).
- **While running,** the server's heartbeat moved forward in `HangFireKUmmand` (02:04:52 → 02:05:22), while `HangFire.Server` kept only the old row with its 8 Dec heartbeat.
- **Before the removal (03:43):**
  - again no process listened on the API ports and no Hangfire server was alive in either schema;
  - the whole database was identical to the snapshot taken right after the first start;
  - the 12 rows still matched the approved fingerprint.
- **After the removal:** only `HangFire.Hash` and `HangFire.Set` differ from the snapshot taken just before, exactly as described in point 3.
