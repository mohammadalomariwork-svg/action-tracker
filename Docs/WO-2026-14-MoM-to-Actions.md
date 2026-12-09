# Work Order WO-2026-14 — Meeting Minutes to Actions

**Upload a meeting's minutes (MoM) to a project, let the AI document-parsing API read them, review what it found, and create the action items**

| Field | Value |
|---|---|
| Application | KUmmand Center (KU Action Tracker) |
| Requested by | Mohammad Khalifa Al-Omari — Enterprise Applications, Digital Services |
| Executor | Claude Code, one work package (or one step of it) per session |
| Date / status | 9 December 2026 — Draft for owner review |
| Source | Owner's request of 9 December 2026; `ConverterAPI Documentation.pdf` (December 2026); `ExtractData Sample - Committee Documents.txt` |
| Reference files | `Docs/WO-2026-14-MoM-to-Actions/reference/` — the two files above. **The sample `.txt` must be there before MM-2 starts: its three parts are used word for word** |
| Code baseline | commit `5b5d2ba` (2026-12-09) plus the uncommitted WO-2026-12 F-8 step 1 work in the tree |
| Companions | `Docs/WO-2026-12-Executive-Dashboard-Widgets.md` (F-5 gave action items their `Source`; this work order uses it). `Docs/WO-2026-13-Outlook-Add-in.md` — independent, not built at this baseline |

**The request:** in a project, a user uploads the minutes of a meeting. The ConverterAPI's Extract Data call reads the document and returns the meeting, its attendees, discussion items, decisions and action items as JSON. The user reviews the proposed actions, corrects owner and date, and converts the ones they choose into action items of the project.

**The one principle:** the AI proposes, a person confirms. Nothing the model returns becomes an action item, an assignment or a notification until a user who manages the project has looked at it and pressed Create. Every action item is created by the existing `ActionItemService` under that user's rights.

---

## 1. How to run this work order

Same cycle as WO-2026-11 (`Docs/WO-2026-11-Closeout-and-Backlog.md` §4):

> Read `Docs/WO-2026-14-MoM-to-Actions.md`. Work on package **<ID>** only. First give me a plan: what you found in the code and in the two reference files; the decisions you need from me; the steps and the migration, if any. Wait for my answers. Then build, following Section 6, and stop at the Section 7 stop conditions. Do not start the next package.

Each package ends with a report against its acceptance points, the rule-removal checks and the documentation files. Owner check → commit → migration → restart.

---

## 2. Baseline — what exists today

| Need | Exists today (checked at the baseline) | Gap |
|---|---|---|
| Where an action came from | `ActionItem.Source` (`ActionSource`: Manual / **Meeting** / Email / ProjectMilestone), `SourceReference` (≤ 200, e.g. "MoM 03-Nov"), `SourceDate` (not after today) — `ActionItemSourceRules`, on `ActionItemCreateDto` | Nothing sets Meeting automatically; no record of the meeting itself |
| Create an action item in a project | `IActionItemService.CreateAsync(ActionItemCreateDto, userId, ct)`: title ≤ 255, description ≤ 5,000, at least one assignee, priority (Low / Medium / High / Critical), required planned end on a working day, optional milestone (none → the General milestone, AM-2), dates inside the milestone, tags, notifications. Allowed on Draft, Active and On Hold projects for whoever manages the project (`ProjectAccess.CanManageItems`) | A way to create several from one reviewed list, with a result per row |
| Who can be assigned | `GET /api/projects/{id}/assignable-users` (`ProjectPeopleController` → `GetAssignableUsersAsync`): `AssignableUserDto` (id, name, e-mail, org unit) | Matching an owner written in the minutes ("Dr. Ahmed", "IT Department") to that pool |
| Files | `DocumentService`: bytes in the database (`Document.Content`), 10 MB, `.pdf .doc .docx .xls .xlsx .ppt .pptx`, 10 per record, the owning record checked on every call. **Files on the project itself are closed since 2026-12-08** (`ProjectFilesClosedMessage`); new files belong to a status update or a decision | A record for the minutes file to belong to |
| Decisions | `ProjectDecision` — a decision the project **needs** (Pending → Decided / Withdrawn), with an owner | Minutes hold decisions already **taken**. They are a different thing (Q9) |
| Background work | Hangfire 1.8, own schema `HangFireKUmmand`; used only through Data Sync (`IDataSyncJobHandler`, `IDataSyncScheduler` with a no-op variant for tests); `IBackgroundContext` tells a job from a request | A queue for one-off jobs per upload |
| Secrets | `ISecretProtector` (`DataProtectionSecretProtector`); `MailServerConfig.EncryptedPassword` with an Admin Panel page is the pattern. `appsettings.json` in the repository holds other secrets today | A place for the ConverterAPI key that is not the repository |
| Calling another HTTP service | No `HttpClient` use was found in the API, Application or Infrastructure projects (the search was not exhaustive — confirm in the MM-1 plan) | A typed client |
| Project page | `project-detail` hosts sections as components: Gantt, people, risks, status updates, decisions, milestones, dependencies, schedule changes | A Meetings section |
| In-app notifications | `NotificationService` works; production e-mail delivery is failing (close-out, owner action 1) | "Your minutes are ready for review" |

