import { TestBed } from '@angular/core/testing';

import { API_KPI_ACTUAL_GRID } from '../../../shared/testing/api-fixtures';
import { provideApi, texts } from '../../../shared/testing/api-responder';
import { KpiActualsGridComponent } from './kpi-actuals-grid.component';

function render(granted?: string[], grid: Record<string, unknown> = API_KPI_ACTUAL_GRID) {
  const api = provideApi({ '/grid': grid, '/history': [] }, { kpiId: 'K1', targetId: 'T1' }, granted);
  TestBed.configureTestingModule({ providers: api.providers });
  const f = TestBed.createComponent(KpiActualsGridComponent);
  f.detectChanges();
  f.detectChanges();
  const host = f.nativeElement as HTMLElement;
  const rows = () => [...host.querySelectorAll<HTMLTableRowElement>('tbody tr')];
  /** Per row (Q1 approved, Q2 pending, Q3 draft — period ended, Q4 nothing yet — period not ended): its controls. */
  const controls = () => rows().map(r => [
    ...[...r.querySelectorAll('button')].map(b => (b.getAttribute('title') === 'Delete draft' ? 'Delete' : b.textContent!.trim())),
    ...(r.querySelector('.kpi-submit-note') ? ['note'] : []),
    ...(r.querySelector('input') ? ['inputs'] : []),
  ].filter(c => !/^\d+$/.test(c) && c !== 'History'));
  return { api, f, host, rows, controls };
}

/**
 * The shared confirm dialog creates a Bootstrap Modal (a global script, not loaded in the tests)
 * and moves its modal to <body>. Stubbed per suite; `shown` counts show() calls.
 */
let shown = 0;
function stubBootstrapModal(): void {
  const w = window as unknown as { bootstrap?: unknown };
  let saved: unknown;
  beforeEach(() => {
    saved = w.bootstrap;
    shown = 0;
    w.bootstrap = { Modal: class { show() { shown++; } hide() {} dispose() {} } };
  });
  afterEach(() => { w.bootstrap = saved; });
}

/** A button of the confirm dialog (its modal sits in <body>). */
function dialogButton(label: string): HTMLButtonElement {
  return [...document.body.querySelectorAll<HTMLButtonElement>('.dialog-card button')]
    .find(b => b.textContent!.trim() === label)!;
}

describe('KpiActualsGridComponent — reads the enums the API sends', () => {
  stubBootstrapModal();

  it('shows each status by name, keeps a draft editable and an approved one with its achievement; History sends the period type as a number', () => {
    const { api, f, host, rows } = render();
    expect(rows().map(r => r.cells[5].textContent!.trim())).toEqual(['Approved', 'Pending Approval', 'Draft', '—']);
    expect(rows().map(r => r.querySelector('.badge')?.className)).toEqual(
      ['badge bg-success text-white', 'badge bg-warning text-dark', 'badge bg-secondary text-white', undefined]);
    expect(rows().map(r => !!r.querySelector('input[type="number"]'))).withContext('editable').toEqual([false, false, true, true]);
    expect(texts(host, 'tbody tr td:nth-child(7)')).toEqual(['98.48%', '—', '—', '—']);

    f.componentInstance.openHistory(f.componentInstance.rows()[0]);
    const history = api.requests.find(r => r.url.endsWith('/history'))!;
    expect(history.params.get('periodType')).toBe('0');
    f.destroy();
  });
});

