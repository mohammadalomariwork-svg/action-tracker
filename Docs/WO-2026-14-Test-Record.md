# KUmmand Center — Meeting minutes to action items: test record

> WO-2026-14 MM-6. Last updated: 2026-12-12.
> Written for the owner, and for whoever runs the sample tests and the roll-out.
>
> **Status on 2026-12-12:** the failure drills (section 3) were run on a bench: this code, LocalDB, a Hangfire schema
> of its own, and a stand-in for the ConverterAPI. **The three sample tests (section 2) have not been run. They wait on
> the owner's three samples (Q16).** Three drills also need the real service, and they wait on the owner's yes for each
> synthetic file (section 3.3). Until both are done, this record is not complete and cannot be signed off.

| Field | Value |
|---|---|
| Code | HEAD `ddd0141` (`2026-12-12-0003-MM-5-01`); MM-6 changes no code |
| Bench (section 3) | The API built from `git archive ddd0141`, environment `Drill`, on LocalDB (database `MM6Drill_638669`, dropped afterwards) with the Hangfire schema `HangFireMM6Drill`, two workers, as in production. A stand-in ConverterAPI on `https://localhost:5789` answers the six documented calls with their statuses and job states; each file picks its scenario. Sign-in uses the API's own local tokens. Every outbound call goes to a dead proxy except to localhost |
| ConverterAPI | The stand-in for the drills. devbot (`https://devbot.ku.ac.ae/OConverter`) for the sample tests and the three live drills — only on the owner's yes for each file |
| ActionsCenter | Not touched by this run (the read-only check could not reach it — section 3.4). The feature stays switched off there, and nothing was enqueued in `HangFireKUmmand` |
| Results | **Passed** · **Finding n** (section 5; nothing fixed in MM-6) · **Not yet run — waiting on …** |

---

## 1. How to run the sample tests (once the samples are in)

1. **The files.** The owner gives three minutes files that are not confidential: one English `.docx`, one digital PDF,
   and one scanned or Arabic PDF. For each file, record its type, size, pages, language, whether it is scanned, and
   the first 12 characters of its SHA-256. Do not record the file name: it can name a committee.
2. **Count by hand first.** Before importing, the owner (or a developer, with the owner checking) lists every action
   in the document in the table of section 2.3: its text, its owner as written, and its due date as written. This list
   is the reference, and it is made before the answer is seen.
3. **Where to run.** Run on the bench of section 3, pointed at devbot (recommended). ActionsCenter then needs no write
   and the feature stays off there. The devbot key is the encrypted value from ActionsCenter's settings row (read
   only), opened with this PC's protection key. It is never shown, typed or logged. Each file is sent only after the
   owner's yes.
   *Alternative, only on the owner's yes:* ActionsCenter itself. A TEST project ("TEST — MM-6 sample …") in the TEST
   workspace, the feature switched on for the run only and off afterwards, items assigned only to the owner and the
   developers, everything soft-deleted afterwards.
4. **Owners.** An owner is right only if the suggestion names the person the minutes mean. To measure that without
   adding or assigning anyone, run `MeetingOwnerMatcher` on the extracted owner texts against the assignee pool of the
   real project the minutes belong to. Read that pool from ActionsCenter (read only). The owner then judges each
   suggestion: right, wrong, or none (none is right when two people share the name). Nobody is added, assigned or
   notified.
5. **Import and review.** Import each file under a "TEST — MM-6 sample n" title. Note what the Meetings view and the
   review page show: progress, warnings, "Completed in the minutes", "Possibly tracked already". For the figures no
   screen shows, read the meeting's row: `PagesTotal`, `DurationMs`, `Model`, `InputTokens`, `OutputTokens`, `Cost`,
   `CreatedAt` → `ReadyAt`.
6. **Compare** each proposed action with the hand list. Mark each one found, missed, merged, split or invented, and
   each owner and date right, wrong or missing.
