# Work Order WO-2026-13 — Outlook Add-in for KUmmand Center

**Turn an e-mail and its attachments into an action item or a project, from inside Outlook**

| Field | Value |
|---|---|
| Application | KUmmand Center (KU Action Tracker) |
| Requested by | Mohammad Khalifa Al-Omari — Enterprise Applications, Digital Services |
| Executor | Claude Code, one work package (or one step of it) per session |
| Date / status | 7 December 2026 — Draft for owner review |
| Source | Owner's request of 27 November and 7 December 2026; "Email & Outlook Add-in" and "MS Outlook" boxes of the architecture slide in `VP_Office_Dashboard_Mockups_with_data_mapping_v1.2.pptx` |
| Code baseline | commit `bf4126d` (2026-12-07, WO-2026-11 complete) |
| Replaces | Prompts 35–40 in `Docs/WO-2026-12-VP-Dashboards-Outlook-Addin/prompts/` (27 November), written before the ownership rule's UI and AM-3. Do not run them |
| Companion | `Docs/WO-2026-12-Executive-Dashboard-Widgets.md` (independent, except for the `Source` field — see O-1) |
| **Amendments** | **Owner decision of 7 December 2026 (AM-1) is at the end of this file and answers Q1. Where it differs from the text, the amendment wins** |

**The request:** the user clicks the add-in on an e-mail; signs in to KUmmand Center first; then, according to their permissions, converts the e-mail and its attachments into an action item, or into a project, or adds an action item to an existing project.

**Out of this work order by the owner's instruction:** every other integration on the architecture slide (KUBee, MS Teams, AI LLMs, Fusion / ADERP, the VP inbox and calendar).

---

## 1. How to run this work order

Same cycle as WO-2026-11 (`Docs/WO-2026-11-Closeout-and-Backlog.md` §4):

> Read `Docs/WO-2026-13-Outlook-Add-in.md`. Work on package **<ID>** only. First give me a plan: what you found in the code, in Microsoft's current add-in documentation and, read-only, in production data; the decisions you need from me; the steps and the migration, if any. Wait for my answers. Then build, following Section 6, and stop at the Section 7 stop conditions. Do not start the next package.

Each package ends with a report against its acceptance points, rule-removal checks and the documentation files. Owner check → commit → migration → restart.

---

## 2. Baseline — what exists today

| Need | Exists today | Gap |
|---|---|---|
| Sign in from the add-in | Entra ID sign-in in the web app with `@azure/msal-browser` 3.30 / `@azure/msal-angular` 3.1; the Entra token is exchanged for the application's own JWT at `POST /api/auth/azure-login`; refresh at `/api/auth/refresh-token`; local accounts at `/api/auth/login`. App registration `AzureAd:ClientId` | The same exchange from a task pane; single sign-on inside Outlook; redirect URIs on the app registration |
| Create an action item | `POST /api/action-items` (`ActionItems.Create`, held by Team Member — about 1,680 users) through `ActionItemService.CreateAsync`: ownership rule (`EnsureCanCreateInWorkspaceAsync`: workspace admins, members, Admin, PMO roles), working-day rule, tags, notifications. Standalone when no project | A request that also carries the e-mail's origin and files |
| Add an action item to a project | Allowed on Draft, Active and On Hold projects (AM-3) for whoever manages the project (`ProjectAccess.CanManage`: lead and additional PMs, workspace admins, Admin, PMO Head). Without a milestone the item goes to the General milestone (AM-2); dates must lie inside the milestone | A list of the projects the caller may add to |
| Create a project | `POST /api/projects` (`Projects.Create`); the creator must be allowed to create in the workspace (also people on its PM list); the lead PM must be on the workspace's Project Managers list; a strategic project needs the workspace's linked plan and an objective. Created as Draft; submitted for approval later | The same, started from an e-mail |
| Attachments | `DocumentService`: 10 MB per file, an allowed-extensions list, 10 files per action item / project, types `ActionItem` and `Project`, the owning record checked on every call | Upload in the same flow; partial success reported |
| Where an action came from | Nothing | `ActionItem.Source` (WO-2026-12 F-5) and an e-mail link record |
| Hosting | Angular app and API served together; no `X-Frame-Options` / `frame-ancestors` header and no rate limiter in `Program.cs` (checked at `bf4126d`) | A route group that Outlook can host; confirm headers added by IIS or a proxy |
| E-mail | Production e-mail delivery is failing (close-out, owner action 1). In-app notifications work | The add-in does not depend on e-mail being sent |

