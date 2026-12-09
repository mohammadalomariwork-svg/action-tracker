import { dashboardRows } from '../../dashboard/shared/dashboard-rows.util';
import {
  DashboardDraft, changedParts, cleanText, descriptionProblem, draftFrom, draftProblem, isDirty, layoutRows, moved,
  nameProblem, newWidget, officeFields, previewBody, rowWidths, saveBody, titleProblem, withDashboardLinks,
  withOfficeWorkspace, DEFAULT_CONTEXT, contextFrom, withContext,
} from './dashboard-draft';
import { f8 } from '../../../shared/testing/f8-fixtures';
import { d4 } from './testing/dashboard-admin-fixtures';
import { f6 } from '../../../shared/testing/f6-fixtures';

describe('dashboard-draft (WO-2026-11 D-4)', () => {
  const load = (): DashboardDraft => draftFrom(d4().detail);

  it('builds the draft from the detail: widgets in order, titles, settings, links, audiences, hidden counts', () => {
    const draft = load();
    expect(draft.name).toBe('Unit performance');
    expect(draft.widgets.map(w => w.widgetKey)).toEqual(['actions.stats', 'actions.by-priority', 'actions.recent', 'strategy.stats', 'staff.scorecard']);
    expect(draft.widgets[2].title).toBe('Latest items');
    expect(draft.widgets[2].settings).toEqual({ topN: 9 });
    expect(draft.widgets[2].hiddenWorkspaceCount).toBe(1);
    expect(draft.hiddenWorkspaceCount).toBe(1);
    expect(draft.assignments.find(a => a.targetId === 'role-gone')?.isAvailable).toBeFalse();
    expect(draft.widgets.every(w => w.uid === w.id)).toBeTrue();
  });

  it('save body: the whole draft with the version; everyone without an id; empty title as null; cleaned name', () => {
    const draft = load();
    draft.name = '  Unit   performance ';
    draft.assignments = [...draft.assignments, { targetType: 'everyone', targetId: '*', name: 'Everyone', isAvailable: true }];
    const added = newWidget({ key: 'risks.top-open', defaultColSpan: 2 });
    draft.widgets = [...draft.widgets, added];
    const body = saveBody(draft, '123');

    expect(body.version).toBe('123');
    expect(body.name).toBe('Unit performance');
    expect(body.assignments.at(-1)).toEqual({ targetType: 'everyone' });
    expect(body.assignments.find(a => a.targetId === 'role-gone')).toBeDefined();   // the server keeps or drops it, never the client silently
    expect(body.widgets.at(-1)).toEqual({ id: null, widgetKey: 'risks.top-open', title: null, colSpan: 2, settings: {}, isVisible: true, workspaceIds: [], audience: [] });
    expect(body.widgets[2].title).toBe('Latest items');
    expect(body.workspaceIds.length).toBe(2);
  });

  it('preview body carries the dashboard id and only then a person to preview as', () => {
    const draft = load();
    expect(previewBody(draft, 'd1').dashboardId).toBe('d1');
    expect('as' in previewBody(draft, 'd1')).toBeFalse();
    expect(previewBody(draft, 'd1', { targetType: 'user', targetId: 'u-17' }).as).toEqual({ targetType: 'user', targetId: 'u-17' });
  });

  describe('which permission a change needs (the server\'s split)', () => {
    const cases: [string, (d: DashboardDraft) => void, { edit: boolean; assign: boolean }][] = [
      ['nothing (a re-spaced name)', d => d.name = ' Unit  performance', { edit: false, assign: false }],
      ['the name', d => d.name = 'Other', { edit: true, assign: false }],
      ['the description', d => d.description = 'x', { edit: true, assign: false }],
      ['the sort order', d => d.sortOrder = 9, { edit: true, assign: false }],
      ['the active flag', d => d.isActive = false, { edit: true, assign: false }],
      ['a dashboard link', d => d.workspaceIds = d.workspaceIds.slice(1), { edit: true, assign: false }],
      ['the order', d => d.widgets = moved(d.widgets, 0, 1), { edit: true, assign: false }],
      ['a span', d => d.widgets[0] = { ...d.widgets[0], colSpan: 1 }, { edit: true, assign: false }],
      ['a setting', d => d.widgets[2] = { ...d.widgets[2], settings: { topN: 3 } }, { edit: true, assign: false }],
      ['a title', d => d.widgets[2] = { ...d.widgets[2], title: 'Mine' }, { edit: true, assign: false }],
      ['visibility', d => d.widgets[3] = { ...d.widgets[3], isVisible: true }, { edit: true, assign: false }],
      ['a widget narrowing', d => d.widgets[2] = { ...d.widgets[2], workspaceIds: [] }, { edit: true, assign: false }],
      ['a removed widget with an audience', d => d.widgets = d.widgets.filter((_, i) => i !== 1), { edit: true, assign: false }],
      ['an assignment', d => d.assignments = d.assignments.slice(1), { edit: false, assign: true }],
      ['a widget audience', d => d.widgets[1] = { ...d.widgets[1], audience: [] }, { edit: false, assign: true }],
      ['a new widget with an audience', d => d.widgets = [...d.widgets, { ...newWidget({ key: 'actions.status', defaultColSpan: 1 }), audience: [d.assignments[0]] }], { edit: true, assign: true }],
    ];
    for (const [what, change, expected] of cases) {
      it(what, () => {
        const original = load();
        const draft = load();
        change(draft);
        expect(changedParts(original, draft)).toEqual(expected);
        expect(isDirty(original, draft)).toBe(expected.edit || expected.assign);
      });
    }
  });

  it('lays out the drawn widgets with the renderer\'s own rows (switched-off and out-of-catalogue ones take no space)', () => {
    const draft = load();
    const rows = layoutRows(draft);
    expect(rows).toEqual(dashboardRows(draft.widgets.filter(w => w.isVisible && w.inCatalog)));
    expect(rows.map(r => r.items.map(i => i.widgetKey))).toEqual([['actions.stats'], ['actions.by-priority', 'actions.recent'], ['staff.scorecard']]);
    expect(rows.map(r => r.layout)).toEqual(['full', 'one-two', 'full']);
    expect(rowWidths('one-two')).toEqual([1 / 3, 2 / 3]);
    expect(rowWidths('halves')).toEqual([0.5, 0.5]);
  });

  it('unlinking a workspace drops the widget narrowings to it and says which widgets changed', () => {
    const draft = load();
    const [alpha, beta] = draft.workspaceIds;
    const { draft: next, narrowed } = withDashboardLinks(draft, [beta]);
    expect(next.workspaceIds).toEqual([beta]);
    expect(next.widgets[2].workspaceIds).toEqual([]);
    expect(narrowed.map(w => w.widgetKey)).toEqual(['actions.recent']);
    expect(next.widgets[2].hiddenWorkspaceCount).toBe(1, 'hidden narrowings are the server\'s to keep');
    expect(withDashboardLinks(draft, []).narrowed).withContext('no dashboard link: a widget narrows on its own').toEqual([]);
    expect(alpha).toBeTruthy();
  });

  it('applies the server\'s name, title and description rules with its wording', () => {
    expect(cleanText('  a \t b  ')).toBe('a b');
    expect(nameProblem('   ')).toBe('Enter a name for the dashboard.');
    expect(nameProblem('x'.repeat(101))).toBe('The dashboard name can be at most 100 characters.');
    expect(nameProblem('ok\u0007')).toBe('The dashboard name contains a character that is not allowed.');
    expect(titleProblem('')).toBeNull();
    expect(titleProblem('t'.repeat(101))).toBe('The widget title can be at most 100 characters.');
    expect(descriptionProblem('d'.repeat(1001))).toBe('The dashboard description can be at most 1000 characters.');
    const draft = load();
    draft.widgets[1] = { ...draft.widgets[1], title: 't'.repeat(101) };
    expect(draftProblem(draft)).toBe('Widget 2: The widget title can be at most 100 characters.');
  });

  it('moves an item', () => {
    expect(moved(['a', 'b', 'c'], 0, 2)).toEqual(['b', 'c', 'a']);
    expect(moved(['a', 'b', 'c'], 2, 0)).toEqual(['c', 'a', 'b']);
  });
});