7. **Afterwards.** If a matcher or mapping change is needed, it is a follow-up package (WO Section 5). Any prompt or
   schema change is proposed to the owner (Q6), not made. Soft-delete every TEST record (section 7).

## 2. Sample tests (Q16)

### 2.1 Results

| Measure | Sample 1 — English `.docx` | Sample 2 — digital PDF | Sample 3 — scanned or Arabic PDF |
|---|---|---|---|
| File: size, pages, language, scanned | | | |
| Pages read by the service | | | |
| Time: upload → ready for review | | | |
| Service time (`DurationMs`) | | | |
| Model | | | |
| Tokens in / out | | | |
| Cost reported | | | |
| Meeting title, number and date read right | | | |
| Actions in the document (by hand) | | | |
| Actions proposed | | | |
| Found / missed / merged / split | | | |
| Owners: right / wrong / unmatched | | | |
| Planned ends: right / wrong / missing | | | |
| Anything invented (an action, owner or date not in the document) | | | |
| "Completed in the minutes" / "Possibly tracked already" right | | | |
| Warning shown (pages not read, lists cut) | | | |
| Result | Not yet run — waiting on the sample | Not yet run — waiting on the sample | Not yet run — waiting on the sample |

### 2.2 Notes per sample

None yet — nothing has been run.

### 2.3 Actions — one row per action in the document (one table per sample)

| # | Action as written (short) | Owner as written | Due as written | Proposed as | Owner suggested | Owner right? | Date read | Date right? |
|---|---|---|---|---|---|---|---|---|
| 1 | | | | | | | | |

### 2.4 What the sample tests decide

- **Matcher and mapping:** whether `MeetingOwnerMatcher` or the answer's mapping needs a change. A change is made in a
  follow-up package, with its tests.
- **Prompt and schema (Q6):** whether to propose a change to the owner. A shorter minutes-only schema is built only if
  the samples show the need.
- **The longest wait:** the time per page on the scanned sample decides whether the default of 30 minutes is enough
  (Finding 9).

---

## 3. Failure drills

### 3.1 How the drills were run

On the bench described in the header, 2026-12-12, 11:20–12:06 UTC. Every file is synthetic: made on this PC, marked
"TEST — SYNTHETIC MINUTES FOR A SOFTWARE TEST (NOT A REAL MEETING)", with made-up people (TEST Person Alpha, Bravo,
Charlie). On the bench the longest wait was 10 minutes (5 in D2b and D4c); production's default is 30. The
stand-in records every call it gets: which call, which meeting (the `X-OBase-Ref` header), whether the key was the
saved one, the bytes, the file name sent, and the form field names. Those records give the "calls" in the table.

### 3.2 Drills on the bench

"Start" = `StartExtractData` (the file is sent), "Poll" = `GetJob`, "Result" = `GetJobResult`.

