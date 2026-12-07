# Superseded — do not run these prompts

**7 December 2026.** The 40 prompts in `prompts/` and the scope deck in this folder were written on 27 November 2026, before WO-2026-11 P-4b (baseline), AM-3 (items on active projects) and D-1 to D-5 (the dashboard framework) were built. They no longer match the code.

Use instead:

- `Docs/WO-2026-12-Executive-Dashboard-Widgets.md` — the dashboard widgets from the mockup deck
- `Docs/WO-2026-13-Outlook-Add-in.md` — the Outlook add-in

What changed in the new work orders:

| Then (27 November) | Now |
|---|---|
| New forecast-date fields on projects and milestones | Not needed: P-4b made the approved dates the baseline and the current planned dates the forecast |
| A widget registry and renderer assumed | Written against the real ones: `WidgetCatalog.cs`, `WidgetDataProvider<T>`, `IWidgetSources`, `WIDGET_REGISTRY`, `SystemDashboards.cs` |
| Snapshot job as a new background service | A Hangfire job (Hangfire has been in the application since the Data Sync feature) |
| Adding an action item to a project from Outlook: Draft projects only | Draft, Active and On Hold projects, for whoever manages the project (AM-3, ownership rule) |
| A new permission area for decisions | None: decisions follow the project permissions and the ownership rule |
| 40 separate prompt files | Two work orders in the WO-2026-11 format: 15 and 6 packages, run with the plan → decisions → build → report cycle |

The scope deck's slides on calculation rules, foundation packages and the Outlook "decision needed" box are out of date in the same ways.
