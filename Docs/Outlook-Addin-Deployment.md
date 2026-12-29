# KUmmand Center — Outlook add-in: sign-in, framing and deployment

> WO-2026-13 O-3 (task-pane shell, manifest, sign-in), O-4 (reading the e-mail), O-6 (production roll-out, pilot,
> versioning, roll-back, operations), O-6-02 (the assignee lookup by POST), O-6-03 (the icons; manifest version `1.0.1.0`). Last updated: 2026-12-10.
> Written for the owner, Digital Services IT and the Microsoft 365 administrator. Nothing in this file has been done
> on Entra ID, IIS or the Microsoft 365 admin center by the developers: each step names who does it.
>
> **Order for the first production roll-out:** section 6.1 (before the upload) → 6.2 (the manifest) → 6.3 (upload to
> the pilot group) → 6.4 (pilot checks) → 6.5 (widening). Sections 6.6 and 6.7 are for later versions and for undoing.

## 1. What is installed

| Piece | Where | Notes |
|---|---|---|
| Manifest (add-in only, XML) | `frontend/outlook-addin-manifest/manifest.localhost.xml`, `manifest.production.xml` | Generated from `manifest.template.xml` by `node generate.mjs`. Message **read** surface, one ribbon button "KUmmand Center" (pinnable task pane), permission `ReadItem`, Mailbox 1.8 or later. No compose, no event-based activation, no mobile |
| Task pane | the web app's `/outlook-addin` route | Same build and same server as the web app. Production: `https://apps.ku.ac.ae/actiontracker/outlook-addin` |
| Sign-in dialog page | `/outlook-addin/auth-dialog` | Opened by Outlook's dialog where nested app authentication is not available |
| Function file, icons | `/assets/outlook-addin/` | `commands.html`, icons 16 / 32 / 64 / 80 / 128 px |

Add-in ids: localhost `a4d0300b-0569-4b3d-adfd-34b482574321` ("KUmmand Center (localhost)"), production
`b5deba01-cca7-4a44-96a0-a08dfa9d9cd5` ("KUmmand Center"). The two can be installed side by side.

**Outlook clients** (WO-2026-13 Q3): Outlook on the web, new Outlook for Windows, classic Outlook for Windows
(Microsoft 365), Outlook for Mac — reading an e-mail. Not Outlook mobile, not compose.

Microsoft's validator (`npx office-addin-manifest validate`, version 3.0.1, run once on 2026-12-09 without adding it to
`package.json`): **both manifests are valid** — 0 errors, 0 warnings, 25 information items each; platforms named: Outlook
on Windows (Microsoft 365), Outlook on Mac, Outlook on the web. Nothing had to be changed. Here the validator reaches
Microsoft's service only with `NODE_OPTIONS=--use-system-ca` (the network's TLS inspection; certificate checks stay on).
Outlook itself checks the manifest again when it is sideloaded or uploaded.

## 2. How the pane signs in

In this order (WO-2026-13 Q5; owner decisions of 2026-12-09):

1. **A KUmmand Center session already in the pane's storage** → continue. The pane's storage belongs to Outlook; a
   session in the browser's web app is not assumed.
2. **Nested app authentication (NAA)**, where Outlook reports the `NestedAppAuth 1.1` requirement set (checked when the
   pane opens): a token without any prompt, for the same scope the web app asks for
   (`api://<client id>/access_as_user`), then the web app's existing exchange `POST /api/auth/azure-login`.
3. **"Sign in with Microsoft"**: NAA's own sign-in popup where NAA works; elsewhere the Office dialog opens
   `/outlook-addin/auth-dialog`, which runs the web app's normal Microsoft sign-in and hands the token to the pane
   through Office's `messageParent` — never through an address. (That window is then also signed in to the web app;
   accepted by the owner.)
4. **"Use a KUmmand Center account"**: the existing local sign-in.

Then `GET /api/outlook-addin/context`. Without the `OutlookAddin.Use` permission the pane shows: "You do not have
access to the Outlook add-in. Ask your administrator for the OutlookAddin permission." Sign out is in the pane's footer.