| # | Drill | What was done | What the user sees | End state — what the user can do | Result |
|---|---|---|---|---|---|
| D1 | **Wrong key** | The admin saves a key the service refuses, then presses Test connection. A user imports a file. The admin enters the right key; the user presses Retry | **Admin:** Test connection fails at "capabilities": "The document service did not accept the application's key. Ask an administrator to check AI document parsing in the Admin Panel." The service's own text is shown with the key replaced by `[key]`. **User:** the meeting turns Failed at once with the same sentence, and the notification "Minutes could not be read" arrives | Failed with **Retry**. After the key is corrected, Retry → Ready for review (Start 2, Poll 1, Result 1). The key is in no answer, meeting row or log | Passed; Finding 1 |
| D2a | **Service stopped mid-job, back within 40 s** | Service down for 40 s while an import was being polled | Nothing changes: "Reading the minutes — page n of m" stays. Each failed poll is retried once, after about 4 s | Ready for review. One Start only: the file was not sent again | Passed |
| D2b | **Service stopped mid-job, past the longest wait** | Service down from mid-job until after the longest wait (5 minutes on this run) | After 5 min 15 s: Failed, "Reading the document took too long. Press Retry." While down, the API logged one pair of warnings every 30 s | Failed with **Retry**. Retry once the service is back → Ready for review | Passed |
| D2c | **Service down when the import starts** | The upload is made while the service is down | Failed after 5 s: "The document service could not be reached. Check its address, and that this server may connect to it." | Failed with **Retry**. Retry once back → Ready for review | Passed; Finding 5 |
| D2d | **Service restarted mid-job** (its unfinished jobs fail, as the ConverterAPI documents) | The service restarted while a job was at page 4 of 12 | Failed: "The document service restarted before it finished reading the document. Press Retry." | Failed with **Retry**. Retry → Ready for review (Start 2) | Passed |
| D2e | **Service hangs** (accepts connections, never answers) | Two imports polling when the service hangs; Test connection, a Data Sync "Run now" and a third import during the hang; then the service answers again | **Admin:** Test connection answers after 102 s: "The document service did not answer in time. Try again." **Third import:** Failed after 100 s with the same sentence. **The two earlier imports:** "Reading the minutes" continues, each poll waiting up to 100 s | Third import: Failed with **Retry**. Retry once the service answered again → Ready for review. The two earlier imports went on by themselves → Ready for review, each with one Start (the file not sent again). Data Sync: section 3.4 | Passed; Finding 8 |
| D3a | **API restarted between polls** (Hangfire resumes) | An import was being polled (job id saved). The API process was stopped hard (`taskkill /F`) and started again 16 s later | Nothing: "Reading the minutes" went on. Hangfire ran the waiting poll as soon as its server started | Ready for review 45 s after the restart. One Start: the file was not sent again | Passed |
| D3b | **API restarted while the file was being sent** | The service held its answer to StartExtractData for 90 s. While the file was being sent, the API was stopped hard, then started again 16 s later | "Reading the minutes" for 5 minutes (Hangfire picks up the interrupted step only after its 5-minute invisibility time), then Failed: "The import was interrupted while the file was being sent. Press Retry." | Failed with **Retry**. The re-run step found the file already sent and did not send it again. Retry → Ready for review (the file sent a second time, as Retry says). **The service still read the first file:** it created a job the application never learned of, which nobody collects (Finding 4) | Passed; Finding 4 |
| D4a | **60-page scanned PDF — the file** | The same synthetic 60-page scan saved five ways. Grey: 200 dpi 27.8 MB, 300 dpi 49.6 MB. Colour: 300 dpi 62.4 MB. Black and white: 200 dpi 0.74 MB, 300 dpi 1.3 MB | Grey and colour are over 10 MB, so the dialog refuses them before sending ("larger than 10 MB"). Sent anyway, the server refuses them: a 400, or a cut connection above its 11 MB request limit. Black and white is accepted | The user is told the limit and can save the scan in black and white, or at a lower resolution | Passed; Finding 10 |
| D4b | **60-page scan — reading it** | A 60-page job on the stand-in, read in about 70 s | "Reading the minutes — page 12 of 60" → 24 → 40 → 56 → the notification | Ready for review (Start 1, Poll 5, Result 1) | Passed (timing on the real service: section 3.3) |
| D4c | **60-page scan — slower than the longest wait** | A 60-page job slower than the 5-minute wait | Failed at page 28 of 60: "Reading the document took too long. Press Retry." | Failed with **Retry**. But Retry sends the file again, and the service's first job keeps running (there is no cancel call), so the new job waits behind it | Finding 4, Finding 9 |
| D5 | **Password-protected PDF** | A PDF with an open password (AES-256) imported | Upload accepted (it is a PDF), the file sent. With the stand-in answering 500 "Conversion failed" (what the real service answers is not known yet — section 3.3): Failed, "The document could not be read this time. Try again." | Failed with **Retry** — but a retry fails the same way. The user guide says what to do instead (save a copy without the password) | Finding 3 |
| D6a | **File renamed from another type — refused at upload** | A PNG and a text file renamed `.pdf`, an old Word `.doc` renamed `.docx`, an empty file, a `.txt`, a PDF sent as `text/plain` | 400, shown in the dialog: "The file is not a readable PDF or Word (.docx) document." / "The file is empty." / "Only PDF and Word (.docx) files can be imported as minutes." | Nothing stored, nothing sent to the service, no meeting created. The user picks another file | Passed |
| D6b | **File renamed from another type — a workbook renamed `.docx`** | An Excel workbook renamed `.docx` | Accepted: it is a ZIP like a `.docx`, so it passes the check. The file is sent. With the stand-in answering 500: Failed, "The document could not be read this time. Try again." | Failed with **Retry** — a retry fails the same way | Finding 2 |
| D7a | **Result asked for after 24 hours (410)** | The service answers 410 to `GetJobResult`, as it does once a result is older than 24 hours | Failed: "The result is no longer available. Press Retry to read the file again." | Failed with **Retry**. Retry → Ready for review (Start 2: the file sent again) | Passed |
| D7b | **API down for more than 24 hours during a job** | An import was being polled. The API was stopped, the attempt's start moved 25 hours back in the database (standing in for a day's outage), and the API started again | Failed as soon as the API was back: "Reading the document took too long. Press Retry." | Failed with **Retry**. The application did not ask the service for a result it no longer keeps: no call after the restart. Retry → Ready for review | Passed |
| D8 | **Size limits** | Files of exactly 10 MB, 10 MB + 1 byte, 12 MB and 27.8 MB | 10 MB: accepted and read (10,506,023 bytes sent). 10 MB + 1: "The file is larger than 10 MB." 12 MB: "One or more validation errors occurred." (ASP.NET's form limit). 27.8 MB: the connection is cut. The dialog refuses anything over 10 MB before sending, so a user never sees the last two | The user is told the limit before anything is sent | Passed; Finding 12 |
| D9 | **Jobs not set up on the service** (Start answers 503) | Start answers 503 | Nothing different: the file is read with one direct `ExtractData` call | Ready for review (Start 1, ExtractData 1) | Passed |
| D10 | **Not minutes** | A document the service classes as another type | Failed: "This document was not recognised as meeting minutes." | Failed. **Retry** is offered, but it gives the same answer. Remove is the useful action | Passed; Finding 7 |
| D11 | **The same file again** | The same file imported to the same project | 409: "This file was already imported to this project by TEST — MM-6 drill admin on 2026-12-12 11:50 UTC. Confirm to import it again." | The user confirms or cancels | Passed |
| D12 | **Feature switched off, also mid-job** | The feature was switched off while an import was being polled. While it was off: the meetings list, the review of a ready meeting, its minutes file, an upload and a Retry. Then it was switched on again and the import retried | **The import being read:** Failed at its next poll: "Reading meeting minutes was switched off before this document was read. Press Retry once it is available again." **Upload and Retry:** 503, "Reading meeting minutes is not available at the moment: AI document parsing is switched off or not set up. Ask an administrator." The list, the review (with Create — converting does not use the service) and the file open as before | Failed. The screen shows Retry again once the feature is on, and Retry → Ready for review. The service's job for the first send kept running (no cancel call — Finding 4) | Passed |
| D13 | **Certificate not valid for the address** | The address was set to the stand-in by IP (its certificate names localhost); Test connection | Fails at the first step: "The document service could not be reached. Check its address, and that this server may connect to it." — the same sentence as a closed port or an unknown host | The admin checks the address and the certificate (deployment notes) | Passed |

Every drill above ends as **Ready for review**, as **Failed with a sentence and Retry or Remove**, or as **refused at
upload with nothing stored**. No drill left a meeting in Processing, and no drill created an action item.

### 3.3 Drills that need the real service — waiting on the owner's yes

The stand-in cannot say how devbot answers these three. Each file below is synthetic and was made for this record.
**None has been sent. Each is sent only after the owner has seen it and said yes.**

| # | File (on this PC, for the owner to look at) | What it checks | Result |
|---|---|---|---|
| L1 | `scan60-200dpi-bw.pdf` — 60 scanned pages, black and white, 744,054 bytes (or `scan60-300dpi-bw.pdf`, 1,296,979 bytes) | Pages read, time per page, whether 60 pages fit in the longest wait (30 min), tokens and cost | Not yet run — waiting on the owner's yes |
| L2 | `protected-open-password.pdf` — 3 pages, AES-256 open password, 14,512 bytes | What the service answers for a password-protected PDF, and which sentence the user sees | Not yet run — waiting on the owner's yes |
| L3 | `workbook-renamed.docx` — an Excel workbook renamed `.docx`, 4,863 bytes | What the service answers for a workbook sent as Word | Not yet run — waiting on the owner's yes |

### 3.4 Admin Panel → Data Sync and the Hangfire dashboard

| Check | Result |
|---|---|
| Data Sync "Run now" with nothing running | The snapshot job had finished within 4 s of the request (it ran for 0.3 s) |
| Data Sync "Run now" while two extraction polls hung | It waited **14 s** for a worker: both workers were held by the two hanging polls. It started the moment they timed out, then ran normally (20 ms). Worst case it waits the HTTP client's 100 s (Finding 8) |
| Extraction jobs in the Hangfire schema | At the time of the check, 105 of the bench's 108 jobs were extraction steps, 3 were Data Sync runs. All are in the bench's own schema, queue "default" only. A job's arguments are the meeting id and the attempt number (and Hangfire's cancellation token, null) — nothing of the document |
| Hangfire dashboard | `/hangfire/jobs/succeeded`, opened on the PC itself, lists the steps as "Meeting minutes: <meeting id> (attempt n)" beside the Data Sync jobs |
| ActionsCenter | Not checked: the read-only query (the settings row, the meeting counts, the jobs in `HangFireKUmmand` and `HangFire`) could not run, because the server was not reachable from this PC on 2026-12-12. Nothing in this run connected to it: every drill script and the drill API refuse any database other than LocalDB, and the drill API's Hangfire schema is pinned to its own |

