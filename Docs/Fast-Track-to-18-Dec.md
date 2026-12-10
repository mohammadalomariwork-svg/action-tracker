# KUmmand Center — Fast-Track Rules and Schedule to 18 December 2026

**Applies to every open package of WO-2026-12, 13, 14 and 15. Where this file differs from a work order's Section 1, 6 or 7, or from `KUmmand-Center-Backlog.md` Section 4, this file wins. Scope, rules of the product and acceptance points of each package do not change.**

| Field | Value |
|---|---|
| Decided by | Owner, 9 December 2026: finish every package before 19 December; remove steps that cost time without protecting quality |
| Prepared | 9 December 2026, from the measured times of WO-2026-12 F-1 to F-8 step 1 |
| Package list | `Docs/KUmmand-Center-Backlog.md` (29 open packages, lanes A, B, C) |

> **Change of 9 December 2026 (owner): one repository and one folder — no lanes, no worktrees — with up to three packages being built in it at the same time: at most two dashboard packages and one that touches no dashboard file.** This replaces Sections 5 and 6 and the "one folder per lane" rule of `KUmmand-Center-Backlog.md` Section 4. Sections 2, 3, 4, 7 and 8 stand, with "lane" removed from the prompt.
>
> **Two sessions in one folder is the owner's decision, not a stop reason.** The rules for it:
>
> - The packages are of different kinds: at most two dashboard packages (see "Two widget packages at once" below) and one that touches no dashboard file (today: the Outlook packages).
> - Only one of them may have a migration. That session's uncommitted migration is expected; the other session does not stop for it and creates none itself.
> - Each session leaves the other's files alone. If a build or test fails in a file it did not touch, it waits and retries; it does not change that file.
> - Each session uses its own build output folder and API port, and **commits its own work** under the rules of "Commits by the session" below.
> - `status.md`, `CLAUDE.md` and the two overview files are shared: each session edits only its own entry, never the other's. The "Last updated" line names every package not yet committed, not only the session's own.
> - Read-only plans for further packages may run beside the two builds.
>
>
> **Two widget packages at once (9 December 2026, night).** W-2 to W-5 depend only on W-1, so two of them may be built at the same time, under these extra rules:
>
> - **Pairs.** W-3 (project widgets) may run beside W-2 or W-4. W-2 and W-4 are not run together: both extend the office-actions provider. W-5 may run beside any one of them. W-6 runs alone, after all of them.
> - **Own files.** Each package keeps its providers, components, specs and fixtures in files of its own; it does not add to a file the other widget package created in this round.
> - **Shared registration files** — `WidgetCatalog.cs`, `widget-catalog.json`, `widget-registry.ts`, the drill-down row kinds, DB-1's "figure equals drill-down" table and the workspace-relation list: each session adds only its own entries, in one block, and at commit time **stages only its own lines** of those files (for example with a patch applied to the index), never the whole file. The stand-alone build of the commit is what proves this was done right.
> - **Check on a clean base.** Builds, tests, rule-removal runs and browser passes are run on a scratch copy made from the last commit plus the session's own files — not on the shared folder, where the other session's half-added keys would fail the catalogue and table tests.
> - **Scratch copies.** A session removes only the scratch folders and `node_modules` links it created itself, and never touches the repository's own `node_modules`.
> - **Second to commit.** The session that commits second first re-reads the shared registration files as committed, and makes sure its own block still applies on top.
>
> **Commits by the session (owner, 9 December 2026, evening).** Everything else stays as it is; the one change is that the session commits its own package. The owner reviews after the commit.
>
> - **Name.** The commit summary is exactly `yyyy-mm-dd-hhmm-packageId-sequenceNo`: the machine's local date and 24-hour time at the moment of the commit, the package id as the work order writes it, and a two-digit number that starts at 01 for each package. Example: `2026-12-09-1845-DB-1-01`. The description may hold one line with the package's title; nothing else is required.
> - **When.** Once, at the end of the package: after the builds and the full test run are green, the checks of Sections 2 and 3 are done, the documentation is written and — for a package with a migration — the migration has been applied to ActionsCenter with the owner's yes. The report gives the commit's hash and summary. A later change to the same package (a fix the owner asks for, a missed file) is a new commit with the next number (`-02`, `-03`); earlier commits are never changed.
> - **What.** Only the session's own files, added by path. Never `git add .`, `git add -A` or `git commit -a`. Never the other session's files, the two stray `nul` files, or anything git ignores. The migration files and `AppDbContextModelSnapshot.cs` belong to the session that owns the migration. The shared files (`status.md`, `CLAUDE.md`, the two overview files, the backlog) are committed whole by whichever session commits; they may carry the other session's documentation entry — that is accepted.
> - **Check the commit stands alone.** After committing, build that commit in a scratch copy (backend build when it has backend files, frontend build when it has frontend files). If it does not build without the other session's uncommitted files, fix it with the next-numbered commit and say so in the report.
> - **Never.** No push, no force, no amend, no rebase, no reset, no stash, no clean, no tag, and **no switching branch** — a checkout of another branch can replace or remove git-ignored files such as `appsettings.json`. Stay on the branch the folder is on.
> - **Still the owner's.** Pushing to GitHub, merging branches, the yes before a migration is created and before it is applied, and starting the next package: the session still stops after its report.
>
> One stream has about 70 working hours before 19 December against about 108 hours of open packages, so the order below decides what is finished by then (two at a time shortens it):
>
> 1. **Dashboards (WO-2026-12, with the two WO-2026-15 packages they build on):** DB-1 → PC-1 → W-1 → W-2 → W-3 → W-4 → W-5 → W-6 — about 34 hours, target Mon 14 Dec.
> 2. **Outlook add-in (WO-2026-13):** O-1 → O-6 — about 26 hours, target Thu 17 Dec.
> 3. **As time allows, in this order:** ST-1 → DB-2 → ST-2 → CM-1 → CM-2 → DB-3 → RV-1 → MM-1 … MM-6 → W-7 — about 48 hours; most of it falls after 18 December unless weekend days are used or the owner changes the order.