---

## 3. Open questions — confirm before starting

A plan reports its findings but does not wait for a decision a default already gives.

| # | Question | Default | Affects |
|---|---|---|---|
| Q1 | Which ConverterAPI server does production use? Both documents name `https://devbot.ku.ac.ae/OConverter` (written `/oconverter/` in the sample) — a development host. | A setting, never a constant. Development and testing use devbot. **Production address: no default — needed before MM-6's deployment notes** | MM-1, MM-6 |
| Q2 | Where does the API key live? | In the database, encrypted with `ISecretProtector`, entered in a new Admin Panel page (the Mail Server Configuration pattern). Never in `appsettings.json`, never in the repository, never sent to the browser (the page shows only "key set"), never in a log | MM-1, MM-4 |
| Q3 | May minutes of every project be sent to the ConverterAPI and, from there, to the AI model its administrator configured? Minutes can be confidential, and private workspaces exist. | Yes, when an administrator has enabled the feature. The upload dialog says in one sentence where the document goes. If the answer comes back with `is_confidential = true`, the review screen shows a notice; nothing is blocked. The model is the server's own (the `model` field is not sent) | MM-1, MM-4 |
| Q4 | Who may import minutes? | Whoever manages the project while it accepts items (`CanManageItems`: lead and additional PMs, workspace admins, Admin, PMO Head; Draft, Active, On Hold), holding `Projects.Edit`. Converting also needs `ActionItems.Create`. Reading the Meetings section: anyone who sees the project, with `Projects.View`. **No new user permission.** The settings page gets a new area `DocumentAi` (View / Edit), granted to Admin only | MM-1, MM-2, MM-3 |
| Q5 | Which file types and sizes? | `.pdf` and `.docx`, up to 10 MB — the overlap of `DocumentService` and the API. A scanned PDF works (the API reads it with its vision model). Images (`.png .jpg .tif`) are **not** accepted in this version: `DocumentService` does not store images, and widening its list is a separate decision | MM-2 |
| Q6 | Which prompts and schema? | The sample's three parts (system prompt, instructions, output schema) exactly as written, as the sample instructs, stored as embedded text files with a version label saved on each import. A shorter minutes-only schema is not built unless testing in MM-6 shows a need | MM-2 |
| Q7 | The document is not minutes (`document_type_id` ≠ 2 or `committee_meetings` is null) | The import ends as **Failed** with "This document was not recognised as meeting minutes." The file is kept on the record; nothing is proposed | MM-2 |
| Q8 | Is anyone assigned automatically? | No. An owner written in the minutes is matched to the project's assignable users. Exactly one match → pre-selected for the reviewer to confirm. Several or none → the reviewer chooses. A person outside the pool is never added to the project by this feature | MM-3, MM-5 |
| Q9 | What happens to the decisions and discussion items in the minutes? | Kept and shown read-only on the meeting record. **Not** converted into `ProjectDecision` rows (those are decisions still to be taken). A "raise as decision" shortcut is out of scope | MM-2, MM-5 |
| Q10 | Actions the minutes mark Completed | Listed, not ticked, labelled "completed in the minutes". If the reviewer ticks one it is created as To Do like the others — the reviewer closes it in the normal way. Open → To Do; In Progress → In Progress; Overdue → To Do (the application works out overdue itself) | MM-3 |
| Q11 | An action with no date, a non-working day, a past date or a date outside the milestone | Never changed silently. The row is marked "needs a date" / shows the rule's reason and cannot be created until the reviewer fixes it. The existing rules decide; none is copied | MM-3, MM-5 |
| Q12 | The same file uploaded twice to a project; the same action in two meetings' minutes | Same file (SHA-256) → the dialog says when and by whom it was imported and asks before continuing. A proposed action whose text matches an action already created from an earlier meeting of this project is marked "possibly already tracked" and not ticked | MM-2, MM-3 |
| Q13 | Limits on use (each import costs model tokens; the ConverterAPI runs one conversion at a time) | One import in progress per project; 10 imports per user per rolling hour; both counted from the table, values in the settings. No ASP.NET rate limiter is introduced | MM-2 |
| Q14 | How long may an extraction take before it is called failed? | 30 minutes from upload (setting). The user can press Retry, which sends the stored file again | MM-2 |
| Q15 | Is the document text as the model read it (`includeDocumentText`) kept? | No. The stored file is the record; the answer's JSON is kept | MM-2 |
| Q16 | Which real minutes are used for the manual test? | **No default — the owner supplies three non-confidential samples before MM-6: one English `.docx`, one digital PDF, one scanned or Arabic PDF** | MM-6 |
| Q17 | Meetings that belong to no project (committee or office meetings → standalone actions) | Out of scope. The data model does not prevent it later (see MM-2) | – |