MSAL stays at `@azure/msal-browser` 3.30.0 (owner, 2026-12-09). The 3.x line is no longer the supported one; the
nestable client used here exists in it.

## 3. App-registration redirect addresses — for IT (not done yet)

Add these four **single-page application (SPA)** redirect URIs. Nothing else changes: no new API permission, no new
scope, no secret, and the existing redirect URIs stay as they are.

**Development registration** — client id `4b1ceb12-9cf9-4d79-a919-5428a59aa5eb`, platform *Single-page application*:

```
brk-multihub://localhost:4200
https://localhost:4200/outlook-addin/auth-dialog
```

**Production registration** — client id `8fef5759-4a09-444c-b4b3-3eca4fc4834e`, platform *Single-page application*:

```
brk-multihub://apps.ku.ac.ae
https://apps.ku.ac.ae/actiontracker/outlook-addin/auth-dialog
```

- `brk-multihub://…` lets Outlook broker the sign-in for the add-in (nested app authentication). Its value is the
  domain the pane is served from (with the port on localhost); no path.
- The `…/outlook-addin/auth-dialog` address is the page the Office dialog signs in on, where NAA is not available.
- Until these are in place, Microsoft sign-in in the pane fails with a redirect error from Microsoft
  (AADSTS50011 or similar); "Use a KUmmand Center account" still works.

## 4. Framing — for IT, with the production deployment

Outlook on the web and new Outlook show the pane inside a frame of a Microsoft page. The site's `web.config` sends
`X-Frame-Options: SAMEORIGIN` on every page, which forbids that. Since O-3, `frontend/action-tracker-ui/public/web.config`
carries three IIS URL Rewrite **outbound rules** that apply **only** to the add-in's pages
(`/actiontracker/outlook-addin…` and `/actiontracker/assets/outlook-addin/commands.html`):