// WO-2026-12 F-6 step 2 (AM-1): the office workspace pin — read from the detail, sent with every save, left out when
// it is a workspace the caller cannot see, and a change of it needs Edit.
describe('dashboard-draft — office workspace (WO-2026-12 F-6)', () => {
  it('reads the pin from the detail: pinned, hidden, none', () => {
    expect(draftFrom(f6().dashboardPinned).office)
      .toEqual({ id: 'f6000000-0000-4000-8000-000000000001', title: 'Office of the President', hidden: false });
    expect(draftFrom(f6().dashboardHiddenPin).office).toEqual({ id: null, title: null, hidden: true });
    expect(draftFrom(f6().dashboardNoPin).office).toEqual({ id: null, title: null, hidden: false });
    const older = d4().detail as unknown as Record<string, unknown>;
    delete older['officeWorkspaceHidden'];
    expect(draftFrom(older as never).office).withContext('a detail without the fields (older API)').toEqual({ id: null, title: null, hidden: false });
  });

  it('sends the pin, a clear for none, and nothing for a hidden pin (the server keeps it)', () => {
    expect(officeFields(draftFrom(f6().dashboardPinned).office)).toEqual({ officeWorkspaceId: 'f6000000-0000-4000-8000-000000000001' });
    expect(officeFields(draftFrom(f6().dashboardNoPin).office)).toEqual({ clearOfficeWorkspace: true });
    expect(officeFields(draftFrom(f6().dashboardHiddenPin).office)).toEqual({});

    const hiddenBody = saveBody(draftFrom(f6().dashboardHiddenPin), 'v1');
    expect('officeWorkspaceId' in hiddenBody).toBeFalse();
    expect('clearOfficeWorkspace' in hiddenBody).toBeFalse();
    expect(previewBody(draftFrom(f6().dashboardPinned), 'd1').officeWorkspaceId)
      .withContext('the preview draws the draft\'s pin').toBe('f6000000-0000-4000-8000-000000000001');
  });

  it('a pin change needs Edit; the same pin in another case is no change', () => {
    const original = draftFrom(f6().dashboardPinned);
    const other = withOfficeWorkspace(original, 'f6000000-0000-4000-8000-000000000002', 'Digital <Services>');
    expect(changedParts(original, other)).toEqual({ edit: true, assign: false });
    expect(saveBody(other, 'v1').officeWorkspaceId).toBe('f6000000-0000-4000-8000-000000000002');

    const cleared = withOfficeWorkspace(original, null, 'ignored');
    expect(cleared.office).toEqual({ id: null, title: null, hidden: false });
    expect(changedParts(original, cleared)).toEqual({ edit: true, assign: false });
    expect(saveBody(cleared, 'v1').clearOfficeWorkspace).toBeTrue();

    const sameUpper = withOfficeWorkspace(original, original.office.id!.toUpperCase(), 'Office of the President');
    expect(isDirty(original, sameUpper)).toBeFalse();
  });

  it('replacing a hidden pin is a change too (the server refuses it with its reason)', () => {
    const original = draftFrom(f6().dashboardHiddenPin);
    const replaced = withOfficeWorkspace(original, 'f6000000-0000-4000-8000-000000000002', 'Digital <Services>');
    expect(changedParts(original, replaced).edit).toBeTrue();
  });
});