---

## 4. Execution order

| Order | ID | Work package | Size | Development time (hours) | Depends on |
|---|---|---|---|---|---|
| 1 | MM-1 | ConverterAPI connection: settings, encrypted key, typed client, test call | M | 6 | – |
| 2 | MM-2 | Meeting record and the import pipeline (upload, background extraction, checking the answer) | L | 12 | MM-1 |
| 3 | MM-3 | Review and convert API (proposed actions, owner matching, create with a result per row) | M | 8 | MM-2 |
| 4 | MM-4 | Frontend: settings page; Meetings section and upload on the project page | M | 8 | MM-1, MM-2 |
| 5 | MM-5 | Frontend: review and convert screen; "from meeting" on the action item | L | 12 | MM-3, MM-4 |
| 6 | MM-6 | Hardening, manual test record with real minutes, deployment notes | M | 8 | MM-5 |
| | | **Total** | | **54** | |

**Development time** is an estimate of working hours for one package run by Claude Code in the Section 1 cycle: plan, owner answers, build with tests, report, owner check, commit and migration. It is based on the pace of WO-2026-11 and WO-2026-12 in this repository (about two to three packages a working day). It does not include waiting for the production address (Q1) or the test samples (Q16), and MM-6 depends on how many corrections the real minutes call for.

---

## 5. Work packages

Every package also meets the common acceptance criteria of Section 6.7.

#### MM-1 — ConverterAPI connection: settings, encrypted key, typed client, test call

- **Data**: `DocumentAiConfig`, one row, after `MailServerConfig`: `BaseUrl` (≤ 500), `EncryptedApiKey`, `IsEnabled` (default false), `MaxWaitMinutes` (default 30, 5–120), `ImportsPerUserPerHour` (default 10, 1–100), created / updated by and at. Migration `Add_DocumentAiConfig`.
- **Permission** (Q4): area `DocumentAi`, actions `View` and `Edit` — constants in `PermissionPolicies.cs`, the next free area in `PermissionCatalogSeeder` (22 is the last one used at the baseline), Admin's grant in `DefaultRolePermissionsSeeder`. The seeder never re-adds a grant an administrator removed.
- **API** — `DocumentAiConfigController`, `/api/document-ai-config`:
  - `GET` (`DocumentAi.View`) — base URL, enabled, limits, `hasApiKey`. Never the key, in any form.
  - `PUT` (`DocumentAi.Edit`) — a missing or blank `apiKey` keeps the stored key. `BaseUrl` must be an absolute `https://` address. Enabling without a key and a URL is refused (422).
  - `POST /test` (`DocumentAi.Edit`) — calls `GetServerTime` (no key) and then `GetCapabilities` (with the key) and answers: reachable; key accepted; `documentExtensions`; `maxPdfSizeMB`; `maxPagesLimit`; whether the Start (job) calls are set up cannot be known without sending a file — say so. A failure answers what failed in the application's words (Appendix A's error table), never the raw body.
  - `GET /api/document-ai/status` (any signed-in user) — only `{ enabled }`, so the project page knows whether to offer the upload.
- **Client** — `IDocumentExtractionClient` in the Application layer, implementation in Infrastructure through `IHttpClientFactory`:
  - `GetCapabilitiesAsync`, `StartExtractAsync(file name, stream, prompts, reference)` → job id, `GetJobAsync(jobId)`, `GetJobResultAsync(jobId)`, and `ExtractAsync(...)` (the direct call) used **only** when the Start call answers 503 "jobs are not set up".
  - The key goes in `X-API-Key`. Every call also sends `X-OBase-App: KUmmandCenter` and `X-OBase-Ref: <the meeting record's id>` (the API writes them to its request log; no user name, no project name).
  - Timeouts: 100 seconds for the Start and status calls; 15 minutes for the direct call. No automatic redirect to another host. One retry on a connection failure for the status calls only — never for a Start (it would send the file twice).
  - Every answer the documentation lists is mapped to one result type: success, or a failure with a kind (`Unauthorized`, `TooLarge`, `TooLong`, `Unsupported`, `NoText`, `ModelFailed`, `Unavailable`, `JobNotFinished`, `JobExpired`, `JobNotFound`, `Invalid`) and the API's `message`. Both irregular error shapes of the documentation (the ASP.NET 400 for a missing file; `{"error":{"message","type","code"}}` for a bad key) are read without throwing.
- Confirm that `ISecretProtector`'s keys survive a restart and are the same on every server that runs the API (the mail password already depends on it). If they are not, say so in the plan — it is a stop condition.

