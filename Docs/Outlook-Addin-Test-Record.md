# KUmmand Center — Outlook add-in: test record

> WO-2026-13 O-6, O-6-02. Last updated: 2026-12-10.
> Written for the owner, Digital Services IT and whoever runs the pilot tests in Outlook.
>
> **Status on 2026-12-10:** the automated cases have been run on the O-6 code (section 3) and, for the assignee lookup
> moved into a request body, on the O-6-02 code (section 3.2). **None of the cases in real
> Outlook (section 2) has been run yet: they wait on IT's four redirect addresses** (`Outlook-Addin-Deployment.md`,
> section 3). Until they are run, no case in section 2 counts as passed.

| Field | Value |
|---|---|
| Code | commit `2026-12-10-1102-O-6-02` (O-6-02: the assignee lookup by POST), on `41e4deb` (W-4); O-6 = `2026-12-10-0745-O-6-01` (`2a3ae22`), on `440a199` (O-1 … O-5 and the W packages before it) |
| Database | ActionsCenter — WO-2026-13 AM-1: TEST accounts and TEST records only, soft-deleted after each run; nobody real notified |
| Clients (Q3) | Outlook on the web (Microsoft 365), new Outlook for Windows, classic Outlook for Windows (Microsoft 365), Outlook for Mac. Not Outlook mobile, not compose mode |
| Manifest | add-in only (XML), `frontend/outlook-addin-manifest/manifest.production.xml` — read surface, `ReadItem`, Mailbox 1.8 |
| Results | **Passed** · **Failed** (with the reason) · **Not supported** (with the reason) · **Not yet run — waiting on IT** |

---

## 1. How to run the real-Outlook cases (once IT has added the redirect addresses)

1. Deploy to the pilot group as `Outlook-Addin-Deployment.md` section 6 says, or sideload `manifest.production.xml` for
   one tester.
2. Testers: one person who holds `OutlookAddin.Use`, `ActionItems.Create` and `Projects.Create`, manages one Active
   project and is on a workspace's Project Managers list; one person without `OutlookAddin.Use` (a User Permission
   Override with Type Revoked). Use a TEST workspace; soft-delete what you create afterwards.
3. Test e-mail: from a colleague, three attachments — a PDF, an Excel file and one of a refused type (e.g. `.zip`) —
   plus one inline image; a second, plain e-mail; one protected e-mail (sensitivity label with encryption); one meeting
   request.
4. Fill in each cell of section 2 with Passed / Failed / Not supported and the date and tester's initials; a Failed
   cell gets a line in section 2.3 with what was seen.

## 2. Real Outlook — per client

### 2.1 Cases

| # | Case | What to do | Expected |
|---|---|---|---|
| S1 | Sign-in, already signed in to Microsoft 365 | Open the pane for the first time on this client | Home shows "From this e-mail" without asking for a password (NAA, silent) |
| S2 | Sign-in with Microsoft, first consent | A tester who never used it, or after Sign out | "Sign in with Microsoft" → Microsoft's own window → home |
| S3 | Sign-in without NAA | A client build without NestedAppAuth 1.1 (older classic Outlook) | "Sign in with Microsoft" opens the Office dialog; the dialog closes by itself; home |
| S4 | KUmmand Center account | "Use a KUmmand Center account", e-mail and password | Home |
| S5 | No permission | The tester with `OutlookAddin.Use` revoked | "You do not have access to the Outlook add-in. Ask your administrator for the OutlookAddin permission." — no error pop-up |
| S6 | Sign out | Sign out in the pane footer | The sign-in screen; no silent sign-in straight back |
| C1 | Create action item | Test e-mail → Create action item → tick the PDF and the Excel file → Create | The item with source Email; the two files attached, the refused one listed with its reason; Open in KUmmand Center shows it with "Created from e-mail" |
| C2 | Add action item to a project | Same e-mail → Add action item to a project → the Active project → Create | The item in the project's General milestone (or the one chosen) |
| C3 | Create project | Same e-mail → Create project → Create | A Draft project; the files listed with "Files are not kept on a project" and not sent |
| C4 | Already in KUmmand Center | Back on home for the same e-mail | The three records listed; a second Create action item asks "An action item was already created from this e-mail …" |
| P1 | Pinned pane | Pin the pane; select the second e-mail; open a form, type, select another e-mail | Home re-reads the new e-mail; an untouched form is dropped; a changed form asks "Discard and show the new e-mail" / "Keep this form" |
| P2 | Protected message | Select the protected e-mail | The paths stay; the text and the attachments are said to be unreadable; Create still works without them |
| P3 | Unsupported item | Select the meeting request; then open a reply in compose | Meeting request: a sentence that this item cannot be used, no paths. Compose: the button is not offered (the manifest has a read surface only) |
| M1 | Shared mailbox / delegated mailbox | Open an e-mail in a shared mailbox, then in a mailbox the tester has delegate access to | **Expected: the add-in's button is not offered there** — the manifest does not declare `SupportsSharedFolders` (Microsoft: false by default; shared folders need requirement set 1.8, shared mailboxes 1.13). Record "Not supported" once seen |
| T1 | Office theme | Switch Outlook between light and dark | The pane follows; text readable in both |