---

## 4. Security review

| Item | How it is ensured | Evidence | Result |
|---|---|---|---|
| The key at rest | `DocumentAiConfigs.EncryptedApiKey`, AES-256-GCM with `SecretProtection:Key` (`ConfiguredKeySecretProtector`), value `v1:…` | The bench's row: `v1:…`, 111 characters, and the key is not in it in clear (searched) | Passed |
| The key on the wire | Only in the `X-API-Key` header, over HTTPS. No redirects followed, no cookies kept | The stand-in recorded the key on every call it got: none on GetServerTime (the first step of Test connection), the saved key on every other call (122 calls; the refused key on 2 of them, in D1) | Passed |
| The key never returned, logged or put in an address | `hasApiKey` only. The service's messages are cleaned (`[key]`). The HTTP client's loggers are removed (`RemoveAllLoggers`) | D1: the service's 401 text echoed the key, and the admin saw `[key]`. The whole API log of the drills (1.3 MB, 7,026 lines) was searched for the right key, the refused key and the protection key: none found | Passed |
| The key follows a changed address | An admin can change the address without entering the key again. The saved key is then sent to the new host | A second HTTPS listener on this PC. The address was changed to it without entering a key: saved (200), `hasApiKey` still true, still switched on. Test connection then sent GetCapabilities to it **with the saved key** | Finding 1 |
| Nothing of the document in a log, a Hangfire job or a notification e-mail | Logs carry the meeting id, the kind, counts and durations. The job carries the meeting id and the attempt number. The only notification is in-app, to the uploader | The API log was searched for every title and file name used, the stand-in's marker in the minutes text, the name the service gets (`minutes.pdf`) and two phrases of the embedded prompts: none found. Hangfire's arguments as in section 3.4. 33 notifications, all in-app to the uploader; no e-mail | Passed |
| The document's name not sent | The service gets `minutes.pdf` / `minutes.docx` | Every file the stand-in got was named `minutes.pdf` or `minutes.docx` (all 32 files sent); the drill files' own names never reached it | Passed |
| Upload checks on the server | Extension, content type, size (10 MB) and first bytes (`%PDF-`, `PK`) are checked before anything is stored | D6a, D8 | Passed; Findings 2, 3 |
| One send per attempt | `FileSentAt` is stamped before the send. A re-run after that never sends again | D3a, D3b, D2a, D2e: one Start per attempt. Only Retry sends the file again, and it says so | Passed |
| Hangfire schema | `HangFireKUmmand` only (`HangfireStorageSchema` refuses `HangFire`) | On the bench the only Hangfire schema was its own. Nothing was enqueued in `HangFireKUmmand` (`HangfireStorageSchemaTests` keeps production on it) | Passed |
| The answer is data | Plain text, bidirectional-text controls removed, lists capped (MM-2). Shown as characters (MM-4 / MM-5 specs) | MM-2 … MM-5 tests; the stand-in's answers carry a marker title, shown as text | Passed |