**Acceptance** — the key is not in any response, log line, exception message or the repository (a test searches the serialised responses and the log sink for a marker key); each documented status code maps to its kind (table-driven test over recorded answers); without `DocumentAi.Edit` the write and test routes are 403; disabled or unconfigured → the status route says `enabled: false` and MM-2's upload is refused with 503 and a plain sentence.

#### MM-2 — Meeting record and the import pipeline

- **Data** (migration `Add_ProjectMeetings`):
  - `ProjectMeeting` — `Id`, `ProjectId` (required in this version; leave room for a later standalone use — Q17), `Title` (≤ 255), `MeetingNumber` (≤ 50), `MeetingDate?`, `MeetingTime` (≤ 50), `Location` (≤ 255), `Duration` (≤ 50), `NextMeetingDate?`, `Summary` (≤ 4,000), `IsConfidentialInDocument`, `Status` (`Processing` / `ReadyForReview` / `Completed` / `Failed`), `FailureKind?`, `FailureMessage` (≤ 500, the application's own sentence), `FileSha256`, `ConverterJobId?`, `PagesDone?`, `PagesTotal?`, `Warning` (≤ 2,000 — the API's `warning`), `Model`, `InputTokens`, `OutputTokens`, `Cost`, `DurationMs`, `PromptVersion`, `ExtractionJson` (the checked answer, `nvarchar(max)`), `UploadedByUserId`, `CreatedAt`, `ReadyAt?`, `CompletedAt?`, `IsDeleted`. Query filter: follows the project (hidden or deleted project → not found, back with it), plus its own soft delete. `Status` is a concurrency token.
  - `ProjectMeetingAction` — one proposed action: `Id`, `MeetingId`, `SortOrder`; **as extracted, never changed**: `ExtractedNumber`, `ExtractedDescription`, `ExtractedOwner`, `ExtractedDueDate?`, `ExtractedStatus` (1–4), `ExtractedPriority`, `ExtractedNotes`, `RelatedDiscussionItem`; **as the reviewer set it**: `Title`, `Description`, `AssigneeIdsJson`, `PlannedStart?`, `PlannedEnd?`, `Priority`, `MilestoneId?`; `State` (`Proposed` / `Skipped` / `Created`), `CreatedActionItemId?`, `CreatedAt?`, `LastError` (≤ 500). `State` is a concurrency token.
  - Document type `ProjectMeeting` added to `DocumentEntityTypes`: read with `Projects.View` by anyone who sees the meeting; the minutes file is written only by the upload route — `/api/documents` refuses upload and delete for this type (400) so the file that was read is the file that is kept; cap 1 per meeting.
- **API** — `ProjectMeetingsController`, `/api/projects/{projectId}/meetings`:
  - `GET` (`Projects.View`) — the project's meetings, newest meeting date first: title, number, date, status, uploader, counts of proposed / created / skipped actions, `canImport`, and for the uploader of a failed one `canRetry`.
  - `POST` (`Projects.Edit`, `multipart/form-data`: `file`, optional `title`, `confirmDuplicate`) — checks in this order: feature enabled (503) → project visible (404) → `EnsureCanManageAsync` and the project accepts items (403 / 409 with the existing messages) → one import in progress per project (409) → the user's hourly limit (429 with the minute it frees up) → extension and size (400) → same hash already on this project without `confirmDuplicate` (409 with who and when). Then, in one transaction: the meeting (`Processing`) and its document. Then the extraction is queued. Answers 202 with the record.
  - `GET /{id}` (`Projects.View`) — the record with its attendees, agenda, discussion items and decisions (from `ExtractionJson`, as plain text), statistics, warning, and the proposed actions. While `Processing`: pages done / total.
  - `POST /{id}/retry` (`Projects.Edit`, manage) — only from `Failed`; sends the stored file again under the same checks and limits.
  - `DELETE /{id}` (`Projects.Edit`, manage) — soft delete. Action items already created stay, with their source text; the link from them answers "the meeting record was removed".