// WO-2026-12 F-8: the context settings — read from the detail, sent with every save (the stored values are no change),
// and a change of them needs Edit.
describe('dashboard-draft — context settings (WO-2026-12 F-8)', () => {
  const D2 = 'f8000000-0000-4000-8000-0000000000d2';
  const D5 = 'f8000000-0000-4000-8000-0000000000d5';
  const none = { department: null, project: null, tracker: null, roadmap: null };

  it('reads the settings: every field present, ids in lower case; an older detail without them = the defaults', () => {
    const draft = draftFrom(f8().detailContext);
    expect(draft.context.filterBar).toEqual({ departments: true, projectType: true, rag: true, period: true });
    expect(draft.context.paperSize).toBe('a3Landscape');
    expect(draft.context.drillTargets.roadmap).toBe(D5);
    expect(draftFrom(f8().detailDefault).context).toEqual({ ...DEFAULT_CONTEXT, drillTargets: none });
    const older = d4().detail as unknown as Record<string, unknown>;
    delete older['context'];
    expect(draftFrom(older as never).context).toEqual({ ...DEFAULT_CONTEXT, drillTargets: none });
    expect(contextFrom({ ...DEFAULT_CONTEXT, drillTargets: { tracker: D2.toUpperCase() } }).drillTargets.tracker).toBe(D2);
  });

  it('every save sends the settings — unchanged, exactly the stored ones (no Edit needed, accepted on a system dashboard)', () => {
    const draft = draftFrom(f8().detailContext);
    expect(saveBody(draft, 'v1').context).toEqual(contextFrom(f8().detailContext.context));
    const system = draftFrom(f8().detailSystem);
    expect(saveBody(system, 'v1').context).toEqual({ ...DEFAULT_CONTEXT, drillTargets: none });
    expect(changedParts(system, { ...system, assignments: [] })).toEqual({ edit: false, assign: true });
  });

  describe('a change needs Edit', () => {
    const cases: [string, (d: DashboardDraft) => DashboardDraft][] = [
      ['a filter-bar switch', d => withContext(d, { filterBar: { rag: false } })],
      ['the required parameter', d => withContext(d, { requires: 'department' })],
      ['the paper', d => withContext(d, { paperSize: 'a4Landscape' })],
      ['a drill target', d => withContext(d, { drillTargets: { department: null } })],
      ['a deleted target replaced', d => withContext(d, { drillTargets: { roadmap: D2 } })],
    ];
    for (const [what, change] of cases) {
      it(what, () => {
        const original = draftFrom(f8().detailContext);
        const next = change(original);
        expect(changedParts(original, next)).toEqual({ edit: true, assign: false });
        expect(saveBody(next, 'v1').context).toEqual(next.context);
      });
    }

    it('the same target in capitals is no change; a part changed keeps the rest', () => {
      const original = draftFrom(f8().detailContext);
      expect(isDirty(original, withContext(original, { drillTargets: { roadmap: D5.toUpperCase() } }))).toBeFalse();
      const next = withContext(original, { filterBar: { period: false } });
      expect(next.context.filterBar).toEqual({ departments: true, projectType: true, rag: true, period: false });
      expect(next.context.drillTargets).toEqual(original.context.drillTargets);
      expect(next.context.paperSize).toBe('a3Landscape');
    });
  });
});