---

## 5. Findings (for the owner — nothing was fixed in MM-6)

| # | Finding | What the user meets | Proposal |
|---|---|---|---|
| 1 | **The saved key follows a changed address.** Save keeps the key when only the address changes, so Test connection and imports send it to the new host | An administrator who mistypes the address, or is misled, sends the key to another server | Ask for the key again whenever the host changes (the server clears the saved key on a host change) |
| 2 | **Any ZIP named `.docx` passes the upload check** (an Excel workbook, a zipped folder) | It is sent and fails with "The document could not be read this time. Try again." — a retry fails too | Check for `word/document.xml` in the ZIP at upload and refuse with "The file is not a readable PDF or Word (.docx) document." |
| 3 | **A password-protected PDF passes the upload check** | The same "Try again" sentence, which does not help | Refuse at upload when the PDF has an `/Encrypt` entry: "The PDF is protected with a password. Save a copy without the password and import that." |
| 4 | **A job the application gives up on is not cancelled.** The ConverterAPI has no cancel call. This happens after the longest wait (D4c), when the feature is switched off (D12) and when the API stops while sending (D3b — there the service starts a job the application never learns of) | The service still reads the first file, at its cost and in its single queue, and the user's Retry waits behind it | Ask the ConverterAPI owner for a cancel call. Until then, say in the sentence that a retry can wait behind the first reading |
| 5 | **The "could not be reached" sentence is written for administrators** ("Check its address, and that this server may connect to it.") but users see it | A user cannot act on it | Show users "The document service could not be reached. Try again later; if it keeps failing, tell an administrator." and keep the current sentence for Test connection |
| 6 | **The 429 time is in UTC** ("The next import can start at HH:mm UTC") | Users in Abu Dhabi add 4 hours (the user guide says so) | Show the time in the user's own time zone (the screen can convert it) |
| 7 | **Retry is offered for "not recognised as meeting minutes"** | A retry gives the same answer | Offer only Remove for that failure kind |
| 8 | **The extraction shares Hangfire's two workers with Data Sync.** A step that waits for a hanging service holds a worker for up to 100 s | Data Sync jobs (the hourly HR sync, Run now) can start up to 100 s late while the service hangs; measured 14 s (section 3.4) | Accept, or give the extraction its own queue with one worker |
| 9 | **The longest wait (30 min) against a large scan.** The ConverterAPI documents 10–50 s per scanned page, 4 pages at a time, and jobs run one after another | A 60-page scan may need 2.5–12.5 min of reading plus the queue in front of it | Decide after L1 and sample 3; raise the default if needed (5–120 allowed) |
| 10 | **A 60-page scan in grey or colour is over 10 MB** (27.8–62.4 MB) | Refused before sending, with the limit named | Accept (the user guide says: black and white, or a lower resolution), or raise the limit — the service takes 50 MB |
| 11 | **IIS application pool settings.** The extraction runs on the Hangfire server inside the API's process. If IIS stops an idle pool, imports wait until the next request starts it | Imports stay at "Reading the minutes" overnight or after a quiet hour | Set the pool's Start mode to AlwaysRunning, Idle time-out to 0 and preload on (deployment notes) |
| 12 | **A request over 11 MB gets ASP.NET's generic 400 or a cut connection** | Only someone who bypasses the dialog | Accept |
| 13 | **The service's answer is read without a size cap** (low) | — | Cap the answer at a few megabytes before parsing |
| 14 | **The feature stays "on" with a refused key** | Users can start imports that fail at once, until an admin fixes the key | Accept — the failure says what to do |