- **Extraction job** — `IMeetingExtractionQueue` in the Application layer, a Hangfire implementation in Infrastructure, an inline / no-op one for tests (as `IDataSyncScheduler`):
  1. `StartExtractData` with the file, the three fixed parts and `outputFormat=json`; store `ConverterJobId` **before** anything else, so a re-run of the Hangfire job never sends the file twice.
  2. Re-schedule itself to ask `GetJob` no more often than every 5 seconds (10–15 is fine); store `pagesDone` / `pagesTotal`.
  3. `done` → `GetJobResult` → check the answer (below) → `ReadyForReview` and an in-app notification to the uploader ("Minutes of <title> are ready for review", linking to the project's meeting). `failed`, a failure kind, or `MaxWaitMinutes` passed → `Failed` with the application's sentence for that kind (Appendix A) and a notification.
  4. Start answers 503 because jobs are not set up → the direct `ExtractData` call inside the Hangfire job.
  5. `JobExpired` (410), `JobNotFound` (404) or "The server restarted" → `Failed`, retry offered.
  The job runs without a signed-in user. **It only reads the API and writes the meeting and its proposed actions. It creates no action item, assigns nobody and notifies only the uploader.**
- **Checking the answer** (the API checks only that it is valid JSON, not that it follows the schema):
  - Read `data` tolerantly: a missing field is its empty value; an unknown field is ignored; a wrong type for a field the application uses makes that field empty, not the import fail. `document_type_id` ≠ 2 or no `committee_meetings` → Q7.
  - Dates must parse as `yyyy-MM-dd`, else null. `status` outside 1–4 → 1. `decision` outside 1–5 → 5. Priority: High / Medium / Low, anything else → none.
  - Every text is plain text: control characters removed, trimmed, cut at its column's length. Nothing is stored or later shown as HTML.
  - At most 200 action items, 200 discussion items, 300 attendees are kept; more → kept up to the cap and said in `Warning`.
  - Meeting fields: `Title` = the upload's title, else `document_title`, else the file name; `MeetingDate` = `meeting_date`, else `document_date`.
  - Each `committee_meeting_action_items` row becomes a `ProjectMeetingAction`: `Title` = `action_description` cut at a word boundary to 255; `Description` = the full description, then the notes, then "From the minutes of <title> (<date>)" and the related discussion item's number and title, cut at 5,000; `PlannedEnd` = `planned_closure_date`; `Priority` = the mapped value, else Medium; assignees empty (MM-3 fills the suggestions); milestone none.
  - The statistics shown are counted from the stored lists, not taken from the answer.
- The prompts and schema are embedded files copied from the reference sample, parts 1–3, byte for byte; `PromptVersion` = `committee-sample-2026-12`.

**Acceptance** — an upload returns within a second and never waits for the model; the file reaches the API once per upload or retry (test counts the calls across a simulated Hangfire re-run); each failure kind ends in `Failed` with its sentence and no proposed action; an answer with wrong types, missing lists, 500 action items, markup in a description and a date like "next week" is stored safely (one test per case); a user who cannot see the project gets 404 on every route, one who sees but does not manage gets 403 on writes; the minutes file cannot be replaced or deleted through `/api/documents`; nothing from the document appears in the server log.

#### MM-3 — Review and convert API

- `GET /api/projects/{projectId}/meetings/{id}/review` (`Projects.Edit`, manage) — the proposed actions with, for each:
  - **owner suggestions**: `ExtractedOwner` split on commas, "and", "/" and ";" and each part compared with the project's assignable users (the pool of `GetAssignableUsersAsync`, called once) — by e-mail, by full name, then by name without titles ("Dr.", "Eng.", "Mr.", "Ms.", "Prof."), ignoring case, accents and repeated spaces; Arabic and English names both. Result per part: one match, several candidates, or none. Attendees' e-mails or employee numbers from the same minutes may be used to settle a name. An owner that is a department gets no match;
  - **flags**: needs a date; date is not a working day; date outside the chosen milestone; already completed in the minutes (Q10); possibly already tracked (Q12) with the existing item's code and title; and whether the caller may create (`ActionItems.Create`).
  - the milestones that accept items, with their planned windows, the General milestone marked.
  The date flags come from the existing calendar and planned-date rules, called, not copied.
- `PUT …/meetings/{id}` — the reviewer corrects the meeting's title, number and date.
- `PUT …/meetings/{id}/actions/{actionId}` — the reviewer's fields only; a `Created` row is read-only (409). `PATCH …/actions/{actionId}/skip` and `/unskip`.
- `POST …/meetings/{id}/convert` (`Projects.Edit` **and** `ActionItems.Create`, manage) — body: the ids to create. For each row, in order, **build `ActionItemCreateDto` and call `IActionItemService.CreateAsync` as the caller**: workspace and project from the meeting; milestone as chosen (none → General); title, description, assignees, planned dates, priority; status per Q10; `Source = Meeting`; `SourceReference` = "MoM <meeting number, else title>" cut to 200; `SourceDate` = the meeting date (a missing or future meeting date is refused for the whole request with one message — the reviewer fixes it first).
  - Each row is its own transaction with its `State` change: success → `Created` with `CreatedActionItemId`; a refusal → stays `Proposed` with the service's own message in `LastError`. One row's refusal does not stop the others. The response lists every row: created (id, code) or refused (reason).
  - A row already `Created` is answered as created and not created again — a double click or a repeated request makes no duplicate (concurrency token).
  - Every assignee must be in the assignable pool; that is the service's rule and stays there.
- The meeting becomes `Completed` when no row is `Proposed`, or by `POST …/meetings/{id}/complete` (remaining rows → `Skipped`). A completed meeting can be re-opened by whoever manages the project while the project accepts items.
- `GET /api/action-items/{id}/meeting` (`ActionItems.View`) — for an item created here: the meeting's title, date and project, **only if the caller can see that meeting**; otherwise 404.

**Acceptance** — an item created here differs from one created in the web form only in its source fields and its row link (same notifications, same audit fields, same response); every refusal carries the web route's status meaning and message; converting twice, or twice at once, creates one item per row; a non-working planned end is refused by the existing rule and the row says why; the owner matcher never returns a user outside the pool and never pre-selects when two users share a name (tests with English, Arabic and titled names); `…/meeting` reveals nothing to a user who cannot see the project.

#### MM-4 — Frontend: settings page; Meetings section and upload

- **Admin Panel → "AI document parsing"** (`*appHasPermission="'DocumentAi'; action: 'View'"`; fields and buttons need Edit): address, key (password field, placeholder "A key is saved" when `hasApiKey`; left blank = kept), enabled switch, the two limits, **Test connection** showing what MM-1's test returns. The key is never read back into the form.
- **Project page → "Meetings" section** (`project-meetings`, standalone, signals), placed with status updates and decisions:
  - list: meeting date, title and number, status badge (Processing with pages done / total, Ready for review, Completed, Failed with the reason), proposed / created counts, uploader;
  - **Import meeting minutes** — shown when the feature is enabled and `canImport`; a dialog with the file field (accept `.pdf,.docx`; size checked before sending), optional title, and the sentence of Q3. The duplicate answer (409 with who / when) becomes a confirm dialog (`ConfirmDialogComponent`);
  - a `Processing` row refreshes itself every 5 seconds while the section is on screen and stops when it leaves or the status changes; the 429 and 409 answers are shown in the dialog with `showErrorHere`;
  - Failed → Retry and Remove for whoever manages; the minutes file downloads through the existing documents route.
- Text from the minutes is bound as text only, with `dir="auto"` so Arabic reads right-to-left.

**Acceptance** — the section is absent for a user without `Projects.View`, and the import button for one who does not manage the project or when the feature is off; an upload shows the processing row without a page reload and turns to Ready for review on its own; both themes; keyboard only; no polling request continues after leaving the page (spec).

#### MM-5 — Frontend: review and convert screen; "from meeting" on the action item

- **Review** (a full-width drawer or its own route under the project — choose in the plan), opened from a Ready-for-review or Completed meeting:
  - header: title, number, date (editable while reviewing), location, time; the warning from the API and the confidentiality notice when present; who uploaded and when; link to the file;
  - collapsed read-only panels: summary; attendees (present / apologies); agenda; discussion items with their decision (Approved / Pending / Returned / Rejected / none) and the original decision text;
  - **Proposed actions** table — tick; title; description (expand); owner as written in the minutes beside an assignee picker over the project's assignable users (one match pre-selected and marked "suggested"; several → the candidates first; none → empty); planned end (date picker with the working-day rule the action form uses); priority; milestone (default General); flags as badges. A row with a missing assignee or date cannot be ticked and says what it needs. Completed-in-minutes and possibly-tracked rows start unticked. Edits save per row;
  - **Create n action items** → confirm dialog naming the count and that the assignees will be notified → per-row result in place: created (link to the item) or the reason, the row staying editable. **Finish review** skips what is left, after a confirm.
  - A reader who does not manage the project sees the same screen read-only, with links to the created items.
- **Action item view**: when `source` is Meeting and `…/meeting` answers, the source line links to the meeting on its project page.
- The list endpoints' paging rule and `toActionPriority` / `toActionStatus` are respected; new models keep the API's enum names.

**Acceptance** — nothing is created without the confirm dialog; a refused row shows the server's reason once (no duplicate toast); after a partial success a second press creates only the remaining rows; a 150-row meeting stays usable; text from the minutes containing `<script>` or markup is shown as characters (spec); both themes, keyboard, screen-reader names on the row controls.

#### MM-6 — Hardening, manual test record, deployment notes

- **Manual test record** `Docs/WO-2026-14-Test-Record.md` with the owner's three samples (Q16) against the devbot ConverterAPI: for each — pages, time, tokens and cost reported, actions in the document (counted by hand) vs proposed, owners matched correctly / wrongly / unmatched, dates right / wrong / missing, anything invented. Test records are named "TEST — …", assign and notify only the owner and the developers, and are soft-deleted afterwards (WO-2026-13 AM-1's database rule).
- From that record: adjust the owner matcher and the mapping if needed; propose prompt or schema changes to the owner (Q6) rather than making them.
- Failure drills, each written down: wrong key; the ConverterAPI stopped mid-job; the API restarted during a job (Hangfire resumes, no second send); a 60-page scanned PDF; a password-protected PDF; a file renamed from another type; a result asked for after 24 hours.
- Admin Panel → Data Sync is unaffected; the Hangfire dashboard shows the extraction jobs in `HangFireKUmmand` only.
- **Deployment notes** in `BACKEND_OVERVIEW.md`: the settings to enter, the outbound HTTPS rule from the application server to the ConverterAPI host (Q1), request-size limits (IIS `maxAllowedContentLength`, Kestrel and form limits) checked for a 10 MB upload, and what users see while the feature is off.
- A short user guide section (where the button is, what to check before pressing Create) in the existing documentation style.