| Rule | Effect on those pages only |
|---|---|
| "Outlook add-in: no X-Frame-Options" | removes `X-Frame-Options` |
| "Outlook add-in: frame-ancestors" | `Content-Security-Policy: frame-ancestors 'self' https://*.office.com https://*.office365.com https://*.cloud.microsoft https://*.outlook.com https://*.live.com` (option b, owner 2026-12-09) |
| "Outlook add-in: opener policy" | `Cross-Origin-Opener-Policy: unsafe-none` (Microsoft's fix for the Office dialog closing at once, error 12006) |

Every other page keeps its headers. A production build opened outside Outlook shows only "Open this from Outlook" and
a link to the web app, whoever frames it.

Needs: the **IIS URL Rewrite module** (already used by this site's inbound rule). The rules change response headers
only, so they work with IIS compression; an "HTTP Error 500.52" on a pane page would mean a rule was changed to
rewrite the response body.

**Check after deployment** (any machine that reaches the site):

```
curl -sI https://apps.ku.ac.ae/actiontracker/outlook-addin | findstr /I "x-frame content-security cross-origin-opener"
curl -sI https://apps.ku.ac.ae/actiontracker/ | findstr /I "x-frame content-security cross-origin-opener"
```

The first shows the `frame-ancestors` line and `unsafe-none` and no `X-Frame-Options`; the second shows
`X-Frame-Options: SAMEORIGIN` and `same-origin-allow-popups` as before.

### Fall-back to option (a) during the pilot

If a supported client shows an empty pane or "refused to connect" while the browser's console names
`frame-ancestors`, Microsoft is framing the pane from a domain not on the list. Then, in the deployed `web.config`:

1. delete the rule **"Outlook add-in: frame-ancestors"** (the whole `<rule>…</rule>`);
2. keep the other two rules.

The add-in's pages are then framable from any site (option a); the rest of the site is unchanged, and the
"Open this from Outlook" screen still applies to a production build outside Outlook. Tell the developers which
client and which domain it was, so the list can be corrected and option (b) restored.

## 5. Development on this machine (localhost)

1. Stop any `ng serve` on port 4200.
2. `npm start` in `frontend/action-tracker-ui` (or `powershell -File frontend\outlook-addin-manifest\serve-https.ps1`,
   which runs it) — since 2026-12-28 the development server always serves the web app on `https://localhost:4200`,
   with the machine's trusted ASP.NET Core development certificate exported by `scripts/dev-cert.mjs` to the
   git-ignored `frontend/action-tracker-ui/.ssl` folder (never committed). Until 2026-12-28 the certificate was
   exported to `%LOCALAPPDATA%\KUmmandCenter\addin-dev-cert`; that folder is no longer read.
3. The API on `https://localhost:7135` must allow the origin `https://localhost:4200`: in the local, git-ignored
   `ActionTracker.API/appsettings.json`, `"AllowedOrigins"` lists it (added on the owner's machine on 2026-12-09;
   since 2026-12-28 `http://localhost:4200` is no longer listed, and `App:FrontendBaseUrl` is
   `https://localhost:4200`). Production needs no CORS change (same origin).
4. Sideload `frontend/outlook-addin-manifest/manifest.localhost.xml`: in Outlook on the web or new Outlook open
   `https://aka.ms/olksideload` → My add-ins → Custom add-ins → Add a custom add-in → Add from file. Classic Outlook:
   Get Add-ins → My add-ins → Add a custom add-in. If "Custom add-ins" is missing, the tenant does not let the user
   sideload — an Exchange administrator allows it (role "My Custom Apps").
5. Open an e-mail → **KUmmand Center** on the ribbon.

The localhost add-in works only on this machine (Outlook on the desktop, or Outlook on the web in this machine's
browser). The development registration needs the two development addresses of section 3.

**Without Outlook (O-4):** a development build opened in a plain browser tab as `/outlook-addin?mock=1` shows sample
e-mails (a picker above the pane; each choice acts like selecting another e-mail) — sign in with a KUmmand Center
account. The tab remembers it; `?mock=0` ends it. A production build ignores it, and inside Outlook the real e-mail is
always read.

## 6. Production roll-out (O-6)

### 6.1 Before the upload — the owner and IT

| # | Step | Who | Done when |
|---|---|---|---|
| 1 | Deploy the API and the web app **together** from the same commit (O-6-02 or later). Since O-6 the pane asks for an e-mail's records with `POST /api/outlook-addin/links` (the message id in the body, no longer in the address), and since O-6-02 for the assignee suggestions with `POST /api/outlook-addin/targets/assignees` (the place and the addresses in the body): a pane and an API from different packages cannot list "Already in KUmmand Center" or cannot suggest people | Owner / IT | The web app's footer build and the API's build are the same commit |
| 2 | Database: migrations `Add_EmailLinks` and `Add_EmailLinkBodyText` applied (ActionsCenter: both applied on 9 December 2026). O-6 and O-6-02 have no migration | Owner | `__EFMigrationsHistory` lists both |
| 3 | The production registration's two redirect addresses (section 3) | IT (Entra ID) | Both listed under *Single-page application* |
| 4 | The `web.config` with the three outbound rules (section 4), and the two `curl` checks of section 4 | IT (IIS) | The first `curl` shows `frame-ancestors`, the second `X-Frame-Options: SAMEORIGIN` |
| 5 | Who may use it: `OutlookAddin.Use` is held by every role that may create action items (the WO-2026-13 Q2 default — all 1,690 active users on 9 December). The Microsoft 365 assignment (6.3) decides who **sees** the button; the permission decides who may **use** it. To keep the pilot strictly to the pilot group, either leave the permission as it is (people outside the group have no button) or remove it from roles and grant it to the pilot users only: **Role Permissions** (`/admin/permissions/roles`) — the row **OutlookAddin**, the switch in the column **Use**, per role; **User Permission Overrides** (`/admin/permissions/users`) — search the person → new override: Area **OutlookAddin**, Action **Use**, Type **Granted** (or **Revoked** to keep one person out) | Owner | Decided |
| 6 | A pilot group: a Microsoft 365 group or a mail-enabled security group, e.g. "KUmmand Center Outlook pilot", with the pilot users (suggested: 5–15 people across Outlook on the web, new Outlook, classic Outlook and Outlook for Mac). Microsoft recommends assigning add-ins to groups: people added to the group later get the add-in, people removed lose it | Owner / IT | The group exists |

### 6.2 The production manifest — the developers or the owner

1. In `frontend/outlook-addin-manifest/generate.mjs`, `VERSION` is the manifest's version (four numbers, today
   `1.0.1.0` — raised by O-6-03 for the new icons). For the **first** upload leave it. For every later upload raise it (section 6.6).
2. `node generate.mjs` writes `manifest.production.xml` (id `b5deba01-cca7-4a44-96a0-a08dfa9d9cd5`, name "KUmmand
   Center", pages under `https://apps.ku.ac.ae/actiontracker`). `node generate.mjs --check` must print `same` for both
   manifests and exit 0 — the committed files are then exactly what the template gives.
3. Optional: `npx office-addin-manifest validate manifest.production.xml` (here with `NODE_OPTIONS=--use-system-ca`) —
   0 errors, 0 warnings on 9 December 2026.
4. Hand the file `manifest.production.xml` to the Microsoft 365 administrator. Never upload `manifest.localhost.xml`
   to the tenant: it points at `https://localhost:4200`.

### 6.3 Upload to the pilot group — the Microsoft 365 administrator

Needs an administrator who may deploy add-ins (Microsoft: Exchange admins can assign add-ins; Global admins can too).
Microsoft's page: *Deploy Office Add-ins in the Microsoft 365 admin center*
(`learn.microsoft.com/microsoft-365/admin/manage/manage-deployment-of-add-ins`). The admin center's labels change
from time to time; the steps below follow that page as read on 10 December 2026.

1. Sign in to the **Microsoft 365 admin center** → **Show all** → **Settings** → **Integrated apps**.
2. **Upload custom apps**. If asked for an app type, choose **Office Add-in** (not *Teams app*: this add-in has an
   add-in-only XML manifest). Microsoft also offers the older route **Add-ins** (link near the top of Integrated apps)
   → **Deploy Add-in** → **Next** → the custom / line-of-business option; either works for an XML manifest.
3. Choose **upload the manifest file from this device**, pick `manifest.production.xml`, **Upload**. The admin center
   shows the add-in's name "KUmmand Center" and the permission it asks for: *read the item* (`ReadItem`).
4. Users: **Specific users/groups** → search for the pilot group → add it. (Not *Everyone*; *Just me* only for a
   first look by the administrator.)
5. Accept the permission request and **Deploy** / **Finish deployment**. A green check means it is deployed.
6. Tell the pilot users that **it can take 24 to 72 hours** for the button to appear (Microsoft's figure), and that
   they may need to close and reopen Outlook. In Outlook on the web and new Outlook it is under **Apps** on a read
   e-mail; in classic Outlook on the ribbon of a read e-mail. They can pin the pane (the pin icon in the pane's title
   bar).
7. Give the pilot users `Docs/Outlook-Addin-User-Guide.md` (one page).

### 6.4 Pilot checks — the owner with the pilot users

Use `Docs/Outlook-Addin-Test-Record.md`: each case per client (sign-in paths, the three conversions, pinned pane,
protected message, shared / delegated mailbox) is marked passed, failed or not supported, with the reason, on the
day it is run. Errors the pilot users see in the pane are shown with the server's reason; an "Open this from Outlook"
page or an empty pane is a framing problem (section 4, fall-back).

### 6.5 Widening

Integrated apps → **KUmmand Center** → **Users** → under *Assigned users* add groups (or **Everyone**) → **Update**.
The same 24–72 hours apply. Nothing changes on the server.

### 6.6 Versions — what needs a new upload

| Change | New upload? |
|---|---|
| The pane's screens, rules, texts (anything under the web app's `/outlook-addin`), the API | **No.** The pane is a page of the web app: deploying the web app and the API (together — 6.1 step 1) updates every user at the next pane opening |
| The manifest: button label, icons, permission, host address, requirement sets, a new surface | **Yes.** Raise `VERSION` in `generate.mjs` (e.g. `1.0.0.0` → `1.0.1.0`; never lower, never reuse), `node generate.mjs`, commit the two manifests, then Integrated apps → **KUmmand Center** → **Update** (bottom right of the properties pane) → upload the new file. Microsoft: users get it the next time they start Outlook |

Record each upload: date, `VERSION`, the commit of the manifest, who uploaded it.

### 6.7 Roll-back

Pick the smallest step that removes the problem:

| Problem | Step | Effect |
|---|---|---|
| A fault in the pane or the API | Redeploy the previous web app **and** API (the same earlier commit for both — 6.1 step 1) | Every user, at the next pane opening; no Microsoft 365 change |
| Stop all use at once, keep the add-in installed | **Role Permissions**: switch off **OutlookAddin → Use** for every role (for one person: a **User Permission Overrides** entry with Type **Revoked**) | At the next request: every add-in route answers 403 and the pane shows "You do not have access to the Outlook add-in"; the web app is unaffected |
| A faulty manifest upload | Take the previous manifest file from git, raise `VERSION` above the faulty one (Microsoft 365 does not accept a lower one) and **Update** as in 6.6 | At the next Outlook start |
| Take the add-in away from people | Integrated apps → **KUmmand Center** → **Users** → remove the groups → **Update**; or remove the add-in: **Overview** → **Remove app** → confirm | The button goes away within Microsoft's propagation time (24–72 hours); use the permission step above meanwhile |

Nothing is deleted on the server by any of these: records created from e-mails and their `EmailLinks` rows stay, and
the "Created from e-mail" line keeps showing on their pages. No database roll-back is needed (O-6 has no migration).

## 7. Operating it — for IT and the owner

**Rate limit (owner decision, O-6).** The two convert routes (`POST /api/outlook-addin/action-items` and
`/projects`) accept **30 requests per user in any 10 minutes, the two routes together** (ASP.NET Core's built-in
sliding-window limiter, ten one-minute segments). The 31st answers **429** with `Retry-After` and "Too many records
created from Outlook: at most 30 in 10 minutes. Wait a few minutes, then try again." — the pane shows that text on the
form and keeps what was typed. Reads (context, targets, links) are not limited; requests refused for a missing
permission are not counted. **A request that passes sign-in and the permissions counts even when the convert route
then refuses it** (a bad payload, a refused field, a place that is not a target): the limit is 30 tries, not 30 records. The count is kept in the memory of the API process: an application-pool recycle starts it
again, and if the API ever runs on more than one server each counts its own.

**Log line (O-6).** Each conversion writes one Information line through the API's Serilog configuration:

```
Outlook add-in conversion: user {UserId} created {EntityType} {EntityId}; files attached {FilesAttached}, skipped {FilesSkipped}; client {Client}
```

`Client` is the Office platform the pane reports (`PC`, `OfficeOnline`, `Mac`, `Universal`, `iOS`, `Android`), else
`unknown`. **No subject, body, address or file name is ever logged**, and a refused conversion writes no such line.
A request refused by the rate limit writes one Warning line with the user id only.

**What reaches the server before Create.** The e-mail's message id (in the body of `POST …/links`) and the addresses of
its sender and recipients (for the assignee suggestions, in the body of `POST …/targets/assignees` since O-6-02, at most
50). Neither is ever in an address, so neither reaches the IIS or a proxy's request log. Everything
else of the e-mail — subject, text, the ticked files — is sent only when the user presses Create.

**What is kept.** An action item or project created from an e-mail keeps one `EmailLinks` row: subject, sender name and
address, received time, the e-mail's plain text (up to 100,000 characters), who created it and when. It is shown on
the record's page ("Created from e-mail — sender, date" and "Show the e-mail text") to anyone who can see the record,
and to nobody else.