Findings 1, 2, 3, 5, 6, 7 and 13 are code changes; 8 is a choice between accepting and a code change; 4 needs the ConverterAPI owner; 9 waits on the samples; 11 is a server setting (deployment notes); 10, 12 and 14 are proposed to be accepted. Each code change needs the owner's yes before it is built.

---

## 6. W-7's leave guard on the dashboard (reported, not fixed)

**The defect:** when a user leaves a dashboard and answers **Leave** in "Leave the scenario?", the console shows the
error MM-5 fixed in its own guard: `TypeError: Cannot read properties of null (reading 'style') at _hideModal`. The
next page also stays unscrollable until it is reloaded.

**How it was seen:** a development build of HEAD on a mocked API, in headless Chrome. The test makes one scenario
move on the roadmap, then clicks My Actions in the sidebar.

| Round | Answer | Console | Page afterwards |
|---|---|---|---|
| 1 | Stay | no error | the dashboard, scenario kept |
| 2 | Leave | the `_hideModal` error, 514 ms after Leave | `/actions`, but `body` keeps `modal-open` and `overflow: hidden; padding-right: 11px` — the page cannot scroll |
| 3 | Leave | the same error | the same |

**Cause:** `DashboardViewComponent.askScenario` resolves the guard as soon as Leave is pressed. The router destroys
the dashboard while Bootstrap is still hiding its modal, and `_hideModal` then reads an element that is gone. MM-5's
`MeetingReviewComponent.canLeave` resolves Leave only on `hidden.bs.modal`. **The fix is the same change in
`askScenario`** (a W-7 follow-up; the owner decides when).

---

## 7. Test records and clean-up

| Where | What | After the run |
|---|---|---|
| LocalDB `MM6Drill_638669` | One TEST admin, "TEST — MM-6 drill workspace", 12 TEST projects, 23 TEST meetings (19 ready for review, 4 failed, none processing), their 23 files and 33 in-app notifications to the TEST admin; no action item, no e-mail | The database dropped, 2026-12-12 12:08 UTC |
| LocalDB Hangfire schema `HangFireMM6Drill` | The drill's jobs | Dropped with the database |
| This PC | The stand-in, the drill API, the exported development certificate (`devcert.pem` / `.key`), the browser check's Chrome | Stopped by their process ids; the certificate export deleted; no process of this run left |
| ActionsCenter | Nothing written; the feature off; nothing enqueued in `HangFireKUmmand` | — |
| devbot | Nothing sent | — |

The synthetic files of section 3.3 are kept on this PC until the owner has looked at them.

## 8. Sign-off

| | Name | Date | Result |
|---|---|---|---|
| Sample tests (section 2) | | | Not yet run — waiting on the samples |
| Live drills L1–L3 (section 3.3) | | | Not yet run — waiting on the owner's yes |
| Findings decided (section 5) | | | Waiting on the owner |
| Test record signed off | | | |