---

## 1. Where the time went (measured, F-1 to F-7)

A medium package took about 3 hours from go-ahead to commit: plan 20–30 min, build 45–60 min, tests and rule-removal checks 30–45 min, migration trial and comparison 15–20 min, live runs on ActionsCenter 30–45 min (usually two or three because of mistakes in the check scripts), browser comparison, docs and report 20–30 min, waiting on the owner 15–30 min. Building is about a third.

## 2. What is removed, and why it costs no real quality

| # | Removed or reduced | Replaced by | Why it is safe |
|---|---|---|---|
| 1 | **The plan-and-wait step** | The session starts building at once and opens its report with "Findings and assumptions". It stops and asks only on a stop condition (Section 4) | Every default is already decided (WO-2026-12 AM-6 and the answers in each work order). Seven plans so far produced four owner decisions; those cases are now stop conditions |
| 2 | **Report and commit after each step** | Backend and frontend in one run, one report, one commit per package, made by the session | Nothing ships unseen; only the checkpoint moves |
| 3 | **Live run on ActionsCenter in every package** | Automated tests plus one browser pass on a mocked API whose responses are generated from the DTOs. A live run only where the package has a migration, changes who may see or change something, or talks to an outside system — and one full live pass at the end of each lane (W-6, O-6, MM-6, CM-2) | Live runs found almost nothing the automated tests missed; most reruns fixed the check scripts. It also stops test records using up project and action codes |
| 4 | **Old-against-new browser comparison in every package** | Only when the package changes a screen that exists today. A package that only adds screens or widgets skips it. The automated byte comparison of the existing dashboards' API answers stays in every Lane A package (it is cheap) | A page that no file of the package touches cannot change |
| 5 | **Rule-removal checks for wording, styling and layout** | One pass for rules that decide access, counting, validation and what a save sends — on every screen that uses a shared rule, not only the helper | Those are the rules whose silent failure costs data or trust; a wrong label is seen on screen |
| 6 | **"Every API stopped" before a migration** | A migration may be applied while an API on *older* code is running. The hard rule that stays: **no API on the new code starts before its migration is applied**. The before/after comparison covers the schema, every table's row count, and row checksums of the tables the migration touches | Every migration is additive with defaults; older code ignores new columns and tables (shown in F-4 and F-5). This removes the most frequent wait |
| 7 | **Long documentation entries** | At most ten lines per package in `status.md`; the "Last updated" line names only the latest package; the overview files get the new routes, entities and components only. Update the package's status in the backlog | The history is in git and in the reports |
| 8 | **Long reports** | One page: acceptance points (met / not met), checks run with their counts, findings and assumptions, anything the owner must decide or do, test records and their clean-up | — |
| 9 | **Re-running a whole live run after a script mistake** | Fix the script and re-run only the checks that did not run | — |

## 3. What stays in every package

1. Additive migrations only, with a trial on a throwaway LocalDB (empty, and one migration behind with data), the before/after comparison, and a line saying what fails while the migration is pending.
2. A test with a project in a private workspace the viewer cannot see: it is named, counted and hinted at nowhere.
3. A list equals its figure.
4. Every write path behind an `IProjectAccessService` guard; every flag from its batch methods.
5. Fixtures generated from the DTOs, never written by hand.
6. `dotnet build`, `dotnet test`, `ng build`, `ng test` with no new failure or warning.
7. Both themes at 4.5:1, 375 px and keyboard — one pass per package.
8. Test records named "TEST <lane> — …", cleaned up in the same run; nobody but TEST accounts notified.
9. The snapshot job stays disabled until the owner enables it.

## 4. Stop and ask — the only reasons to wait for the owner

- A migration that is not purely additive, a backfill, or a change to how existing rows are read.
- A change to who may see or change something that the work order does not describe.
- A decision the work order and its amendments do not give, when a wrong guess would be costly to undo. (A cheap guess: take it, and list it under "Findings and assumptions".)
- A new package, a package upgrade, or anything outside the lane's files.
- An outside dependency that is missing (Section 7).
- Another lane's uncommitted migration.

