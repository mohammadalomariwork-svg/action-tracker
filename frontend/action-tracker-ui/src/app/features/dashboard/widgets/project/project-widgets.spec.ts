import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { Router, provideRouter } from '@angular/router';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { of } from 'rxjs';

import { WidgetKey, WidgetState } from '../../../../models/dashboard-widget.model';
import { ProjectDecision } from '../../../../models/project-decision.model';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { DecideDialogComponent } from '../../../../shared/components/decide-dialog/decide-dialog.component';
import { ToastService } from '../../../../core/services/toast.service';
import { ActionDrill, RowDrill, WidgetDrill } from '../../shared/drilldown.model';
import { DashboardWidget } from '../dashboard-widget';
import { WIDGET_REGISTRY } from '../widget-registry';
import { w3 } from '../../../../shared/testing/w3-fixtures';
import F3 from '../../../projects/components/project-decisions/testing/api-fixtures-f3.json';
import { textLines } from './project-latest-status-widget.component';
import { ProjectProgressHistoryWidgetComponent } from './project-progress-history-widget.component';

// WO-2026-12 W-3: the seven project drill-down widgets draw the server's figures for the context's project, label every
// "vs plan" as Actions done against the planned % (AM-11) with Completion as a figure of its own, show what the project
// page's header card does not (AM-8), show texts as text, offer a button only where the server's flag and the route's
// permission allow it, list exactly a figure's rows behind it, and answer a project that is not the viewer's with one
// sentence and no name.

type AnyWidget = DashboardWidget<unknown>;
const ERP = 'a3000000-0000-4000-8000-0000000000b1';
const KEYS: WidgetKey[] = ['project.header', 'project.stats', 'project.milestones', 'project.progress-history',
  'project.decisions', 'project.risks-issues', 'project.latest-status'];

let granted: (area: string, action: string) => boolean = () => true;

function setUp() {
  granted = () => true;
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
      { provide: PermissionStateService, useValue: { permissions$: of([]), hasPermission: (a: string, b: string) => granted(a, b) } },
    ],
  });
}

function create(key: WidgetKey, data: unknown, settings: object = {}): { f: ComponentFixture<AnyWidget>; drills: WidgetDrill[] } {
  const f = TestBed.createComponent(WIDGET_REGISTRY.get(key)!.component) as ComponentFixture<AnyWidget>;
  f.componentRef.setInput('state', { data, loading: false, failed: false } as WidgetState<unknown>);
  f.componentRef.setInput('settings', settings);
  f.detectChanges();
  const drills: WidgetDrill[] = [];
  f.componentInstance.drill.subscribe(d => drills.push(d));
  return { f, drills };
}

const el = (f: ComponentFixture<unknown>) => f.nativeElement as HTMLElement;
const text = (f: ComponentFixture<unknown>) => el(f).textContent!.replace(/\s+/g, ' ').trim();
const buttons = (f: ComponentFixture<unknown>) =>
  [...el(f).querySelectorAll('.pw-actions .btn')].map(b => b.textContent!.replace(/\s+/g, ' ').trim());
const tile = (f: ComponentFixture<unknown>, label: string) =>
  [...el(f).querySelectorAll('app-dash-stat')].find(t => t.querySelector('.ds__label')?.textContent?.trim() === label)!;
const clickTile = (f: ComponentFixture<unknown>, label: string) => (tile(f, label).querySelector('button') as HTMLButtonElement).click();
const byText = (f: ComponentFixture<unknown>, sel: string, words: string) =>
  [...el(f).querySelectorAll(sel)].find(b => b.textContent!.includes(words)) as HTMLElement;