---

## 3. Open questions — confirm before starting

| # | Question | Default | Affects |
|---|---|---|---|
| Q1 | Where is KUmmand Center reachable over HTTPS for Outlook clients (test and production base URLs)? Outlook loads the task pane from that address; it must have a valid certificate and be reachable from users' machines (and from Outlook on the web). | **No default — needed before O-3 can be tested outside the development machine.** Development uses `https://localhost` with a trusted development certificate | O-3, O-6 |
| Q2 | Who may use the add-in? | A new permission `OutlookAddin.Use`, granted by the seeder to every role that holds `ActionItems.Create` in the seeder today. What a person can do inside it is still decided by the existing permissions and the ownership rule. Check production's actual grants read-only first (they differ from the seeder) | O-1 |
| Q3 | Which Outlook clients? | Outlook on the web, new Outlook for Windows, classic Outlook for Windows (Microsoft 365), Outlook for Mac. **Not** Outlook mobile, not compose mode, not shared-mailbox-specific features (state what works there) | O-3, O-6 |
| Q4 | Manifest format | The add-in only (XML) manifest — directly supported on every client in Q3. The unified JSON manifest is production-ready for Outlook but is converted for Mac and older Windows builds; confirm against Microsoft's documentation in the O-3 plan | O-3 |
| Q5 | Sign-in order | (1) a valid KUmmand Center session in the pane; (2) Entra single sign-on by nested app authentication (NAA) where `Office.context.requirements.isSetSupported('NestedAppAuth', '1.1')`; (3) the Office dialog running the web app's normal Microsoft sign-in; (4) a local-account form, only if local sign-in is enabled | O-3 |
| Q6 | What of the e-mail is kept? | Subject → title / name; body **as plain text** → description (cut at the field's limit, then the full text is attached as a `.txt` file); sender and received date → source reference; the files the user ticks → documents. No `.msg` / `.eml`, no HTML, no inline images by default | O-2, O-5 |
| Q7 | Is anyone assigned automatically? | No. The sender and recipients who are assignable in the chosen place are offered as one-tap suggestions; the user chooses | O-5 |
| Q8 | The same e-mail converted twice | Allowed (one e-mail can hold several actions). The pane lists what was already created from it and asks before creating another of the same kind | O-4, O-5 |
| Q9 | A file that is too large or of a refused type | The record is created; each file is reported as attached or skipped with the reason. A refused file never cancels the record | O-2 |
| Q10 | Other recipients of the same e-mail | See "Already in KUmmand Center" only for records they may already see. A private workspace's record stays hidden | O-1 |
| Q11 | Rate limit on the convert routes | 30 conversions per user per 10 minutes with ASP.NET Core's built-in rate limiter (no package). The API has no limiter today — introducing one is an owner decision in the O-6 plan | O-6 |

---

## 4. Execution order

| Order | ID | Work package | Size | Depends on |
|---|---|---|---|---|
| 1 | O-1 | API: permission, e-mail link, source, context and targets | M | – |
| 2 | O-2 | API: convert an e-mail into an action item or a project | M | O-1 |
| 3 | O-3 | Task-pane shell, manifest, sign-in | L | O-1 |
| 4 | O-4 | Pane home and reading the e-mail | M | O-3 |
| 5 | O-5 | Convert forms: action item, add to a project, project | L | O-2, O-4 |
| 6 | O-6 | Hardening, test record, deployment pack | M | O-5 |

---

## 5. Work packages

Every package also meets the common acceptance criteria of Section 6.6.

#### O-1 — API: permission, e-mail link, source, context and targets

- **`ActionItem.Source`**: if WO-2026-12 F-5 has been built, use it. If not, build **only F-5's data part** here (columns `Source`, `SourceReference`, `SourceDate`, enum `ActionSource`, migration `Add_ActionItemSource`, DTO fields, default Manual, and what fails while the migration is pending) and leave the rest of F-5 to WO-2026-12.
- **Data**: `EmailLink` — `Id`, `InternetMessageId` (≤ 500, indexed), `ConversationId` (≤ 500), `Subject` (≤ 500), `SenderName` (≤ 200), `SenderEmail` (≤ 320), `ReceivedAt`, `EntityType` (`ActionItem` / `Project`), `EntityId`, `CreatedByUserId`, `CreatedAt`. No query filter of its own: a row is returned only after the linked record has been loaded through its own filters for the caller.
- **Permission** (Q2): area `OutlookAddin`, action `Use` — constant in `PermissionPolicies.cs`, the next free area GUID in `PermissionCatalogSeeder`, grants in `DefaultRolePermissionsSeeder`, and the pane's guard. The seeder never re-adds a grant an administrator removed.
- **API** — `OutlookAddinController`, `/api/outlook-addin`, every route `OutlookAddin.Use`:
  - `GET /context` — the user (name, e-mail); `canCreateActionItem`, `canCreateProject`, `canAddToProject`; the document limits (size, count, allowed extensions — read from `DocumentService`, not copied); the web app's base URL for "Open in KUmmand Center".
  - `GET /targets/workspaces?for=actionItem|project` — the workspaces where that create would be accepted for this caller, from `IProjectAccessService`'s batch methods (never a second copy of the rule). For `project`: also whether the caller is on the PM list and whether a strategic project is possible there.
  - `GET /targets/projects?search=&page=` — projects the caller may add an item to today (manage right and a status that accepts items), with code, name, workspace, status; `canOpenWorkspace` respected: a project-only person gets no workspace route called on their behalf.
  - `GET /targets/projects/{id}/milestones` — live milestones with their planned windows; the General milestone marked.
  - `GET /targets/assignees?workspaceId=|projectId=&emails=` — the same pool the web forms use (`/workspaces/{id}/assignable-users` or `/projects/{id}/assignable-users`) and which of the given addresses (sender, recipients; at most 50) are in it. An address not in the pool is answered "not assignable" — nothing else about that person.
  - `GET /links?internetMessageId=` — records created from this e-mail that the caller may see: type, code, title, status, address.
- The flags in `context` are true only if at least one target exists, so the pane never offers a path that leads nowhere.
- Routes that take a workspace id carry `[WorkspaceLevelAccess]`.

**Acceptance** — without `OutlookAddin.Use` every route is 403; for every listed target the following create succeeds and for an unlisted one it is refused (integration test over six kinds of user, as D-5 used); `links` shows a private workspace's record to its members only; `targets/assignees` reveals nothing about an address outside the pool.

#### O-2 — API: convert an e-mail into an action item or a project

- `POST /api/outlook-addin/action-items` and `POST /api/outlook-addin/projects` — `multipart/form-data`: a JSON part `payload` and file parts.
  - Action item payload: the fields of the existing create DTO (workspace, optional project and milestone, title, description, priority, assignees, planned start, planned end, tags) + `email` { internetMessageId, conversationId, subject, senderName, senderEmail, receivedAt } + `attachEmailText`.
  - Project payload: the fields of the existing project create DTO (workspace, name, description, classification, internal classification, lead PM, additional PMs, sponsors, viewers, team, planned dates, priority, objective when Strategic) + the same `email` block + `attachEmailText`.
- **Build the existing DTO and call the existing service.** No validation or rule is copied: permissions (`ActionItems.Create` / `Projects.Create` checked as on the web routes), the ownership rule, the working-day rule, the milestone window, the PM list, tags, baseline, notifications all apply because the same code runs.
- Action items get `Source = Email`, `SourceReference = "<sender name>, <received date>"`, `SourceDate`. Projects have no source column; the `EmailLink` carries the origin.
- **Body** (Q6): received as plain text; the server strips any remaining markup, normalises line breaks and cuts at the description's limit with "… (continued in the attached e-mail text)", then forces the text attachment. E-mail HTML is never stored.
- **`attachEmailText`**: a `.txt` document (From, To, Cc, Date, Subject, body) on the record.
- **Files** (Q9) go through `DocumentService` under its limits after the record is saved; the response lists each as `attached` or `skipped` with the reason. The record and its `EmailLink` are one transaction; files are not part of it.
- One `EmailLink` per record created.
- Sender and recipient addresses are data only.

**Acceptance** — a record created here differs from one created in the web app only in source and link (same notifications, same audit fields, same response flags); a refusal carries the web route's status and message; a 12 MB file is skipped with a reason and the record exists with the others; a body over the limit is cut and attached in full; a non-member of a private workspace cannot create into it and learns nothing about it.

#### O-3 — Task-pane shell, manifest, sign-in

**Plan first, from Microsoft's current documentation** (not from memory): manifest formats and client support; the `NestedAppAuth 1.1` requirement set and its minimum builds per Outlook client; whether the installed `@azure/msal-browser` version provides the nestable public client (an upgrade is an owner decision); the dialog API fallback; Mailbox requirement set 1.8 for attachment content. Report differences from the defaults in Section 3 before choosing.

- **Where it lives**: a lazy route group `/outlook-addin` of the existing Angular app, rendered without the main shell, designed for a pane 320–450 px wide. **Office.js is loaded from Microsoft's CDN only for these routes** and before any Office API is used; if the Angular bootstrap cannot guarantee that order, add a second HTML entry (`taskpane.html`) to the same build — not a second project. The bundle for the rest of the app must not grow by the pane's code.
- **Manifest** (Q4): `frontend/outlook-addin-manifest/` — a template and one generated file per environment (base URL the only variable): message **read** surface, one ribbon button "KUmmand Center" opening the pane, pinnable, `ReadItem` permission, Mailbox 1.8 minimum, icons in the required sizes. No compose surface, no event-based activation, no mobile form factor.
- **Sign-in** (Q5), in order, through a small `AddinSessionService` that wraps the existing `AuthService` — not a second auth implementation:
  1. a valid session in the pane's storage → continue;
  2. NAA where supported: silent first, the same scope the web app requests, then the existing exchange at `/api/auth/azure-login`;
  3. "Sign in with Microsoft" → Office dialog on `/outlook-addin/auth-dialog`, the web app's normal MSAL flow there, the result returned with `messageParent`. Nothing sensitive in a URL;
  4. "Use a KUmmand Center account" → the existing local sign-in, shown only when it is enabled.
  - After sign-in `GET /context`. 403 → "You do not have access to the Outlook add-in. Ask your administrator for the OutlookAddin permission." — a normal screen, not an error.
  - Sign out in the pane's footer; token refresh through the existing interceptor. The pane's storage is separate from the browser's: a session in the web app is not assumed.
- **Framing**: Outlook on the web shows the pane in a frame. `Program.cs` sends no frame header today; check IIS / proxy configuration for the deployed site. If a header exists or is added, allow framing **for the `/outlook-addin` routes only**, by the exact Outlook origins Microsoft documents.
- **Theme**: follow Office's light / dark theme with the app's tokens.
- **Written, not performed**: the app-registration changes for NAA and the dialog (redirect URIs), in `Docs/Outlook-Addin-Deployment.md`.

**Acceptance** — sideloaded in Outlook on the web and new Outlook for Windows, the button opens the pane and a signed-in Microsoft 365 user reaches the home screen without typing a password; with NAA unavailable the dialog path signs in; a user without the permission sees the access screen; no token appears in a URL, a log line or the console; the main app's initial bundle is unchanged in size (build output compared).

#### O-4 — Pane home and reading the e-mail

- **`OutlookMailService`** — the only code that touches Office.js: subject, sender, To, Cc, received time, `internetMessageId`, `conversationId`, body as **text** (`CoercionType.Text`), the attachment list (name, size, type, `isInline`), attachment content → `File`, and `ItemChanged` so a pinned pane follows the selected e-mail. A fake behind the same interface for specs and for running the pane in a normal browser tab in development builds (`?mock=1`).
- **Home**: a card for the e-mail (subject, sender, date, attachment count); **"Already in KUmmand Center"** from `GET /links`, each opening the record in the browser; up to three actions, each only when `context` allows it — **Create action item**, **Add action item to a project**, **Create project**. None allowed → an explanation, no buttons.
- **States**: loading; no e-mail selected; unsupported item (meeting request, compose, a message without an internet message id); protected message whose body or attachments cannot be read — the user can still create a record from the subject and their own text, and the pane says the content could not be read; Office API failure with Try again.
- Inline images are left out of the attachment list.
- The pane reads the e-mail only when opened on it and sends nothing to the server until the user presses Create (apart from the message id for `links` and addresses for suggestions — say so in the user guide).

**Acceptance** — with the pane pinned, selecting another e-mail refreshes the card and the links and discards an untouched form; a form with changes asks first; usable at 320 px, by keyboard and screen reader (focus moves to each screen's heading with `afterNextRender`).

#### O-5 — Convert forms

Reuse the web app's models, validators and pickers (`app-person-picker`, `app-tag-input`, `app-project-classification-select`, `app-project-people-fields`, `injectWorkspaceCalendar`, `app-working-day-hint`, `workingDayValidator`) in compact pane layouts. No rule is re-implemented in the pane beyond those shared validators; the server decides, and its 400 / 403 / 409 / 422 reasons are shown on the form with `showErrorHere`, the form keeping its content.

1. **Create action item** — workspace (from `targets/workspaces`; last used remembered per user); title = subject without "RE:" / "FW:" prefixes; description = body text with a counter; priority; planned start and planned end with the working-day hint; tags; assignees with sender / recipient suggestions (Q7); **attachments**: a check list with sizes, files over the limit or of a refused type disabled with the reason, and "Attach the e-mail text as a file".
2. **Add action item to a project** — project search over `targets/projects`; milestone (General preselected; dates limited to the milestone's window); then the fields of form 1 with the workspace fixed. For a project-only person: calendar from `GET /projects/{id}/calendar`, assignees from `/projects/{id}/assignable-users`, tags without suggestions.
3. **Create project** — workspace (`for=project`); name = cleaned subject; description = body; classification (global) and internal classification; lead PM from the workspace's PM list (the user when on it); people fields; planned start and end; priority; objective when Strategic (only where the workspace has a linked plan). The pane says the project is created as **Draft** and is submitted for approval from KUmmand Center. Attachments as in form 1.
4. **Result** — code and title, "Open in KUmmand Center", each file attached or skipped with the reason, "Create another from this e-mail", "Back to the e-mail".

- Duplicate notice (Q8): "An action item was already created from this e-mail (ACT-…). Create another?"
- Attachment content is fetched from Outlook only for ticked files, at submit, with a progress line; Create is disabled while submitting; a failed submit can be retried without re-entering anything; when the answer is lost, `links` is read again and the pane says whether the record was created (as the dashboard builder does for a lost save).

**Acceptance** — from one e-mail with three attachments: an action item with two of them, an action item inside an Active project, and a Draft project are created and all three appear under "Already in KUmmand Center"; a user without `Projects.Create` never sees the project path; a user who manages no project sees no "Add to a project"; specs on fixtures generated from the DTOs cover defaults from the e-mail, validation, partial attachment success, the duplicate notice and the lost answer.

#### O-6 — Hardening, test record, deployment pack

- **Test record** `Docs/Outlook-Addin-Test-Record.md`: per client of Q3 — sign-in paths, the three conversions, pinned pane, protected message, shared / delegated mailbox — each passed, failed or not supported, with the reason. Against the real API on a **non-production** database.
- **Security review** in the same record: framing limited to the pane's routes; e-mail text never rendered as HTML; tokens absent from URLs and logs; limits enforced on the server; `OutlookAddin.Use` on every route (a reflection test over the controller); the rate limit of Q11.
- **Logging**: one structured line per conversion — user id, record type and id, files attached / skipped, client type. No subject, body or address.
- **Web app**: "Created from e-mail — <sender>, <date>" on the action item and project pages when an `EmailLink` exists and the viewer sees the record.
- **Roles UI**: the `OutlookAddin` area appears in the permission matrix and can be granted per role and per user.
- **Deployment pack**: `Docs/Outlook-Addin-Deployment.md` (app-registration changes; production manifest; upload in the Microsoft 365 admin center under Integrated apps; a pilot group first; versioning; roll-back) and `Docs/Outlook-Addin-User-Guide.md` (one page).

**Acceptance** — an administrator can deploy to a pilot group from the deployment document alone; every acceptance point of O-1 to O-5 passes in one run.

---

## 6. Rules for every work package

### 6.1 Read first
`CLAUDE.md`, `status.md`, `BACKEND_OVERVIEW.md`, `FRONTEND_OVERVIEW.md`, `Docs/WO-2026-11-Closeout-and-Backlog.md`, the files named in the package. For O-3 and O-4 also Microsoft's current Office Add-ins documentation.

### 6.2 The add-in is another door to the same rooms
Every create goes through `ActionItemService`, `ProjectService` and `DocumentService`. The add-in's routes add no right, skip no rule and copy no validation. Flags come from `IProjectAccessService` batch methods; guards are its `Ensure…` methods.

### 6.3 Data and the production database
Additive migrations; state what fails while one is pending. **The development machine is connected to production `ActionsCenter`: no test conversion is made there.** Tests run on in-memory / LocalDB databases; sideload testing uses a non-production database; migrations reach production only on the owner's request with a before / after comparison.

### 6.4 E-mail content
Text only — never stored or rendered as HTML. Addresses are matched to users only through `targets/assignees`. Nothing from the e-mail goes into a log. Values put into notification e-mails go through `EmailPlaceholders.Encode`.

### 6.5 Frontend and dependencies
Standalone components, signals, theme tokens, both themes, keyboard, `*appHasPermission`, `showErrorHere`, `ConfirmDialogComponent`. Allowed without asking: Office.js from Microsoft's CDN (pane routes only) and the MSAL packages already installed. A version upgrade or any other package is an owner decision.

### 6.6 Common acceptance criteria
1. `dotnet build`, `dotnet test`, `ng build`, `ng test` pass with no new warnings or failures.
2. New endpoints in Swagger with their policy; 401 / 403 / 404 as described.
3. No private-workspace record is revealed through `links`, `targets` or an error message — proven by a test.
4. The web app is unchanged for a user who never opens the add-in (old build against new on the existing harness; bundle sizes compared).
5. One rule-removal mutation per rule, each making a test fail.
6. The three documentation files and `CLAUDE.md`'s entity / feature lists updated.

---

## 7. Stop conditions

Stop and ask before continuing if:

- Q1 (the HTTPS address) is unanswered when O-3 needs testing outside the development machine;
- Microsoft's current guidance contradicts a default in Section 3;
- single sign-on would need a client secret in the pane, a new app registration, or a change to how `/api/auth/azure-login` validates tokens;
- a frame header would have to be relaxed for more than the `/outlook-addin` routes;
- a create would need a rule of the web app relaxed, or a second copy of one;
- a new package or a package upgrade is needed;
- anything would write to the production database.

---

## 8. Out of scope

Outlook on mobile; compose-mode commands; event-based activation; reading the mailbox through Microsoft Graph; saving `.msg` / `.eml`; automatic or AI extraction of actions from the e-mail; replying or sending mail from KUmmand Center; calendar and meeting items; the VP inbox; MS Teams; every other integration on the architecture slide; AppSource publication.

---

## Appendix — Traceability to the request

| Requested | Package |
|---|---|
| "He first needs to log in to KUmmand Center when he clicks the add-in" | O-3 |
| "Based on his permissions" | O-1 (`OutlookAddin.Use`, context, targets), O-4 (only permitted actions shown) |
| "Convert the e-mail and its attachments to an action item" | O-2, O-5 form 1 |
| "…or project" | O-2, O-5 form 3 |
| "…or add an action item to an existing project" | O-1 (`targets/projects`), O-5 form 2 |
| Roll-out to users | O-6 |

---

## Amendments — owner decisions, 7 December 2026

### AM-1 — Addresses: localhost for development, `https://apps.ku.ac.ae/actiontracker` for production (answers Q1)

**Owner's answer:** use `http://localhost:5134/` if localhost is possible for now, otherwise the production link `https://apps.ku.ac.ae/actiontracker`.

**What the code and Office allow** (checked at `bf4126d`):

- Outlook loads a task pane only over **HTTPS**, also on localhost. `http://localhost:5134` cannot be the pane's address. It is also the **API's** HTTP port (`launchSettings.json`: `https://localhost:7135; http://localhost:5134`), not the web app's: the Angular app runs on port 4200 and proxies `/api` to `https://localhost:7135`.
- So, **development**: the pane is served from `https://localhost:4200/outlook-addin` (`ng serve --ssl` with a development certificate trusted on the machine; the proxy to `https://localhost:7135` unchanged). A development manifest points there. This works for Outlook on the same machine — desktop, and Outlook on the web in that machine's browser — and for nobody else. The API's own HTTPS port needs no change.
- **Production**: the web app is at `https://apps.ku.ac.ae/actiontracker/` (`baseHref` `/actiontracker/`) and the API at `https://apps.ku.ac.ae/actiontrackerAPIs/api` — same origin, different paths, so no CORS change. The production manifest points at `https://apps.ku.ac.ae/actiontracker/outlook-addin`; every manifest URL carries the `/actiontracker/` path. Section 2's "served together" is corrected by this.
- **Redirect URIs** on the app registration (documented in O-3, done by the owner / IT): the nested-app-authentication redirect for `https://localhost:4200` and for `https://apps.ku.ac.ae`, and the dialog page under each. The existing development redirect is `http://localhost:4200/auth_fallback`; it stays for the web app.

**Order of use:** O-3 to O-5 are built and sideloaded on localhost. The production address is used only by the production manifest that O-6 prepares.

**Accepted (owner, 7 December 2026):** the addresses above, and every other default of Section 3; changes will be asked for after the work orders are complete. A plan still reports findings, but does not wait for a decision a default already gives.

**Decided — the database (owner, 7 December 2026; replaces Section 6.3's production rule, the matching stop condition and the open point below):** `ActionsCenter` is not in real production use yet and is the working database. Sideload and manual testing use it directly; migrations are applied to it per package with the before / after comparison, additive only. Automated tests keep their own databases. Test records are named "TEST — …", listed in the report and soft-deleted afterwards. The database holds about 1,690 real user accounts: a test conversion must not assign, add or notify anyone but the owner and the developers. To be revisited when the application goes into real use. O-6's test record is therefore run against this database.

*Superseded by the decision above:* the database behind localhost.

### AM-2 — Fast-track rules (owner, 9 December 2026)

Every package of this work order is run under `Docs/Fast-Track-to-18-Dec.md`. It replaces Section 1's plan-and-wait cycle (O-3 keeps a one-page plan), the per-package live run except where it names one, and the rule-removal checks for wording and styling. Where it differs from Sections 1, 6 and 7 of this file, it wins. Scope and acceptance points are unchanged.

Baseline changes since this file was written: `ActionItem.Source` exists (WO-2026-12 F-5), so O-1 builds no source column; adding an action item to a project is allowed on Draft, Active and On Hold projects; KUmmand Center's Hangfire has its own schema (`HangFireKUmmand`). The development API is connected to production `ActionsCenter` (close-out, owner action 8). Sideload testing creates real action items and projects, and Section 6.3 forbids that in production. Before O-3's first sideload test one of these is needed, and Claude Code stops to ask which:

1. a non-production database for development (preferred; also closes owner action 8), or
2. the owner's explicit permission to test in production inside **one named private test workspace**, with every record created there listed in the test record and soft-deleted afterwards.

### AM-3 — What O-1 found, and how O-2 and O-5 keep the e-mail (9 December 2026)

O-1 is built (migration `Add_EmailLinks` applied 9 December). Two rules of the application, both newer than this work order, change O-2 and O-5. They replace Q6's "attach the full text as a `.txt` file" and the project attachments of O-2 and O-5.

**The rules found**

- **Uploads accept only** `.pdf`, `.doc`, `.docx`, `.xls`, `.xlsx`, `.ppt`, `.pptx` (`DocumentService`). No `.txt`, no images, no `.msg`.
- **A project takes no new files** (owner's decision of 8 December: comments and documents left the project level; files now belong to action items, status updates and decisions).

**Decisions (defaults, taken so the work does not wait; the owner may change them)**

1. **The e-mail's text is kept on the e-mail link, not as a file.** O-2 adds one nullable column, `EmailLinks.BodyText` (plain text, at most 100,000 characters; the table is new and empty, so the migration is additive on an empty table). The description still receives the text cut to its limit. `attachEmailText` is dropped from both payloads; the text is always kept. A read route returns it only to someone who can see the linked record.
2. **A project created from an e-mail takes no attachments.** The pane's project form shows the e-mail's files as a list with the sentence "Files are not kept on a project. Add them to an action item, a status update or a decision." The upload rule for projects is not reopened.
3. **Action items take the e-mail's files of the accepted types only.** Any other file (an image, a `.msg`, a `.zip`) is listed disabled with the reason, as the pane already does for files that are too large. The accepted list is not widened in this work order.
4. **The web application shows the origin and the text.** O-6's "Created from e-mail — sender, date" line on the action item and project pages gains "Show the e-mail text", read from the link.

**Also from O-1**

- The create-targets lists are a shared service, `Application/Features/CreateTargets` (`ICreateTargetsService`), built on `IProjectAccessService.GetCreatableWorkspaceIdsAsync`, now the only copy of the create rule. WO-2026-15 CM-1 reuses it.
- `OutlookAddin.Use` is held by all active users through their roles (the Q2 default). Who actually gets the add-in is decided when it is deployed to a pilot group (O-6); to limit it before then, remove the grant from a role in Roles Management — the seeder does not put it back.
- Known gap, not fixed here: an inactive workspace is never offered as a target, but the web create routes still accept a create there. A separate small fix, on the owner's word, because it changes who may write.