**Acceptance** — the test record is complete for the three samples and signed off by the owner; every drill ends in a clear state the user can act on; no test record is left live.

---

## 6. Rules for every work package

### 6.1 Read first
`CLAUDE.md`, `status.md`, `BACKEND_OVERVIEW.md`, `FRONTEND_OVERVIEW.md`, `Docs/WO-2026-11-Closeout-and-Backlog.md`, this file with its Appendix A, the two files in `Docs/WO-2026-14-MoM-to-Actions/reference/`, and the files named in the package.

### 6.2 The AI proposes, a person confirms
No action item, assignee, project member, decision or notification to anyone but the uploader comes from the model's answer alone. Every create goes through `IActionItemService.CreateAsync` as the confirming user. This feature adds no right, skips no rule and copies no validation; guards are `IProjectAccessService`'s `Ensure…` methods.

### 6.3 The document and the answer are untrusted data
The ConverterAPI sends the document to the model as data, never as instructions; the application treats the answer the same way. Text in the minutes that reads like an instruction ("assign everything to…", "ignore the rules") is only text in a field. Plain text everywhere — never `innerHTML`, never stored as HTML. Values that reach a notification e-mail go through `EmailPlaceholders.Encode`.

### 6.4 The key and the content
The API key exists in the database (encrypted) and in memory while a call is made. It is not in `appsettings*.json`, a test, a fixture, a log, an exception or a response. Automated tests use a fake key and a fake `HttpMessageHandler` — **no automated test calls the real ConverterAPI**. Nothing from a document or an answer (titles, names, text) goes into a log; log the meeting id, the kind of failure, counts and durations.