describe('KpiActualsGridComponent — Save, Submit and Delete appear when the server would accept them', () => {
  stubBootstrapModal();

  // POST /kpis/actuals and POST …/workflow/submit need KpiActuals.Create; PUT and DELETE /kpis/actuals/{id} need KpiActuals.Edit.
  it('Create and Edit: a draft can be saved, submitted and deleted; an empty period can be saved; nothing on approved or pending', () => {
    const { f, controls } = render(['KpiActuals.View', 'KpiActuals.Create', 'KpiActuals.Edit']);
    expect(controls()).toEqual([[], [], ['Save Draft', 'Submit', 'Delete', 'inputs'], ['Save Draft', 'inputs']]);
    f.destroy();
  });

  it('View only: no control and no field', () => {
    const { f, controls, rows } = render(['KpiActuals.View']);
    expect(controls()).toEqual([[], [], [], []]);
    expect(rows()[2].cells[2].textContent!.trim()).toBe('97.5');
    expect(rows().every(r => !!r.querySelector('.btn-link'))).withContext('History stays').toBeTrue();
    f.destroy();
  });

  it('Edit only: the draft can be saved and deleted, not submitted; no new draft', () => {
    const { f, controls } = render(['KpiActuals.View', 'KpiActuals.Edit']);
    expect(controls()).toEqual([[], [], ['Save Draft', 'Delete', 'inputs'], []]);
    f.destroy();
  });

  it('Create only: the draft can be submitted (not changed or deleted); a new draft can be saved', () => {
    const { f, controls } = render(['KpiActuals.View', 'KpiActuals.Create']);
    expect(controls()).toEqual([[], [], ['Submit'], ['Save Draft', 'inputs']]);
    f.destroy();
  });

  it('a draft whose period has not ended shows when it can be submitted instead of Submit', () => {
    const grid = structuredClone(API_KPI_ACTUAL_GRID) as { rows: { periodHasEnded: boolean; periodEndUtc: string }[] };
    grid.rows[2].periodHasEnded = false;
    const { f, controls, rows } = render(undefined, grid);
    expect(controls()[2]).toEqual(['Save Draft', 'Delete', 'note', 'inputs']);
    expect(rows()[2].querySelector('.kpi-submit-note')!.textContent!.trim())
      .toBe('Submit after ' + new Date(grid.rows[2].periodEndUtc).toLocaleDateString());
    f.destroy();
  });

  it('each button sends the request its route takes', () => {
    const { api, f, rows } = render(['KpiActuals.View', 'KpiActuals.Create', 'KpiActuals.Edit']);
    const click = (row: number, label: string) => [...rows()[row].querySelectorAll('button')]
      .find(b => b.textContent!.trim() === label || b.getAttribute('title') === label)!.click();
    const sent = () => api.requests.filter(r => r.method !== 'GET').map(r => `${r.method} ${r.url.replace(/^.*\/api/, '')}`);

    const q4 = f.componentInstance.rows()[3];
    q4.draftActual = '12.5';
    click(3, 'Save Draft');
    click(2, 'Save Draft');
    click(2, 'Submit');
    click(2, 'Delete draft');
    f.detectChanges();
    dialogButton('Delete').click();
    expect(sent()).toEqual([
      'POST /kpis/actuals',
      'PUT /kpis/actuals/ffffffff-1111-4222-8333-444444444443',
      'POST /kpis/actuals/workflow/submit',
      'DELETE /kpis/actuals/ffffffff-1111-4222-8333-444444444443',
    ]);
    expect(api.requests.find(r => r.method === 'POST')!.body).toEqual(jasmine.objectContaining({ periodIndex: 4, year: 2026, actualValue: 12.5 }));
    f.destroy();
  });
});

describe('KpiActualsGridComponent — Delete asks in the shared confirm dialog', () => {
  stubBootstrapModal();

  it('opens the dialog instead of the browser\'s confirm; Cancel sends nothing, Delete sends the DELETE', async () => {
    const { api, f, rows } = render(['KpiActuals.View', 'KpiActuals.Create', 'KpiActuals.Edit']);
    const browserConfirm = spyOn(window, 'confirm').and.returnValue(true);
    const deletes = () => api.requests.filter(r => r.method === 'DELETE').map(r => r.url.replace(/^.*\/api/, ''));
    const deleteButton = () => rows()[2].querySelector<HTMLButtonElement>('button[title="Delete draft"]')!;

    deleteButton().click();
    f.detectChanges();
    expect(browserConfirm).not.toHaveBeenCalled();
    expect(shown).withContext('dialog opened').toBe(1);
    expect(document.body.querySelector('.dialog-title')!.textContent!.trim()).toBe('Delete draft');
    expect(document.body.querySelector('.dialog-message')!.textContent!.trim()).toBe('Delete the Q3 2026 draft? This cannot be undone.');
    expect(deletes()).withContext('nothing sent before the answer').toEqual([]);

    dialogButton('Cancel').click();
    f.detectChanges();
    await f.whenStable();
    expect(deletes()).withContext('Cancel').toEqual([]);
    expect(document.activeElement).withContext('focus back on Delete').toBe(deleteButton());

    deleteButton().click();
    f.detectChanges();
    dialogButton('Delete').click();
    f.detectChanges();
    await f.whenStable();
    expect(shown).toBe(2);
    expect(deletes()).toEqual(['/kpis/actuals/ffffffff-1111-4222-8333-444444444443']);
    expect(browserConfirm).not.toHaveBeenCalled();
    expect(document.activeElement?.id).withContext('focus on the period\'s History after the reload').toBe('kpi-history-3');
    f.destroy();
  });
});