describe('Project drill-down widgets (WO-2026-12 W-3)', () => {
  beforeEach(() => setUp());

  describe('every key', () => {
    it('answers a project that is not the viewer\'s with one sentence and no name — like a made-up one', () => {
      for (const key of KEYS) {
        const frame = { ...w3().headerUnavailable, tiles: [], milestones: [], points: [], decisions: [], rows: [], kinds: [], buttons: [] };
        const { f } = create(key, frame);
        expect(text(f)).withContext(key).toContain('This project is not available to you.');
        expect(el(f).querySelector('table, .pw-list, .ds__value, .hist')).withContext(key).toBeNull();
      }
    });

    it('asks for a project while the context has none; the office\'s own sentence while no office is chosen', () => {
      for (const key of KEYS.filter(k => k !== 'project.decisions')) {
        const frame = { ...w3().headerChoose, tiles: [], milestones: [], points: [], decisions: [], rows: [], kinds: [] };
        expect(text(create(key, frame).f)).withContext(key).toContain('Choose a project.');
        const notReady = { ...w3().headerNotReady, tiles: [], milestones: [], points: [], decisions: [], rows: [], kinds: [] };
        expect(text(create(key, notReady).f)).withContext(key).toContain('Choose a workspace to see its figures.');
      }
    });
  });

  describe('project.header', () => {
    it('shows what the project page\'s header card does not (AM-8): RAG, objective, baseline end, last update', () => {
      const { f } = create('project.header', w3().header);
      const t = text(f);
      expect(t).toContain('PRJ-2026-071 ERP <upgrade> & cut-over');
      expect(el(f).querySelector('upgrade')).withContext('a name is text, never markup').toBeNull();
      expect(el(f).querySelector('app-rag-badge')!.textContent).toContain('Red');
      expect(t).toContain('SO-004 Modernise <core> systems');
      expect(t).toContain('Mar 15, 2027');
      expect(t).toContain('Forecast 12 working days behind');
      expect(t).toContain('Dec 2, 2026');
      expect(t).toContain('7 days ago');
      for (const repeated of ['Project manager', 'Sponsor', 'Planned end', 'Actual', 'Classification', 'Mar 31, 2027'])
        expect(t).withContext(repeated).not.toContain(repeated);
    });

    it('offers each button chosen, in the order chosen, only where the server\'s flag and the route\'s permission allow it', () => {
      expect(buttons(create('project.header', w3().header).f)).toEqual(['Open full project plan', 'Request status update', 'Assign action']);

      const reordered = w3().header;
      reordered.buttons = ['assign', 'open'];
      expect(buttons(create('project.header', reordered).f)).toEqual(['Assign action', 'Open full project plan']);

      // No flag: no button that would end in 403.
      expect(buttons(create('project.header', w3().headerStale).f)).toEqual(['Open full project plan']);

      // The flag without the permission the route checks: no button either.
      granted = (area, action) => !(area === 'Projects' && action === 'View') && !(area === 'ActionItems' && action === 'Create');
      expect(buttons(create('project.header', w3().header).f)).toEqual(['Open full project plan']);
    });

    it('leads to the project page; Assign action to its List view, where project items are added', () => {
      const { f } = create('project.header', w3().header);
      const links = [...el(f).querySelectorAll('.pw-actions a')].map(a => a.getAttribute('href'));
      expect(links).toEqual([`/projects/${ERP}`, `/projects/${ERP}?view=list`]);
    });

    it('marks a stale project "Stale: N days" and says when nothing was submitted', () => {
      const t = text(create('project.header', w3().headerStale).f);
      expect(t).toContain('Stale: 23 days');
      expect(t).toContain('None submitted');
      expect(t).toContain('No baseline yet');
      expect(t).toContain('None');
    });

    it('requests a status update once and says so; a refusal shows the server\'s reason here', () => {
      const http = TestBed.inject(HttpTestingController);
      const { f } = create('project.header', w3().header);
      const request = () => byText(f, '.pw-actions button', 'Request') as HTMLButtonElement;
      request().click();
      f.detectChanges();
      expect(request().disabled).toBeTrue();
      http.expectOne(r => r.method === 'POST' && r.url.endsWith(`/projects/${ERP}/status-updates/request`)).flush({ success: true, data: {} });
      f.detectChanges();
      expect(el(f).querySelector('[role="status"]')!.textContent).toContain('Status update requested');
      expect(request().textContent).toContain('Requested');

      const again = create('project.header', w3().header).f;
      (byText(again, '.pw-actions button', 'Request') as HTMLButtonElement).click();
      http.expectOne(r => r.method === 'POST').flush({ success: false, message: 'A status update was requested less than 24 hours ago.' },
        { status: 409, statusText: 'Conflict' });
      again.detectChanges();
      const note = el(again).querySelector('[role="status"]')!;
      expect(note.textContent).toContain('requested less than 24 hours ago');
      expect(note.classList).toContain('ph__note--bad');
      http.verify();
    });
  });

  describe('project.stats', () => {
    it('draws the tiles chosen, in the order chosen', () => {
      const data = w3().stats;
      data.tiles = ['risks', 'doneVsPlan', 'completion'];
      const labels = [...el(create('project.stats', data).f).querySelectorAll('.ds__label')].map(l => l.textContent!.trim());
      expect(labels).toEqual(['Risks / issues', 'Actions done vs plan', 'Completion']);
    });

    it('AM-11: "vs plan" is Actions done against the planned %; Completion is its own figure, never against plan', () => {
      const { f } = create('project.stats', w3().stats);
      const vsPlan = tile(f, 'Actions done vs plan');
      expect(vsPlan.querySelector('.ds__value')!.textContent!.trim()).toBe('30%');
      expect(vsPlan.textContent).toContain('Plan 55% · 25 pts behind');
      expect(vsPlan.textContent).not.toContain('62.5');
      const completion = tile(f, 'Completion');
      expect(completion.querySelector('.ds__value')!.textContent!.trim()).toBe('62.5%');
      expect(completion.textContent).toContain('Planned window passed');
      expect(completion.textContent).not.toContain('plan ');
    });

    it('forecast finish: the planned end against the baseline; a Completed project\'s actual end (AM-8)', () => {
      const { f } = create('project.stats', w3().stats);
      expect(tile(f, 'Forecast finish').textContent).toContain('Mar 31, 2027');
      expect(tile(f, 'Forecast finish').textContent).toContain('12 working days late vs baseline');

      const done = create('project.stats', w3().statsCompleted).f;
      expect(tile(done, 'Finished').textContent).toContain('Nov 20, 2026');
      expect(tile(done, 'Finished').textContent).toContain('Finished 3 working days late');
      expect(tile(done, 'Actions done vs plan').textContent).toContain('No baseline: no plan to compare');
    });

    it('milestones, actions and the last update read as the server counted them', () => {
      const { f } = create('project.stats', w3().stats);
      expect(tile(f, 'Milestones').textContent).toContain('1 of 5');
      expect(tile(f, 'Milestones').textContent).toContain('1 late · 1 at risk');
      expect(tile(f, 'Open actions').textContent).toContain('6');
      expect(tile(f, 'Open actions').textContent).toContain('2 overdue');
      expect(tile(f, 'Risks / issues').textContent).toContain('2 / 1');
      expect(tile(f, 'Risks / issues').textContent).toContain('2 rated high or critical');
      expect(tile(f, 'Last status update').textContent).toContain('7 days ago');
    });

    it('each tile lists exactly the rows behind it: milestones in the drawer, the project\'s items through the widget', () => {
      const data = w3().stats;
      const { f, drills } = create('project.stats', data);
      clickTile(f, 'Milestones');
      expect((drills[0] as RowDrill).rows.length).toBe(data.milestonesTotal);
      expect((drills[0] as RowDrill).rows[1].link).toEqual(['/projects', ERP, 'milestones', data.milestones[1].id]);
      clickTile(f, 'Open actions');
      expect((drills[1] as ActionDrill).filter).toEqual({ projectId: ERP, openOnly: true });
      clickTile(f, 'Actions done vs plan');
      expect((drills[2] as ActionDrill).filter).toEqual({ projectId: ERP });
    });

    it('the update, timeline and risk tiles open the project\'s views', () => {
      const router = TestBed.inject(Router);
      const go = spyOn(router, 'navigate').and.resolveTo(true);
      const { f } = create('project.stats', w3().stats);
      clickTile(f, 'Risks / issues');
      clickTile(f, 'Last status update');
      clickTile(f, 'Completion');
      expect(go.calls.allArgs().map(a => (a[1] as { queryParams: { view: string } }).queryParams.view)).toEqual(['risks', 'updates', 'gantt']);
    });
  });

  describe('project.milestones', () => {
    it('lists each milestone with its baseline, forecast, variance, % done and status; gates and keys marked', () => {
      const data = w3().milestones;
      const { f } = create('project.milestones', data);
      const rows = el(f).querySelectorAll('tbody tr');
      expect(rows.length).toBe(data.milestones.length);
      expect(rows[1].textContent).toContain('Gate');
      expect(rows[1].textContent).toContain('Data migration <signed off>');
      expect(rows[1].textContent).toContain('5 working days late');
      expect(rows[1].textContent).toContain('Overdue');
      expect(rows[2].textContent).toContain('Key');
      const added = rows[3].textContent!;
      expect(added).toContain('Added after approval');
      expect(rows[3].querySelectorAll('td')[3].textContent!.trim()).toBe('—');
      expect([...el(f).querySelectorAll('thead th')].map(h => h.textContent!.trim()))
        .toEqual(['Milestone', 'Phase', 'Baseline', 'Forecast', 'Variance', '% done', 'Status']);
      expect(rows[3].textContent).toContain('No phase');
    });

    it('gates and key milestones only, without the phase column', () => {
      const { f } = create('project.milestones', w3().milestonesKeyOnly);
      expect(el(f).querySelectorAll('tbody tr').length).toBe(2);
      expect(text(f)).toContain('Gates and key milestones');
      expect([...el(f).querySelectorAll('thead th')].map(h => h.textContent!.trim())).not.toContain('Phase');
    });

    it('a row opens the milestone\'s page', () => {
      const go = spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
      const data = w3().milestones;
      const { f } = create('project.milestones', data);
      (el(f).querySelectorAll('tbody .row-btn')[2] as HTMLButtonElement).click();
      expect(go).toHaveBeenCalledOnceWith(['/projects', ERP, 'milestones', data.milestones[2].id]);
    });
  });

  describe('project.progress-history', () => {
    it('a bar per week recorded and the live one, coloured and named by that week\'s RAG; a gap names a week not recorded', () => {
      const data = w3().history;
      const { f } = create('project.progress-history', data);
      const bars = [...el(f).querySelectorAll('.hist__bar-btn')];
      expect(bars.length).toBe(data.points.filter(p => p.actionsDone != null).length);
      expect(el(f).querySelectorAll('.hist__gap').length).toBe(2);
      expect(bars[2].getAttribute('aria-label')).toBe('Week ending Nov 15, 2026: Actions done 18%, plan 30%, Amber');
      expect(bars[2].querySelector('.hist__bar')!.classList).toContain('hist__bar--amber');
      expect(bars.at(-1)!.getAttribute('aria-label')).toBe('This week (ending Dec 13, 2026, live): Actions done 30%, plan 55%, Red');
      expect(el(f).querySelector('.hist__gap')!.getAttribute('aria-label')).toBe('Week ending Oct 25, 2026: not recorded');
      expect(text(f)).toContain('History starts Nov 1, 2026');
      expect(text(f)).toContain('Actions done, coloured by the week\'s RAG');
      expect(text(f)).not.toContain('Completion');
    });

    it('a bar shows its week\'s values', () => {
      const { f } = create('project.progress-history', w3().history);
      (el(f).querySelectorAll('.hist__bar-btn')[0] as HTMLButtonElement).click();
      f.detectChanges();
      expect(el(f).querySelector('.hist__picked')!.textContent).toContain('Week ending Nov 1, 2026: Actions done 10%, plan 15%, Green');
    });

    it('no week recorded yet: only the live week, and "History starts" this week', () => {
      const { f } = create('project.progress-history', w3().historyEmpty);
      expect(el(f).querySelectorAll('.hist__bar-btn').length).toBe(1);
      expect(text(f)).toContain('History starts Dec 13, 2026');
      expect(el(f).querySelector('.hist__bar-btn')!.getAttribute('aria-label')).toContain('no baseline');
    });

    it('"Show as table" lists every week', () => {
      const data = w3().history;
      const { f } = create('project.progress-history', data);
      (byText(f, 'button', 'Show as table') as HTMLButtonElement).click();
      f.detectChanges();
      const rows = el(f).querySelectorAll('tbody tr');
      expect(rows.length).toBe(data.weeks);
      expect(rows[0].textContent).toContain('Not recorded');
      expect(rows[7].textContent).toContain('this week, live');
      expect(rows[3].textContent).toContain('18%');
      expect(rows[3].textContent).toContain('Amber');
    });

    it('labels at most about six weeks under the bars, always the latest', () => {
      const c = TestBed.createComponent(ProjectProgressHistoryWidgetComponent).componentInstance;
      const shown = (n: number) => Array.from({ length: n }, (_, i) => i).filter(i => c.showTick(i, n)).length;
      expect(shown(8)).toBe(4);
      expect(shown(26)).toBeLessThanOrEqual(7);
      expect(c.showTick(25, 26)).toBeTrue();
    });
  });

  describe('project.decisions', () => {
    it('lists the pending decisions oldest first, old and overdue marked; Decide only where the server allows it', () => {
      const { f } = create('project.decisions', w3().decisions);
      const items = el(f).querySelectorAll('.pw-list > li');
      expect(items.length).toBe(2);
      expect(items[0].textContent).toContain('Choose the <vendor> & sign');
      expect(items[0].textContent).toContain('Overdue');
      expect(items[0].textContent).toContain('Older than 10 days');
      expect(items[0].textContent).toContain('Yours');
      expect(items[0].textContent).toContain('Needed by Dec 1, 2026');
      expect(items[0].textContent).toContain('Impact if late Go-live slips by a month');
      expect(items[0].querySelector('button')!.textContent).toContain('Decide');
      expect(items[1].querySelector('button')).toBeNull();
      expect(items[0].querySelector('a')!.getAttribute('href')).toBe(`/projects/${ERP}?view=decisions`);

      granted = () => false;
      expect(create('project.decisions', w3().decisions).f.nativeElement.querySelector('.pw-list button')).toBeNull();
    });

    it('Decide loads the decision and opens the shared Decide dialog with it — created only then', async () => {
      TestBed.overrideProvider(ToastService, { useValue: jasmine.createSpyObj('ToastService', ['success', 'error']) });
      const open = spyOn(DecideDialogComponent.prototype, 'open');
      const http = TestBed.inject(HttpTestingController);
      const data = w3().decisions;
      const { f } = create('project.decisions', data);
      expect(f.debugElement.query(By.directive(DecideDialogComponent))).withContext('no dialog before Decide').toBeNull();
      (el(f).querySelector('.pw-list button') as HTMLButtonElement).click();
      const decision = F3.raised as unknown as ProjectDecision;
      http.expectOne(r => r.method === 'GET' && r.url.endsWith(`/projects/${ERP}/decisions/${data.decisions[0].id}`))
        .flush({ success: true, data: decision });
      f.detectChanges();
      await f.whenStable();
      expect(f.debugElement.query(By.directive(DecideDialogComponent))).not.toBeNull();
      expect(open).toHaveBeenCalledTimes(1);
      expect(open.calls.argsFor(0)[0]).toEqual(decision);
      http.verify();
    });

    it('a decision that cannot be opened says why here', () => {
      const http = TestBed.inject(HttpTestingController);
      const { f } = create('project.decisions', w3().decisions);
      (el(f).querySelector('.pw-list button') as HTMLButtonElement).click();
      http.expectOne(r => r.method === 'GET').flush({ success: false, message: 'DEC-001 was decided meanwhile.' }, { status: 409, statusText: 'Conflict' });
      f.detectChanges();
      expect(el(f).querySelector('[role="alert"]')!.textContent).toContain('decided meanwhile');
    });

    it('without a project: the office\'s decisions with their project', () => {
      const { f } = create('project.decisions', w3().decisionsAcross);
      expect(el(f).querySelectorAll('.pw-list > li').length).toBe(3);
      expect(text(f)).toContain('Every project of Office of the President · 3 pending');
      expect(text(f)).toContain('PRJ-2026-072 Campus Wi-Fi refresh');
      expect(text(f)).not.toContain('Choose a project.');
    });

    it('shows topN rows; "View all" lists every one, each opening its project\'s Decisions view', () => {
      const { f, drills } = create('project.decisions', w3().decisionsAcross, { topN: 1 });
      expect(el(f).querySelectorAll('.pw-list > li').length).toBe(1);
      (byText(f, 'button', 'View all 3') as HTMLButtonElement).click();
      const rows = (drills[0] as RowDrill).rows;
      expect(rows.length).toBe(3);
      expect(rows.every(r => r.linkQuery?.['view'] === 'decisions')).toBeTrue();
      expect(rows[0].badge).toBe('Overdue');
    });

    it('none pending says so', () => {
      expect(text(create('project.decisions', w3().decisionsNone).f)).toContain('No decision is pending.');
    });
  });

  describe('project.risks-issues', () => {
    it('lists the top risks and issues in the server\'s order with kind, rating, owner and mitigation (text only)', () => {
      const data = w3().risks;
      const { f } = create('project.risks-issues', data);
      const items = el(f).querySelectorAll('.pw-list > li');
      expect(items.length).toBe(3);
      expect(items[0].querySelector('app-risk-kind-badge')!.textContent).toContain('Issue');
      expect(items[0].textContent).toContain('Critical · 20');
      expect(items[0].textContent).toContain('Owner Khalid Hassan');
      expect(items[0].textContent).toContain('Fail over to the <DR> site');
      expect(el(f).querySelector('dr')).toBeNull();
      expect(items[1].textContent).toContain('No owner');
      expect(items[1].textContent).toContain('Overdue');
      expect(items[1].textContent).toContain('None recorded');
      expect(items[0].querySelector('a')!.getAttribute('href')).toBe(`/projects/${ERP}/risks/${data.rows[0].id}`);
      expect(text(f)).toContain('2 risks, 1 issue active');
    });

    it('topN rows before "View all", which lists every row leading to its risk', () => {
      const { f, drills } = create('project.risks-issues', w3().risks, { topN: 1 });
      expect(el(f).querySelectorAll('.pw-list > li').length).toBe(1);
      (byText(f, 'button', 'View all 3') as HTMLButtonElement).click();
      const rows = (drills[0] as RowDrill).rows;
      expect(rows.length).toBe(3);
      expect(rows[0].title).toBe('Issue: Data centre outage');
      expect(rows[2].link).toEqual(['/projects', ERP, 'risks', 'a3000000-0000-4000-8000-0000000000a3']);
    });

    it('names the kinds chosen', () => {
      const data = w3().risksNone;
      data.kinds = ['Issue'];
      const { f } = create('project.risks-issues', data);
      expect(text(f)).toContain('Top issues');
      expect(text(f)).toContain('No active issues.');
    });
  });

  describe('project.latest-status', () => {
    it('shows Done, Next and Blockers of the last submitted update as text, cut after the lines chosen', () => {
      const { f } = create('project.latest-status', w3().latest);
      expect(text(f)).toContain('Finished the <b>finance</b> data load.');
      expect(el(f).querySelector('.ls__texts b')).withContext('text, never markup').toBeNull();
      const parts = [...el(f).querySelectorAll('.ls__part h3')].map(h => h.textContent!.trim());
      expect(parts).toEqual(['Done', 'Next', 'Blockers']);
      const done = el(f).querySelector('.ls__text') as HTMLElement;
      expect(done.classList).toContain('ls__text--cut');
      expect(done.style.getPropertyValue('--ls-lines')).toBe('4');
      expect(text(f)).toContain('Headline Vendor slipped two weeks');
      expect(text(f)).toContain('Ask of the sponsor Approve the <extra> budget');
      expect(text(f)).toContain('Last requested Nov 30, 2026 by Omar Saeed.');
      expect(text(f)).toContain('Report of Dec 2, 2026 by Mariam Al Ali, submitted Dec 2, 2026');
    });

    it('"Show more" shows every line, and says whether it is open', () => {
      const { f } = create('project.latest-status', w3().latest);
      const more = byText(f, 'button', 'Show more') as HTMLButtonElement;
      expect(more.getAttribute('aria-expanded')).toBe('false');
      more.click();
      f.detectChanges();
      expect(el(f).querySelector('.ls__text--cut')).toBeNull();
      expect(more.getAttribute('aria-expanded')).toBe('true');
      expect(more.textContent).toContain('Show less');
    });

    it('offers "Show more" only when a text is longer than the lines chosen', () => {
      const roomy = w3().latest;
      roomy.lines = 8;   // the server applies the setting: six short lines of Done fit
      expect(byText(create('project.latest-status', roomy).f, 'button', 'Show more')).toBeUndefined();
      expect(textLines('a\nb\n' + 'x'.repeat(130))).toBe(5);
    });

    it('without a submitted update: says so, the stale notice, never requested', () => {
      const t = text(create('project.latest-status', w3().latestNone).f);
      expect(t).toContain('No status update has been submitted yet.');
      expect(t).toContain('Stale: 23 days without a status update.');
      expect(t).toContain('No update requested yet.');
    });

    it('leads to the project\'s Status updates view', () => {
      const { f } = create('project.latest-status', w3().latest);
      expect(el(f).querySelector('a.btn')!.getAttribute('href')).toBe(`/projects/${ERP}?view=updates`);
    });
  });
});