**Packages that keep a short plan first** (one page, owner answers once), because they depend on something outside the code or reshape existing data: O-3 (Microsoft's documentation, redirect addresses), ST-1 (existing workspace–plan link), CM-1 (another system's table), MM-1 (the ConverterAPI), RV-1 (database views and a read-only login).

## 5. Running three lanes

The rules of `KUmmand-Center-Backlog.md` Section 4 stand (one folder and branch per lane, one migration in flight, rebase and re-test before the report, separate ports, stay in the lane), with Section 2 rule 6 above for migrations. The pairs of its Section 5 that must not overlap still must not.

Three lanes at once is needed to reach the date. The owner's part per package is: read a one-page report, look at the screen, commit, and (for a migration) say yes. Budget about 20 minutes per package, four to six packages a day.

## 6. Schedule

Hours are elapsed working hours at the measured pace with the rules above. Lane A is measured; lanes B and C are scaled from the backlog's hours by the measured ratio and are rougher.

| Lane | Packages, in order | Hours | Working days | Target |
|---|---|---|---|---|
| **A — Dashboards** | F-8 step 2 (4.5) → DB-1 (2) → PC-1 (3) → DB-2 (2.5) → W-1 (6) → W-2 (2.5) → W-3 (6) → W-4 (5) → W-5 (6) → W-6 (3.5) → DB-3 (5) | 46 | 5 | Wed 16 Dec |
| **B — Workspaces, actions, projects** | ST-1 (3.5) → CM-1 (3.5) → CM-2 (2.5) → ST-2 (2.5) → RV-1 (2) → MM-1 (2.5) → MM-2 (5) → MM-3 (3) → MM-4 (3) → MM-5 (5) → MM-6 (4) | 36.5 | 4 | Tue 15 Dec |
| **C — Outlook add-in** | O-1 (3) → O-2 (3) → O-3 (7) → O-4 (3) → O-5 (5.5) → O-6 (4.5) | 26 | 3 | Mon 14 Dec, then client testing |
| Optional | W-7 Roadmap scenario mode | 5 | 0.5 | Thu 17 Dec |
| **Total** | 29 packages (+1 optional) | **108.5** (+5) | | |

| Day | Lane A | Lane B | Lane C |
|---|---|---|---|
| Wed 9 | F-8 step 2 | ST-1 (after F-8 step 1 is committed) | O-1 |
| Thu 10 | DB-1, PC-1, DB-2 | CM-1, CM-2 | O-2, O-3 plan and start |
| Fri 11 | W-1, W-2 | ST-2, RV-1, MM-1 | O-3 |
| Mon 14 | W-3, W-4 start | MM-2, MM-3 | O-4, O-5 |
| Tue 15 | W-4, W-5 | MM-4, MM-5 | O-5, O-6 |
| Wed 16 | W-6 with the full live pass, DB-3 | MM-6 | Testing in the Outlook clients |
| Thu 17 | W-7 (optional), fixes | Fixes | Fixes |
| Fri 18 | Owner's end-of-project changes; final merge of the lanes | | |

Two days of margin (17 and 18 December) and the weekend of 12–13 December are the only slack. A lane that slips by more than a day should drop to its required packages: W-7 first, then DB-3, then RV-1.

## 7. What must come from outside — ask for all of it today

These cannot be compressed by any process change, and each blocks a package on the day shown.

| Needed | From | Blocks | By |
|---|---|---|---|
| Redirect addresses on the app registration for the add-in | IT (Entra) | O-3 sideload test | Thu 10 |
| The `CMT_ActionsInbox` table definition, or leave to read it | Committees system owner | CM-1 | Thu 10 |
| Agreement on the notes formats (converted, dismissed) | Committees system owner | CM-2 go-live | Tue 15 |
| The ConverterAPI's production address and key; three sample minutes; the sample file in the reference folder | ConverterAPI owner; owner | MM-1, MM-2, MM-6 | Fri 11 |
| The read-only login for the chatbot views | DBA | RV-1 go-live | Fri 11 |
| Microsoft 365 admin upload of the add-in for a pilot group | Microsoft 365 administrator | O-6 | Tue 15 |
| Decisions: drag-and-drop order (WO-15 Q8), completion shown with "Actions done" (Q15), private workspaces in the chatbot views (Q17) | Owner | DB-3, PC-1, RV-1 | Before each starts |

## 8. The prompt for every package

```
Read Docs/Fast-Track-to-18-Dec.md first: it sets how to work and overrides the process
sections of the work order. Then read <work order file> including its amendments.
Work on package <ID> only. If another session is building in this folder, I will name
its package; use your own build output folder and API port <port>.

Build it now, backend and frontend in one run. Do not wait for a plan approval; stop and
ask only for the reasons in Section 4 of the fast-track file. Run the checks of its
Sections 2 and 3. If the package has a migration, tell me before creating it and again
before applying it.

Finish by committing your own files under the "Commits by the session" rules at the top of
the fast-track file (summary yyyy-mm-dd-hhmm-<ID>-01, local time), then give me the
one-page report with the commit's hash, and update this package's status in
Docs/KUmmand-Center-Backlog.md. Do not start the next package.
```

For O-3, ST-1, CM-1, MM-1 and RV-1 add: "Give me the one-page plan first and wait for my answers."
