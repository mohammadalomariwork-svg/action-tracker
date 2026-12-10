import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import { BehaviorSubject, of } from 'rxjs';

import { environment } from '../../../../../environments/environment';
import { errorInterceptor } from '../../../../core/interceptors/error.interceptor';
import { AuthService } from '../../../../core/services/auth.service';
import { ToastService } from '../../../../core/services/toast.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { cm2 } from '../../../../shared/testing/cm2-fixtures';
import { CommitteeConvertDrawerComponent } from './committee-convert-drawer.component';
import { CommitteeInboxSectionComponent } from './committee-inbox-section.component';

describe('CommitteeInboxSectionComponent (WO-2026-15 CM-2) — From committees on My Actions', () => {
  const BASE = `${environment.apiBaseUrl}/committee-inbox`;
  let f: ComponentFixture<CommitteeInboxSectionComponent>;
  let host: HTMLElement;
  let http: HttpTestingController;
  let toast: jasmine.SpyObj<ToastService>;
  let granted: boolean;

  beforeEach(() => {
    granted = true;
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'warning', 'info']);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: ToastService, useValue: toast },
        { provide: AuthService, useValue: { currentUser$: of(cm2().me) } },
        { provide: PermissionStateService, useValue: {
          permissions$: new BehaviorSubject<unknown[]>([]),
          hasPermission: (area: string, action: string) => granted && area === 'ActionItems' && action === 'Create',
        } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    f?.destroy();
    http.verify();
    document.querySelectorAll('.modal-backdrop').forEach(e => e.remove());
    document.body.classList.remove('modal-open');
    document.body.removeAttribute('style');
  });

  function render(): void {
    f = TestBed.createComponent(CommitteeInboxSectionComponent);
    f.detectChanges();
    host = f.nativeElement;
  }
  const settle = async () => { f.detectChanges(); await f.whenStable(); f.detectChanges(); };
  const q = <T extends Element = HTMLElement>(sel: string) => host.querySelector(sel) as T | null;
  const text = (el: Element | null) => el?.textContent?.replace(/\s+/g, ' ').trim() ?? null;
  const rows = () => [...host.querySelectorAll<HTMLElement>('.cmi-row')];
  const titles = () => rows().map(r => text(r.querySelector('.cmi-row__title')));
  const answerCount = (body: object) => http.expectOne(`${BASE}/count`).flush(body);
  const answerList = (body: object, page = '1') => {
    const req = http.expectOne(r => r.url === BASE && r.params.get('page') === page);
    req.flush(body);
    return req;
  };
  async function withThree(): Promise<void> {
    render();
    answerCount(cm2().countThree);
    answerList(cm2().pageThree);
    await settle();
  }

  // ── Nothing to show ────────────────────────────────────────────────────────────────────────────────────────────────

  it('nothing in the inbox: exactly one request (the count) and nothing drawn — the host takes no room', () => {
    render();
    answerCount(cm2().countZero);
    f.detectChanges();
    http.verify();   // no list, no target, nothing else
    expect(host.children.length).toBe(0);
    expect(getComputedStyle(host).display).toBe('contents');
  });

  it('without ActionItems.Create: no request at all (the route would answer 403)', () => {
    granted = false;
    render();
    http.expectNone(r => r.url.startsWith(BASE));
    expect(host.children.length).toBe(0);
  });

  it('the inbox cannot be read: nothing drawn and no list asked for', () => {
    render();
    answerCount(cm2().countUnavailable);
    f.detectChanges();
    expect(host.children.length).toBe(0);
  });

  it('a failed count draws nothing and is not toasted (the page has loaded)', async () => {
    render();
    http.expectOne(`${BASE}/count`).flush(cm2().unavailable, { status: 503, statusText: 'Unavailable' });
    await new Promise(r => setTimeout(r));
    f.detectChanges();
    expect(host.children.length).toBe(0);
    expect(toast.error).not.toHaveBeenCalled();
  });

  // ── The list ───────────────────────────────────────────────────────────────────────────────────────────────────────

  it('up to five: shown in full, newest first, with committee, meeting, dates and their words', async () => {
    await withThree();
    expect(text(q('#cmi-heading'))).toBe('From committees (3)');
    expect(titles()).toEqual([
      'Review the data-centre move plan <b>by phase</b>',
      'مراجعة خطة القبول للفصل القادم',
      cm2().pageThree.data.items[2].suggestedTitle,
    ]);
    const [english, arabic, long] = rows();
    expect(text(english.querySelector('.cmi-row__from'))).toBe('IT Steering Committee (ITC) · Meeting 12, Dec 8, 2026 · Action 3');
    const facts = (row: HTMLElement) => [...row.querySelectorAll('.cmi-row__facts > div')]
      .map(d => `${text(d.querySelector('dt'))}: ${text(d.querySelector('dd'))}`);
    expect(facts(english)).toEqual(['Received: Dec 9, 2026', 'Due: Dec 17, 2026', 'Owner: Omar Inbox', 'Priority: High', 'Their status: Open']);
    expect(facts(arabic)).toEqual(['Received: Dec 7, 2026', 'Due: No due date', 'Owner: عمر', 'Priority: عاجل', 'Their status: مفتوح']);
    expect(facts(long)).toEqual(['Received: Dec 1, 2026', 'Due: Dec 12, 2026', 'Priority: medium']);
    expect(text(arabic.querySelector('.cmi-row__from'))).toContain('Jan 5, 2027');
    expect(text(long.querySelector('.cmi-row__from'))).toBe('Finance Committee (FC) · Nov 30, 2026');
    expect(q('#cmi-banner')).toBeNull();
    expect(text(q('.cmi__note'))).toContain('They are not counted in the cards above.');
  });

  it('shows their texts as text, never as HTML, each with dir="auto"', async () => {
    await withThree();
    const english = rows()[0];
    expect(english.querySelector('b, script')).toBeNull();
    const toggle = english.querySelector<HTMLButtonElement>('.cmi-row__toggle')!;
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    toggle.click();
    f.detectChanges();
    const region = english.querySelector<HTMLElement>('.cmi-row__text')!;
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(toggle.getAttribute('aria-controls')).toBe(region.id);
    expect(region.textContent).toBe(cm2().pageThree.data.items[0].text);
    expect(region.querySelector('*')).toBeNull();
    expect(region.getAttribute('dir')).toBe('auto');
    for (const sel of ['.cmi-row__title', '.cmi-row__from > span[dir]']) {
      expect(english.querySelector(sel)!.getAttribute('dir')).withContext(sel).toBe('auto');
    }
    const arabicFacts = [...rows()[1].querySelectorAll('dd[dir="auto"]')].map(d => d.textContent!.trim());
    expect(arabicFacts).toEqual(['عمر', 'عاجل', 'مفتوح']);
    toggle.click();
    f.detectChanges();
    expect(english.querySelector('.cmi-row__text')).toBeNull();
  });

  it('more than five: a one-line banner until opened, then the list; Hide folds it again', async () => {
    render();
    answerCount(cm2().countSeven);
    f.detectChanges();
    http.verify();   // no list until opened
    expect(text(q('#cmi-banner > span'))).toBe('7 committee actions sent to you are waiting for an action item.');
    expect(text(q('#cmi-show'))).toBe('Show them');
    expect(rows().length).toBe(0);
    const show = q<HTMLButtonElement>('#cmi-show')!;
    expect(show.getAttribute('aria-expanded')).toBe('false');
    show.click();
    answerList(cm2().pageSeven);
    await settle();
    expect(rows().length).toBe(7);
    expect(document.activeElement).toBe(q('#cmi-heading'));
    q<HTMLButtonElement>('#cmi-hide')!.click();
    await settle();
    expect(rows().length).toBe(0);
    expect(document.activeElement).toBe(q('#cmi-show'));
    q<HTMLButtonElement>('#cmi-show')!.click();   // opened again: the rows it has, no second request
    await settle();
    expect(rows().length).toBe(7);
  });

  it('pages: "Show more" reads the next page and adds it', async () => {
    render();
    answerCount(cm2().countMany);
    f.detectChanges();
    q<HTMLButtonElement>('#cmi-show')!.click();
    answerList(cm2().pageMany1);
    await settle();
    expect(rows().length).toBe(20);
    expect(text(q('#cmi-more'))).toBe('Show more (20 of 23 shown)');
    q<HTMLButtonElement>('#cmi-more')!.click();
    answerList(cm2().pageMany2, '2');
    await settle();
    expect(rows().length).toBe(23);
    expect(q('#cmi-more')).toBeNull();
  });

  it('a failed list says so in place, with Try again — no toast', async () => {
    render();
    answerCount(cm2().countThree);
    http.expectOne(r => r.url === BASE).flush(null, { status: 500, statusText: 'Error' });
    await new Promise(r => setTimeout(r));
    await settle();
    expect(text(q('#cmi-list-failed'))).toBe('The committee actions could not be loaded.');
    expect(toast.error).not.toHaveBeenCalled();
    q<HTMLButtonElement>('#cmi-retry')!.click();
    answerList(cm2().pageThree);
    await settle();
    expect(rows().length).toBe(3);
  });

  // ── Dismiss ────────────────────────────────────────────────────────────────────────────────────────────────────────

  const dialog = () => document.querySelector<HTMLElement>('.modal .dialog-card')!;
  const reasonBox = () => document.getElementById('cmi-dismiss-reason') as HTMLInputElement;
  const confirmButton = () => dialog().querySelector<HTMLButtonElement>('.dialog-footer .btn-primary-custom')!;
  const cancelButton = () => dialog().querySelector<HTMLButtonElement>('.dialog-footer .btn-cancel')!;
  /**
   * Bootstrap's modal opens in two fades (backdrop, then dialog) and ignores hide() until both have ended, then focuses
   * itself; a person answers after that. ~900 ms (as the ST-2 checks found).
   */
  const opened = () => new Promise(r => setTimeout(r, 900));

  it('Dismiss asks for an optional reason in the shared dialog and sends it; the row leaves with a line', async () => {
    await withThree();
    host.querySelector<HTMLButtonElement>('#cmi-dismiss-102')!.click();
    f.detectChanges();
    await opened();
    expect(text(dialog().querySelector('.dialog-title'))).toBe('Dismiss committee action');
    expect(text(dialog().querySelector('.dialog-message'))).toBe(
      'It leaves your inbox without an action item. The committees system is told it was dismissed, with your reason.');
    // Which action: their text under the sentence, as text, with dir="auto" — never inside the dialog's own sentence.
    const what = dialog().querySelector<HTMLElement>('.dialog-body #cmi-dismiss-what')!;
    expect(what.textContent!.trim()).toBe('مراجعة خطة القبول للفصل القادم');
    expect(what.getAttribute('dir')).toBe('auto');
    // The reason field is projected into the dialog's body, after the message.
    expect(dialog().querySelector('.dialog-body #cmi-dismiss-reason')).toBe(reasonBox());
    expect(reasonBox().maxLength).toBe(cm2().limits.reasonMax);
    reasonBox().value = '  Already done ';
    reasonBox().dispatchEvent(new Event('input'));
    confirmButton().click();
    const req = http.expectOne(`${BASE}/102/dismiss`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({ reason: 'Already done' });
    req.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    expect(rows().map(r => r.querySelector('.cmi-row__title')!.id)).toEqual(['cmi-title-101', 'cmi-title-103']);
    expect(text(q('#cmi-heading'))).toBe('From committees (2)');
    expect(text(q('#cmi-status'))).toBe('The committee action was dismissed.');
    expect(document.activeElement).toBe(q('#cmi-create-103'));
  });

  it('Dismiss with no reason sends none; a second Dismiss starts with an empty box', async () => {
    await withThree();
    host.querySelector<HTMLButtonElement>('#cmi-dismiss-101')!.click();
    f.detectChanges();
    await opened();
    reasonBox().value = 'typed, then kept';
    reasonBox().dispatchEvent(new Event('input'));
    cancelButton().click();
    await settle();
    http.expectNone(`${BASE}/101/dismiss`);
    expect(document.activeElement).toBe(q('#cmi-dismiss-101'));
    host.querySelector<HTMLButtonElement>('#cmi-dismiss-101')!.click();
    f.detectChanges();
    await opened();
    expect(reasonBox().value).toBe('');
    confirmButton().click();
    const req = http.expectOne(`${BASE}/101/dismiss`);
    expect(req.request.body).toEqual({});
    req.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    expect(rows().length).toBe(2);
  });

  for (const [status, key] of [[409, 'alreadyConverted'], [404, 'rowNotFound']] as const) {
    it(`a ${status} on Dismiss: the row is not open any more — it leaves, and the server's reason is said (no toast)`, async () => {
      await withThree();
      host.querySelector<HTMLButtonElement>('#cmi-dismiss-101')!.click();
      f.detectChanges();
      await opened();
      confirmButton().click();
      http.expectOne(`${BASE}/101/dismiss`).flush(cm2()[key], { status, statusText: 'Refused' });
      await new Promise(r => setTimeout(r));
      await settle();
      expect(rows().length).toBe(2);
      expect(text(q('#cmi-status'))).toBe(cm2()[key].message);
      expect(toast.error).not.toHaveBeenCalled();
    });
  }

  it('any other refusal of Dismiss keeps the row and shows the reason above the list', async () => {
    await withThree();
    host.querySelector<HTMLButtonElement>('#cmi-dismiss-101')!.click();
    f.detectChanges();
    await opened();
    confirmButton().click();
    http.expectOne(`${BASE}/101/dismiss`).flush(cm2().unavailable, { status: 503, statusText: 'Unavailable' });
    await new Promise(r => setTimeout(r));
    await settle();
    expect(rows().length).toBe(3);
    expect(text(q('#cmi-row-error'))).toBe(cm2().unavailable.message);
    expect(toast.error).not.toHaveBeenCalled();
    expect(document.activeElement).toBe(q('#cmi-dismiss-101'));
  });

  // ── Create action ──────────────────────────────────────────────────────────────────────────────────────────────────

  function openDrawer(inboxId: number): CommitteeConvertDrawerComponent {
    host.querySelector<HTMLButtonElement>(`#cmi-create-${inboxId}`)!.click();
    f.detectChanges();
    http.expectOne(`${BASE}/targets/workspaces`).flush(cm2().workspaceTargets);
    http.expectOne(r => r.url === `${BASE}/targets/projects`).flush(cm2().projectTargets);
    http.match(() => true).forEach(r => r.flush(null));   // the pool and calendar of a preselected place, if any
    f.detectChanges();
    return f.debugElement.query(By.directive(CommitteeConvertDrawerComponent)).componentInstance;
  }

  it('Create action opens the drawer for that row; Cancel closes it and focus returns to the button', async () => {
    await withThree();
    const drawer = openDrawer(102);
    expect(drawer.item().inboxId).toBe(102);
    drawer.closed.emit();
    await settle();
    expect(host.querySelector('app-committee-convert-drawer')).toBeNull();
    expect(document.activeElement).toBe(q('#cmi-create-102'));
  });

  it('a created item: the row leaves, the line links to the new item, and the page is told', async () => {
    await withThree();
    const told: unknown[] = [];
    f.componentInstance.converted.subscribe(r => told.push(r));
    const drawer = openDrawer(101);
    const result = cm2().converted.data;
    drawer.converted.emit(result);
    await settle();
    expect(host.querySelector('app-committee-convert-drawer')).toBeNull();
    expect(rows().length).toBe(2);
    expect(text(q('#cmi-heading'))).toBe('From committees (2)');
    expect(text(q('#cmi-status > span'))).toBe('ACT-120 was created from the committee action and assigned to you.');
    expect(text(q('#cmi-status-link'))).toBe('Open ACT-120');
    expect(q<HTMLAnchorElement>('#cmi-status-link')!.getAttribute('href')).toBe(`/actions/${result.actionItem.id}/view`);
    expect(told).toEqual([result]);
    expect(document.activeElement).toBe(q('#cmi-create-102'));
  });

  it('a row that is gone (converted or dismissed meanwhile): it leaves with the server\'s reason and total', async () => {
    await withThree();
    const drawer = openDrawer(103);
    // The inbox as the look-up found it: another row was handled meanwhile too — the server's total counts.
    drawer.gone.emit({ inboxId: 103, message: cm2().alreadyDismissed.message, totalCount: 1 });
    await settle();
    expect(rows().length).toBe(2);
    expect(text(q('#cmi-status'))).toBe(cm2().alreadyDismissed.message);
    expect(text(q('#cmi-heading'))).toBe('From committees (1)');
  });

  it('the last row handled: the section stays with its line, the heading takes focus', async () => {
    render();
    answerCount({ ...cm2().countThree, data: { count: 1, available: true } });
    const page = cm2().pageThree;
    page.data.items = page.data.items.slice(0, 1);
    page.data.totalCount = 1;
    answerList(page);
    await settle();
    host.querySelector<HTMLButtonElement>('#cmi-dismiss-101')!.click();
    f.detectChanges();
    await opened();
    confirmButton().click();
    http.expectOne(`${BASE}/101/dismiss`).flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    expect(rows().length).toBe(0);
    expect(text(q('#cmi-heading'))).toBe('From committees (0)');
    expect(text(q('#cmi-status'))).toBe('The committee action was dismissed.');
    expect(document.activeElement).toBe(q('#cmi-heading'));
  });
});