### 2.2 Results

| # | Outlook on the web | New Outlook for Windows | Classic Outlook for Windows | Outlook for Mac |
|---|---|---|---|---|
| S1 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| S2 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| S3 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| S4 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| S5 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| S6 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| C1 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| C2 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| C3 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| C4 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| P1 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| P2 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| P3 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| M1 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |
| T1 | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT | Not yet run — waiting on IT |

### 2.3 Failures and notes from the real-Outlook runs

None yet — nothing has been run.

### 2.4 What the automated runs already cover for each case (not a substitute for section 2.2)

| # | Covered by (section 3) | Not covered until real Outlook |
|---|---|---|
| S1–S4, S6 | O-3 browser pass: MSAL 3.30.0's real nestable client over a fake NAA bridge, the Office dialog path, the local account, Sign out | Microsoft's real NAA broker, Entra ID consent, the redirect addresses, each client's dialog |
| S5 | O-3 browser pass (403 → the access screen); live API run (403 on every route with Use revoked) | — |
| C1–C4 | Live API run on ActionsCenter (three conversions, files, links, the web pages' answers); O-5 browser pass (the three forms in a fake Outlook mailbox, Q8, a lost answer) | Reading real attachments through `getAttachmentContentAsync` on each client |
| P1, P3 | O-4 and O-5 browser passes (`ItemChanged`, discard / ask, busy while saving; meeting, compose) | Each client's own pinning and selection events |
| P2 | O-4 browser pass (failed body and attachment reads → the paths stay) | How each client reports a protected item (Microsoft documents no flag) |
| M1 | — (manifest reading only) | Everything |
| T1 | O-3 browser pass (`officeTheme` → the pane's theme), contrast at 4.5:1 in both themes in every pass | Each client's theme values |

---

## 3. Automated runs on the O-6 code

| Run | What | Result |
|---|---|---|
| Backend suite | Every test of `ActionTracker.Tests` on HEAD + O-6 (13 new: `OutlookAddinHardeningTests` 10, `OutlookAddinHardeningIntegrationTests` 3) | **2,043 / 0** |
| Frontend specs | Full Karma on HEAD + O-6 (the copy built from `git archive` 440a199 plus only the O-6 files) | **1,418, 1,417 pass** — the one failure is the stale `App should render title` (an old scaffold spec, failing on every run since 2026-02) |
| Live API run (2) | API from this code on port 7143 against ActionsCenter, TEST accounts, 2026-12-10 02:25–02:27 UTC | **69 / 69** — the list in section 3.1 |
| Live API run (1) | The same script before two checks were added (the project's submit to Active and the lead PM's web read of the project item; the project stayed Draft), 02:13–02:15 UTC | 67 / 67 |
| O-6 browser pass | Old build (440a199) against new on a mocked API whose answers are checked against the DTOs (420 answers): action item and project pages with and without an e-mail, the confirm dialog, contrast in both themes, print, keyboard, 375 px | **48 / 48** in each of three runs (a fourth did not start: the previous run's Chrome still held its port); negative control: on the build before the last layout fix its four icon checks fail and the other 44 pass |
| O-5 browser pass, rerun | O-5's harness (fake Outlook mailbox, stateful mock), copied and adapted only where O-6 changed the contract: the mock answers `POST /links` (GET 405), its create counter leaves the links POST out, its "no e-mail content outside Create" check now also reads the links body; three O-6 checks added (links only by POST with the id in the body; no address carries a message id; every convert payload carries `client`); the red-button exemption removed | **122 / 122** (O-5: 119) |
| O-4 browser pass, rerun | O-4's harness, copied and adapted to `POST /links` (the id read from the body); the red-button exemption removed; its contrast probe given O-5's exclusion of check boxes and radio buttons (a first rerun measured a radio's hidden value "on" — the project form gained radios in O-5, after O-4's harness was written) | **106 / 106** — the shared dialog's buttons now pass without an exemption |
| O-3 browser pass, rerun | O-3's harness (sign-in paths over MSAL's real nestable client and a fake NAA bridge, the Office dialog, the local account, the access screen, the production build outside Outlook, no token in any address or the console), copied; only its three checks of O-3's first home list — which O-4 replaced; O-4's P1 / P8 / P9 check the paths now — reduced to "home reached" | **144 / 144** |
| Rule-removal mutations | One per O-6 rule — backend 15: the Use policy, the rate limit on each convert route, the limit, the window, one bucket per user, the limiter's place after authorization, the 429 status, `Retry-After`, links back to the query / to GET, the client value, the file counts, the log line, e-mail content in the log; frontend 14: links by POST, `client` sent / kept / outside Office, the e-mail line (text as HTML, record type, stale line, received date, address fallback, `aria-expanded`), the two pages, the Roles UI (two). `--err-fill` is checked by the browser pass (old 3.76:1 fails, new 4.83:1 passes) | **29 / 29 killed**; the six e-mail-line mutants rerun on the final layout (icon inside the toggle): 6 / 6 killed |
| Production build | 440a199 against O-6 | Initial JavaScript byte for byte the same apart from the lazy chunks' file names it names (816,390 bytes both); styles +43 bytes (`--err-fill`); lazy chunks +5,960 bytes; build warnings 15 = 15 |

### 3.1 Live API run (2) — what was checked

- **Routes:** every add-in route and `/api/email-links` 401 without a sign-in; `GET /links` 405; `POST /links` with the id
  only in the address 400; every add-in route 403 with `OutlookAddin.Use` revoked for one TEST person (that 403 on a
  convert route is not counted by the rate limit); back with Use restored.
- **Context and targets** for seven TEST personas (checker, team member, VP, lead PM, viewer, sponsor, outsider): only
  the private TEST workspace's admins / members get it as a target; upload rules as `DocumentService` has them.
- **Conversions:** a standalone item with three files (the PDF attached, a `.txt` and an empty file skipped with the
  upload route's reasons); a project (Draft, its file skipped) submitted to Active; an item in that project by its lead
  PM, reached only through the project role (placed in the General milestone, "added after approval"). The web GETs and
  the document list show the same records.
- **Reads:** milestones and assignees as the web form's; `links` per persona (3 / 3 / 3 / 2 / 2 / 2 / 0 — the outsider's
  answer names nothing); `/email-links` per persona (the outsider and the project-only PM get what a made-up id gets).
- **Refusals:** a Saturday planned end and a lead PM not on the PM list give the web route's 400; a Team Member gets 403
  on the project route.
- **Rate limit:** the 31st counted convert request of one person (both routes together) is the first 429, with
  `Retry-After` and the reason; a valid conversion over the limit creates nothing; the reads stay open; another person
  is not limited.
- **Database and log:** three `EmailLinks` rows with the text kept without markup, none for the refused request;
  exactly three conversion log lines with the client and file counts; two rate-limit warnings with the user id only;
  **nothing of the e-mail anywhere in the API's log** (message id, subject, sender, text, file names); no token in it.

### 3.2 Runs on the O-6-02 code (the assignee lookup by POST)

| Run | What | Result |
|---|---|---|
| Backend suite | Every test of `ActionTracker.Tests` on 41e4deb + O-6-02 (2 new in `OutlookAddinHardeningTests`: the lookup is a POST bound from the body only; no add-in route reads anything of the e-mail from the address; `OutlookAddinIntegrationTests` moved to POST bodies, plus GET 405, a place or addresses in the query ignored) | **2,122 / 0** (W-4: 2,120) |
| Frontend specs | Full Karma on 41e4deb + O-6-02 (the service spec checks the POST, its body and an empty address; the form spec checks that no request address carries an `@`) | **1,492, 1,491 pass** — the one failure is the stale `App should render title` |
| O-5 browser pass, rerun | O-5's harness again, adapted only where O-6-02 changed the contract: the mock answers the POST (GET 405), C1 reads the addresses from the body; two checks added (every assignee lookup a POST with nothing in its address; no request address carries an e-mail address) | **124 / 124**; negative control: the O-6 build fails C1 (its lookup is a GET with the addresses in the address) |
| Live API run (3) | API from this code on port 7143 against ActionsCenter, TEST accounts, 2026-12-10 06:39–06:40 UTC; nothing created (the lookup only reads) | **24 / 24**: 401; GET 405, also with addresses in the query; a form body 415; the workspace pool = the web form's, the TEST team member assignable, a person outside the pool answered like a made-up address; a project's pool = its assignable users (a real project the TEST checker may add items to — only the count logged); both places, neither, 51 addresses (also in one string) 400, 50 → 200; a workspace that is not a target 404; a place only in the query 400, addresses in the query beside a body ignored; four more personas reach the route; **none of the addresses sent in a body is in the API's log** |
| Rule-removal mutations | backend 5 (the lookup back to GET; POST bound from the query; a GET beside the POST; addresses or the workspace also read from the query); frontend 4 (the service back to GET; the addresses also in the address; the body without the place; a project sent as a workspace) | All killed |
| Production build | 41e4deb against O-6-02 | initial JavaScript the same after normalising lazy chunk names (816,390 bytes both), styles equal, lazy chunks −46 bytes, warnings 15 = 15 |

---

## 4. O-1 … O-5 acceptance points on the O-6 code

| Package | Acceptance point | Evidence (section 3) | Result |
|---|---|---|---|
| O-1 | Without `OutlookAddin.Use` every route is 403 | Live run; `OutlookAddinIntegrationTests`; reflection test | Passed |
| O-1 | Every listed target accepts the create, an unlisted one refuses it (six kinds of user) | `OutlookAddinIntegrationTests` (seven kinds); live run (seven personas) | Passed |
| O-1 | `links` shows a private workspace's record to its members only | Live run (outsider 0, names nothing); integration tests | Passed |
| O-1 | `targets/assignees` reveals nothing about an address outside the pool | Live runs (O-6; O-6-02 with the addresses in the body); integration tests | Passed |
| O-2 | A record differs from a web one only in source and link (notifications, audit fields, flags) | `OutlookAddinConversionIntegrationTests`; live run (web GETs; TEST recipients only) | Passed |
| O-2 | A refusal carries the web route's status and message | Conversion tests case by case; live run (two 400s, one 403) | Passed |
| O-2 | A 12 MB file is skipped with a reason, the record exists with the others | Conversion tests | Passed |
| O-2 | A body over the limit is cut and kept in full | Conversion tests | Passed |
| O-2 | A non-member of a private workspace cannot create into it and learns nothing | Conversion tests; live run (targets) | Passed |
| O-3 | Sideloaded in Outlook on the web and new Outlook, a signed-in user reaches home without a password | Section 2, S1 | **Not yet run — waiting on IT** |
| O-3 | With NAA unavailable the dialog path signs in | O-3 browser pass (fake host); section 2, S3 in real Outlook | Automated part passed (O-3 rerun 144 / 144); **real Outlook not yet run — waiting on IT** |
| O-3 | A user without the permission sees the access screen | O-3 browser pass; live run (403) | Passed |
| O-3 | No token in a URL, a log line or the console | O-3 browser pass; live run (API log) | Passed (automated); each client's own logging with the pilot |
| O-3 | The main app's initial bundle unchanged in size | Production build: initial JavaScript the same as 440a199 apart from the lazy chunks' file names (O-3's own +2.3 kB transfer was accepted by the owner on 2026-12-09) | Passed |
| O-4 | Pinned: another selection refreshes card and links, discards an untouched form; a changed form asks | O-4 browser pass (fake mailbox); section 2, P1 | Automated part passed (O-4 rerun 106 / 106); **real Outlook not yet run — waiting on IT** |
| O-4 | Usable at 320 px, by keyboard and screen reader (focus on each heading) | O-4 and O-5 browser passes (320 / 375 / 450 px, keyboard, focus on each heading, names and live announcements read from the page — no screen reader was run) | Passed (automated); screen reader with the pilot |
| O-5 | From one e-mail with three attachments: an item with two, an item in an Active project, a Draft project; all three under "Already in KUmmand Center" | O-5 browser pass (mock); live run (the same three through the real API); section 2, C1–C4 | Automated part passed (O-5 rerun 122 / 122; live run 69 / 69); **real Outlook not yet run — waiting on IT** |
| O-5 | Without `Projects.Create` no project path; managing no project, no "Add to a project" | O-5 browser pass; pane specs; live run (targets) | Passed |
| O-5 | Specs on generated fixtures for defaults, validation, partial files, the duplicate notice, a lost answer | Karma (pane specs) | Passed |

---

## 5. Security review

| Item | How it is ensured | Evidence | Result |
|---|---|---|---|
| Framing only on the pane's pages | `public/web.config`: the three outbound rules (no `X-Frame-Options`, `frame-ancestors` limited to Microsoft's domains, `Cross-Origin-Opener-Policy: unsafe-none`) carry the precondition `OutlookAddinPage`; every other page keeps the site's headers | The precondition's pattern tested against 16 addresses: the six pane addresses (`/outlook-addin`, `/`, `/home`, `/auth-dialog`, `?mock=1`, `assets/outlook-addin/commands.html`) match; ten others (`/outlook-addin-x`, `/outlook-addinevil/home`, `/x/outlook-addin`, the root, action / project / login / dashboard pages, the add-in's icon, the API's `/api/outlook-addin/context`) do not — 16 / 16. The IIS server itself is checked by IT with the production deployment (deployment guide section 4) | Passed (configuration); on IIS: with the roll-out |
| E-mail text never rendered as HTML | The pane and the web app's e-mail line put e-mail values only through Angular interpolation; no `innerHTML`, `outerHTML`, `insertAdjacentHTML`, `document.write` or `bypassSecurityTrust*` in `features/outlook-addin`, `shared/components/email-origin` or `EmailLinkService`; the server keeps the text cleaned of markup (`EmailText.Clean`) | Search of the code (none found); specs feed `<b>` and `<script>` text and find it shown as text; O-6 browser pass (the kept text with markup shown literally, no element made from it) | Passed |
| Tokens absent from addresses and logs | MSAL's tokens travel in the `Authorization` header; the Office dialog returns the token by `messageParent`, checked for origin and shape, never in an address; the pane and the e-mail line log nothing (no `console.*`) | O-3 browser pass (every request address and the console; rerun 144 / 144); live run (no token in the API log) | Passed |
| Message id kept out of addresses (owner decision 1) | `POST /api/outlook-addin/links` with `{ internetMessageId }` in the body; GET 405; a query value is never read | `OutlookAddinHardeningTests` (bound from the body only); live run (405; id only in the address → 400); O-4 / O-5 reruns (no address carries a message id) | Passed |
| E-mail addresses kept out of addresses (O-6-02, owner decision) | `POST /api/outlook-addin/targets/assignees` with `{ workspaceId \| projectId, emails }` in the body (`AssigneeTargetsQueryDto`; JSON only — a form body 415); GET 405; a query value is never read; the pane's `OutlookAddinApiService.assignees` posts the body | `OutlookAddinHardeningTests` (bound from the body only; no add-in route reads from the address more than `kind`, `search`, `page`, `pageSize` and the milestones' project id); `OutlookAddinIntegrationTests` (405; a place or addresses in the query ignored; the 400s at the same limits); pane specs (no request address carries an `@`); O-5 browser rerun (every assignee lookup a POST with nothing in its address; no request address carries an e-mail address); O-6-02 live run (none of the addresses sent in a body appears in the API log) | Passed |
| Nothing of the e-mail in a log | One Information line per conversion: user id, record type and id, files attached / skipped, client (`ConversionLogRules`); a 429 logs the user id only | `OutlookAddinHardeningIntegrationTests` (Serilog events carry none of the e-mail's values); live run (the whole API log searched for the message id, subject, sender, text and file names: none) | Passed |
| Limits enforced on the server | Request size 64 MB (`RequestSizeLimit`); files through `DocumentService` (10 MB, the extension and content-type lists, 10 per record, none on a project); message id ≤ 500, conversation id ≤ 500, sender address ≤ 320; description cut at its column; kept text ≤ 100,000; assignee addresses ≤ 50; project search ≤ 100, page size ≤ 50 | `OutlookAddinIntegrationTests`, `OutlookAddinConversionIntegrationTests`, `EmailConversionRulesTests`; live run (files skipped with the upload route's reasons) | Passed |
| `OutlookAddin.Use` on every route | Class policy on `OutlookAddinController`; the convert routes also need the web create policy | `OutlookAddinHardeningTests` (reflection over every action: the policy, no `[AllowAnonymous]`); live run (401 / 403 on every route) | Passed |
| Rate limit (Q11, owner decision 2) | `OutlookAddinRateLimiting`: 30 per signed-in user in any 10 minutes over both convert routes, sliding window of ten segments, no queue; after `UsePermissionEnforcement` | `OutlookAddinHardeningTests` (options, partition, only the convert routes); `OutlookAddinHardeningIntegrationTests` (the 31st is 429 with `Retry-After`, nothing created, another user free, 403s not counted — **the 30 counted requests are all refused by the route itself (400), so a refused request counts**); live run (the same on ActionsCenter) | Passed |
| Private workspaces | Targets, links and `/email-links` load each record through its own query filters | Integration tests; live run (outsider and project-only PM answered as a made-up id) | Passed |

**Open points (owner):**
- **A request the convert route refuses still counts towards the rate limit** once it has passed sign-in and the
  permission policies — a bad payload, a refused field (a Saturday planned end, a lead PM not on the list), a place that
  is not a target. The limit is 30 tries per person in 10 minutes, not 30 records: someone who corrects a form many
  times can reach it and then waits. Requests refused by sign-in (401) or a policy (403) are not counted.
- The rate limit's counts live in each API process's memory: a restart, or a second instance behind a load balancer,
  counts again from zero.
- The client in the log line is the platform `Office.onReady` reports, sent by the pane; the server keeps only one of
  Office's platform names, otherwise `unknown` — a caller could send another known name. `OfficeOnline` covers both Outlook on the web and
  the new Outlook for Windows.
- Shared and delegated mailboxes are not offered (case M1; the user guide says so since O-6-02). Supporting them is a
  manifest change (`SupportsSharedFolders`) plus a decision on whose record it is; Q3 left them out.
- (Closed by O-6-02: the e-mail's addresses in the assignee lookup's query string — now in the body of a POST.)

---

## 6. Test records and their clean-up

Both live runs used the existing TEST set (seven TEST accounts, the private "TEST — F-1 workspace"), switched on at
the start and off at the end of each run.

| What | Run 1 (02:13 UTC) | Run 2 (02:25 UTC) | After the runs |
|---|---|---|---|
| Projects | PRJ-2026-071 (Draft) | PRJ-2026-072 (submitted → Active) | Both soft-deleted |
| Action items | ACT-090 (standalone), ACT-091 (in the project) | ACT-092, ACT-093 | All four soft-deleted |
| `EmailLinks` rows | 3 | 3 | All six removed by SQL, as after O-2's live check (TEST rows of the run, no user data; the table has no soft delete) |
| Documents | 1 | 1 | Both deleted through the documents route (none of the run's files left) |
| Permission overrides (Use revoked on the TEST outsider) | 1 | 1 | Both soft-deleted |
| Project approval request (the operational submit's own record) | — | 1 | Soft-deleted |
| TEST accounts | on → off | on → off | Seven, inactive, no role; the TEST workspace inactive and private |

Notifications since 02:12:34 UTC: in-app and e-mail only to TEST addresses (`test.…@test.invalid`) — 0 to anyone else
(read-only query after the runs). The e-mail log records those e-mails as Failed (delivery from this environment fails;
known before O-6).

**O-6-02 live run (06:39–06:40 UTC):** nothing was created — the assignee lookup only reads; no permission override
was needed. The TEST set was switched on at the start and off at the end: afterwards seven TEST accounts, inactive, no
role; the TEST workspace inactive and private, no live project or item in it; no `EmailLinks` row; every override on a
TEST account soft-deleted (none added). One real project's assignee list was read by the TEST checker to compare it with
the web form's — only its size (57) was logged. Notifications and e-mails since 06:39:02 UTC: none (read-only query).
