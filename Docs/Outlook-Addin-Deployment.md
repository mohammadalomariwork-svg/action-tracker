# KUmmand Center — Outlook add-in: sign-in, framing and deployment

> WO-2026-13 O-3 (task-pane shell, manifest, sign-in), O-4 (reading the e-mail). Last updated: 2026-12-09.
> Written for the owner and Digital Services IT. Nothing in this file has been done on Entra ID or IIS by the
> developers: each step names who does it.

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
2. `powershell -File frontend\outlook-addin-manifest\serve-https.ps1` — serves the web app on
   `https://localhost:4200` with the machine's trusted ASP.NET Core development certificate (exported to
   `%LOCALAPPDATA%\KUmmandCenter\addin-dev-cert`, never into the repository).
3. The API on `https://localhost:7135` must allow the origin `https://localhost:4200`: in the local, git-ignored
   `ActionTracker.API/appsettings.json`, `"AllowedOrigins"` lists it (done on the owner's machine on 2026-12-09).
   Production needs no CORS change (same origin).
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

## 6. Production (O-6)

The production manifest points at `https://apps.ku.ac.ae/actiontracker`. It is uploaded by a Microsoft 365
administrator (Integrated apps → Upload custom apps → Office Add-in → the manifest file) to the pilot users — part of
O-6. Before that: the production registration's two addresses (section 3) and a deployment of the web app with the
`web.config` above (section 4).
