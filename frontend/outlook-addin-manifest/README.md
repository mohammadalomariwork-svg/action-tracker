# KUmmand Center — Outlook add-in manifests (WO-2026-13 O-3)

| File | What it is |
|---|---|
| `manifest.template.xml` | The add-in only (XML) manifest, with placeholders. Edit this one. |
| `generate.mjs` | `node generate.mjs` writes the two manifests below; `node generate.mjs --check` fails when they differ from the template. |
| `manifest.localhost.xml` | Development: `https://localhost:4200`, name "KUmmand Center (localhost)". Sideload it on the development machine. |
| `manifest.production.xml` | Production: `https://apps.ku.ac.ae/actiontracker`. Uploaded by the Microsoft 365 administrator (O-6). |
| `serve-https.ps1` | Serves the web app on `https://localhost:4200` with the machine's trusted ASP.NET Core development certificate. Since 2026-12-28 it only runs `npm start` in `action-tracker-ui`, which always serves HTTPS. |

The manifests differ in their base address, their add-in id and their name, so a development sideload and the pilot
can be installed side by side. Raise `VERSION` in `generate.mjs` for every change uploaded to Microsoft 365.

What the manifest declares: the message **read** surface only, one ribbon button "KUmmand Center" that opens the
task pane (pinnable), permission `ReadItem`, Mailbox requirement set 1.8 or later. No compose surface, no event-based
activation, no mobile form factor. The icons and the function file live in
`action-tracker-ui/src/assets/outlook-addin/`; the pane is the app's `/outlook-addin` route.

Sign-in, redirect addresses, framing and deployment: `Docs/Outlook-Addin-Deployment.md`.