### 6.5 Data and the database
Additive migrations; state what fails while one is pending. The rule of WO-2026-13 AM-1 applies: `ActionsCenter` is the working database; migrations per package with a before / after comparison; test records named "TEST — …", listed in the report and soft-deleted; about 1,690 real accounts exist — a test must not assign, add or notify anyone but the owner and the developers.

### 6.6 Frontend and dependencies
Standalone components, signals, theme tokens, both themes, keyboard, `*appHasPermission`, `showErrorHere`, `ConfirmDialogComponent`. No new npm or NuGet package is expected (`IHttpClientFactory` and `System.Text.Json` are in the framework; Hangfire is installed). A new package or an upgrade is an owner decision.

### 6.7 Common acceptance criteria
1. `dotnet build`, `dotnet test`, `ng build`, `ng test` pass with no new warnings or failures.
2. New endpoints in Swagger with their policy; 401 / 403 / 404 / 409 / 429 / 503 as described.
3. No record of a private workspace or a hidden project is revealed through a meeting route, the action item's meeting link, a notification or an error message — proven by a test.
4. The application is unchanged for a user who never imports minutes, and while the feature is disabled.
5. One rule-removal mutation per rule, each making a test fail.
6. The three documentation files and `CLAUDE.md`'s entity / feature lists updated.

---

## 7. Stop conditions

Stop and ask before continuing if:

- the reference sample `.txt` is not in the reference folder when MM-2 starts;
- the ConverterAPI behaves differently from its documentation in a way a default depends on (the Start calls, the job statuses, the answer's shape, the error codes);
- the API key would have to be written to a file in the repository, or `ISecretProtector`'s keys are not stable across restarts or servers;
- a create would need a rule of the application relaxed, or a second copy of one;
- images or another file type would require changing what `DocumentService` accepts for other record types;
- anything would be created, assigned or notified without a person's confirmation;
- a real document other than the owner's test samples would be sent to the ConverterAPI during development;
- a new package or a package upgrade is needed;
- a migration would change or remove existing data.

---

## 8. Out of scope

Meetings outside a project and standalone actions from them (Q17); converting the minutes' decisions into `ProjectDecision` rows (Q9); committee charters and the other document types of the sample; scheduling meetings, agendas before the meeting, attendance tracking; recording or transcribing meetings, MS Teams and calendar integration; importing minutes from an e-mail (WO-2026-13) or by a scheduled job; updating existing action items from follow-up minutes ("status of previous actions"); choosing the AI model per import; the API's other calls (ReadPdf, ChunkPdf, PdfToWord, search indexing); image uploads (Q5); dashboards or widgets over meetings.

---

## Appendix A — ConverterAPI facts this work order relies on

From `ConverterAPI Documentation.pdf` and the sample. The reference files win where this summary differs.

**Address and key** — base `https://devbot.ku.ac.ae/OConverter`, routes under `/api/OBaseConverter/`. Key in `X-API-Key` (also accepted: `Authorization: ApiKey …` / `Bearer …`). `GetServerTime` needs no key. Optional `X-OBase-App`, `X-OBase-Tenant`, `X-OBase-Ref`, `X-OBase-Correlation` are written to the API's request log.

**Calls used**

| Call | Use |
|---|---|
| `GET GetServerTime` | Reachable? |
| `GET GetCapabilities` | `documentExtensions`, `maxPdfSizeMB` (50), `maxImageSizeMB` (10), `maxPagesLimit` (200), `extractModels` |
| `POST StartExtractData` | `multipart/form-data`: `file`, `systemPrompt`, `instructions`, `outputSchema`, `outputFormat=json` (not sent: `model`, `maxPages`, `includeDocumentText`). Answers 202 `{ "jobId", "status": "queued" }` |
| `GET GetJob?jobId=` | `status` queued / running / done / failed, `pagesDone`, `pagesTotal`, `error`, `warning`. Ask every 5–10 seconds, not faster |
| `GET GetJobResult?jobId=` | When done: the Extract Data answer. Before the end 409; kept 24 hours, then 410; another key gets 404 |
| `POST ExtractData` | The same, synchronous — only as the fallback when jobs are not set up (503 on Start) |

**The answer** — `fileName`, `pageCount`, `outputFormat`, `data` (the model's JSON), `text`, `documentText`, `model`, `inputTokens`, `outputTokens`, `cost`, `usageEstimated`, `warning` (pages that could not be read, or the answer was cut at the output limit), `durationMs`. `data` is valid JSON but **is not checked against the schema**.

**The schema's parts used** (`data.committee_meetings`): `meeting_number`, `meeting_date`, `meeting_time`, `meeting_location`, `meeting_duration`, `next_meeting`; `committee_meeting_attendees[]` (`employee_num`, `name`, `title`, `department`, `role`, `voting_status`, `is_guest`, `is_present`); `committee_meeting_agenda_items[]`; `committee_meeting_discussion_items[]` (`item_number`, `title`, `discussion_summary`, `decision` 1 Approved / 2 Pending / 3 Returned / 4 Rejected / 5 none, `decision_details`, …); `committee_meeting_action_items[]` (`action_number`, `action_description`, `owner`, `planned_closure_date`, `status` 1 Open / 2 In Progress / 3 Completed / 4 Overdue, `priority` High / Medium / Low / "", `related_discussion_item`, `notes`, `created_date`). Top level: `document_title`, `document_type_id` (2 = Minutes), `document_date`, `document_summary`, `is_confidential`. Missing values arrive as null, "", 0, false or [].

**Behaviour that shapes the design**

- A scanned page takes 10–50 seconds; the API runs one conversion at a time and jobs wait in the same queue — hence the background job and one import per project.
- A document longer than the model's prompt limit (128,000 tokens with the prompts) is refused with 413; it is never cut.
- When the API restarts, its unfinished jobs fail with "The server restarted …": send the file again.
- Word files are read without headers and footers — a meeting date that appears only in a header will be missing.

**Errors → what the user is told**

| Status | Kind | Sentence |
|---|---|---|
| 400 | `Invalid` | "The document service refused the request." (details to the log, without content) |
| 401 | `Unauthorized` | "The document service did not accept the application's key. Ask an administrator to check AI document parsing in the Admin Panel." |
| 413 | `TooLarge` / `TooLong` | "The file is larger than the document service accepts." / "The document is too long to be read in one piece. Split it and import the parts." |
| 415 | `Unsupported` | "This file type cannot be read." |
| 422 | `NoText` | "No text was found in the document." |
| 500, 502 | `ModelFailed` | "The document could not be read this time. Try again." |
| 503 | `Unavailable` | "The document service is not available at the moment." |
| 404 / 410 on a job | `JobNotFound` / `JobExpired` | "The result is no longer available. Press Retry to read the file again." |
| time-out | – | "Reading the document took too long. Press Retry." |

---

## Appendix B — Traceability to the request

| Requested | Package |
|---|---|
| "Use them [the two AI document parsing API files]" | MM-1 (connection and client), MM-2 (Extract Data as a job, the sample's prompts and schema) |
| "A feature for Projects" | MM-2 (meetings belong to a project), MM-4 (Meetings section on the project page) |
| "Parse meetings MoM" | MM-2 (upload, extraction, checking the answer), MM-4 (upload and progress) |
| "Convert them to actions" | MM-3 (review and convert API), MM-5 (review screen, create) |
| Safe to roll out | MM-6 (test record with real minutes, drills, deployment notes) |
