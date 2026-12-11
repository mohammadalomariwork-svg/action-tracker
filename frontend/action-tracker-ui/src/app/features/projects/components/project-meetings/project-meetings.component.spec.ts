import { Component, input, output } from '@angular/core';
import { ComponentFixture, TestBed, discardPeriodicTasks, fakeAsync, flush, tick } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { BehaviorSubject, Observable, Subject, of, throwError } from 'rxjs';

import { ProjectMeetingsComponent } from './project-meetings.component';
import { ProjectMeetingService } from '../../../../services/project-meeting.service';
import { PermissionStateService } from '../../../permissions/services/permission-state.service';
import { ToastService } from '../../../../core/services/toast.service';
import { DocumentService } from '../../../../core/services/document.service';
import { ConfirmDialogComponent } from '../../../../shared/components/confirm-dialog/confirm-dialog.component';
import { isShownHere } from '../../../../core/http/server-reason';
import { ProjectMeetingList } from '../../../../models/project-meeting.model';
import { MEETING_POLL_MS, MEETING_UPLOAD_CONFIDENTIAL, MEETING_UPLOAD_DESTINATION } from '../../../../shared/utils/project-meeting-rules.util';
// Generated from the DTOs with the API's JSON options (scratch apishape-mm4) — not written by hand.
import { Mm4Fixtures, mm4 } from '../../../../shared/testing/mm4-fixtures';

/** Stand-in for the Bootstrap modal (its own spec covers it; HK-2 left it as it is). */
@Component({ selector: 'app-confirm-dialog', standalone: true, template: '' })
class StubConfirmDialogComponent {
  readonly title = input('');
  readonly message = input('');
  readonly confirmLabel = input('');
  readonly cancelLabel = input('');
  readonly danger = input(false);
  readonly confirmed = output<boolean>();
  opened = 0;
  open(): void { this.opened++; }
}

/** Stand-in for the browser's IntersectionObserver: the spec says when the section is in the window. */
class FakeIntersectionObserver {
  static last: FakeIntersectionObserver | null = null;
  observed: Element[] = [];
  disconnected = false;
  constructor(private readonly callback: IntersectionObserverCallback) { FakeIntersectionObserver.last = this; }
  observe(el: Element): void { this.observed.push(el); }
  unobserve(): void { /* not used */ }
  disconnect(): void { this.disconnected = true; }
  takeRecords(): IntersectionObserverEntry[] { return []; }
  show(inView: boolean): void {
    this.callback([{ isIntersecting: inView } as IntersectionObserverEntry], this as unknown as IntersectionObserver);
  }
}

// WO-2026-14 MM-4: the project page's Meetings view — the list in the server's order, Import (feature on +
// canImport + Projects.Edit), the dialog's file checks and Q3 sentence, the server's refusals in the dialog,
// the duplicate answer through the shared confirm dialog, Retry / Remove / the minutes file, text from the
// minutes as text only, and the refresh of processing rows that stops when the view leaves the screen.
describe('ProjectMeetingsComponent (WO-2026-14 MM-4)', () => {
  let fixture: ComponentFixture<ProjectMeetingsComponent>;
  let svc: jasmine.SpyObj<ProjectMeetingService>;
  let toast: jasmine.SpyObj<ToastService>;
  let docSvc: jasmine.SpyObj<DocumentService>;
  let granted: Set<string>;
  let counts: number[];
  let el: HTMLElement;
  let F: Mm4Fixtures;
  let realObserver: typeof IntersectionObserver;

  function setup(list: ProjectMeetingList | null, perms = ['Projects.View', 'Projects.Edit'],
                 importEnabled: boolean | null = true): void {
    granted = new Set(perms);
    if (list) svc.list.and.returnValue(of({ success: true, data: list } as any));
    TestBed.configureTestingModule({
      imports: [ProjectMeetingsComponent],
      providers: [
        provideRouter([]),   // MM-5: a read meeting links to its review page
        { provide: ProjectMeetingService, useValue: svc },
        { provide: DocumentService, useValue: docSvc },
        { provide: ToastService, useValue: toast },
        {
          provide: PermissionStateService,
          useValue: {
            permissions$: new BehaviorSubject<unknown[]>([]),
            hasPermission: (area: string, action: string) => granted.has(`${area}.${action}`),
          },
        },
      ],
    }).overrideComponent(ProjectMeetingsComponent, {
      remove: { imports: [ConfirmDialogComponent] },
      add: { imports: [StubConfirmDialogComponent] },
    });
    fixture = TestBed.createComponent(ProjectMeetingsComponent);
    counts = [];
    fixture.componentInstance.countChange.subscribe(n => counts.push(n));
    fixture.componentRef.setInput('projectId', F.ids.project);
    fixture.componentRef.setInput('importEnabled', importEnabled);
    fixture.detectChanges();
    fixture.detectChanges();
    el = fixture.nativeElement as HTMLElement;
  }

  const text = (node: Element | null | undefined) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const cards = () => Array.from(el.querySelectorAll<HTMLElement>('.mtg-list > .mtg-card'));
  const card = (id: string) => el.querySelector<HTMLElement>(`#mtg-${id}`);
  const byId = <T extends HTMLElement>(id: string) => document.getElementById(id) as T | null;
  const buttonsOf = (c: Element) => Array.from(c.querySelectorAll('.mtg-card__actions button')).map(b => b.id.replace(/-[0-9a-f-]{36}$/, ''));
  const dialog = (title: string) => fixture.debugElement
    .queryAll(d => d.componentInstance instanceof StubConfirmDialogComponent)
    .map(d => d.componentInstance as StubConfirmDialogComponent).find(d => d.title() === title)!;

  function pickFile(file: File | null): void {
    const input = byId<HTMLInputElement>('mtg-f-file')!;
    Object.defineProperty(input, 'files', { configurable: true, value: file ? [file] : [] });
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  function typeTitle(value: string): void {
    const input = byId<HTMLInputElement>('mtg-f-title')!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  function openDialog(): void {
    byId<HTMLButtonElement>('mtg-import-btn')!.click();
    fixture.detectChanges();
  }

  function submit(): void {
    byId<HTMLButtonElement>('mtg-import-submit')!.click();
    fixture.detectChanges();
  }

  const pdf = (bytes = 2048, name = 'minutes-15.pdf', type = 'application/pdf') =>
    new File([new Uint8Array(bytes)], name, { type });

  async function settle(): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  function refusal(status: number, body: unknown): HttpErrorResponse {
    return new HttpErrorResponse({ status, error: body });
  }

  beforeEach(() => {
    F = mm4();
    svc = jasmine.createSpyObj<ProjectMeetingService>('ProjectMeetingService',
      ['featureStatus', 'list', 'get', 'upload', 'retry', 'delete']);
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error']);
    docSvc = jasmine.createSpyObj<DocumentService>('DocumentService', ['download']);
    realObserver = window.IntersectionObserver;
    FakeIntersectionObserver.last = null;
    (window as any).IntersectionObserver = FakeIntersectionObserver;
  });

  afterEach(() => {
    (window as any).IntersectionObserver = realObserver;
    document.querySelectorAll('.mtg-drawer, .mtg-backdrop').forEach(n => n.remove());
  });

  // ── Who sees what ─────────────────────────────────────────────────────
  it('draws nothing and asks for nothing without Projects.View', () => {
    setup(F.listManager.data!, ['Projects.Edit']);
    expect(el.querySelector('.mtg')).toBeNull();
    expect(svc.list).not.toHaveBeenCalled();
  });

  it('links each meeting whose minutes were read to its review page: "Review" for whoever may work on it, else "Open" (MM-5)', () => {
    setup(F.listManager.data!);
    const link = (id: string) => el.querySelector<HTMLAnchorElement>(`#mtg-open-${id}`);
    expect(text(link(F.ids.ready))).toContain('Review');
    expect(link(F.ids.ready)!.getAttribute('href')).toBe(`/projects/${F.ids.project}/meetings/${F.ids.ready}`);
    expect(text(link(F.ids.completed))).toContain('Open');
    expect(link(F.ids.processing)).toBeNull();
    expect(link(F.ids.failedMine)).toBeNull();
    expect(link(F.ids.ready)!.querySelector('.visually-hidden')!.textContent).toContain(
      F.listManager.data!.items.find(m => m.id === F.ids.ready)!.title);
  });

  it('a reader gets "Open" on a meeting waiting for review (MM-5)', () => {
    setup(F.listViewer.data!, ['Projects.View']);
    expect(text(el.querySelector(`#mtg-open-${F.ids.ready}`))).toContain('Open');
  });

  it('lists the meetings in the server order with their status, counts and uploader', () => {
    setup(F.listManager.data!);
    expect(svc.list).toHaveBeenCalledOnceWith(F.ids.project);
    const ids = F.listManager.data!.items.map(m => m.id);
    expect(cards().map(c => c.id)).toEqual(ids.map(id => 'mtg-' + id));
    expect(cards().map(c => text(c.querySelector('.mtg-card__header [class*="mtg-badge"]'))))
      .toEqual(['Processing', 'Failed', 'Ready for review', 'Ready for review', 'Completed', 'Failed']);
    expect(text(card(F.ids.processing)!.querySelector('.mtg-progress__text'))).toBe('Reading the minutes — page 2 of 5');
    expect(card(F.ids.processing)!.querySelector('[role="progressbar"]')!.getAttribute('aria-valuenow')).toBe('40');
    expect(text(card(F.ids.failedMine)!.querySelector('.mtg-failure'))).toBe('This document was not recognised as meeting minutes.');
    expect(text(card(F.ids.ready)!.querySelector('.mtg-counts'))).toBe('6 proposed · 0 created');
    expect(text(card(F.ids.completed)!.querySelector('.mtg-counts'))).toBe('0 proposed · 4 created · 1 skipped');
    // A date-only value, never shifted a day.
    expect(text(card(F.ids.ready)!.querySelector('.mtg-date'))).toBe('8 Dec 2026');
    expect(text(card(F.ids.processing)!.querySelector('.mtg-date'))).toBe('No meeting date');
    expect(text(card(F.ids.ready)!.querySelector('.mtg-meta'))).toContain('Imported by Sara Second');
    expect(counts).toEqual([6]);
  });

  it('binds text from the minutes as text only, with dir="auto"', () => {
    setup(F.listManager.data!);
    const ready = card(F.ids.ready)!;
    const title = ready.querySelector('.mtg-title')!;
    expect(title.textContent).toBe('<b>Board</b> & <script>alert(1)</script> minutes');
    expect(ready.querySelector('b, script')).toBeNull();
    expect(title.getAttribute('dir')).toBe('auto');
    const arabic = card(F.ids.arabic)!;
    expect(arabic.querySelector('.mtg-title')!.getAttribute('dir')).toBe('auto');
    expect(arabic.querySelector('.mtg-number [dir="auto"]')!.textContent).toBe('١٢');
    expect(arabic.querySelector('.mtg-meta [dir="auto"]')!.textContent).toBe('سارة');
    expect(arabic.querySelector('.mtg-file-name')!.getAttribute('dir')).toBe('auto');
    expect(arabic.querySelector('.mtg-file-name')!.textContent).toBe('محضر-١٢.pdf');
  });

  it('offers Import only with the feature on, canImport and Projects.Edit', () => {
    setup(F.listManager.data!);
    expect(byId('mtg-import-btn')).not.toBeNull();
    fixture.componentRef.setInput('importEnabled', false);
    fixture.detectChanges();
    expect(byId('mtg-import-btn')).toBeNull();
    expect(text(el.querySelector('.mtg-note'))).toBe('Importing minutes is switched off at the moment.');
    fixture.componentRef.setInput('importEnabled', null);
    fixture.detectChanges();
    expect(byId('mtg-import-btn')).toBeNull();
  });

  it('offers no Import without Projects.Edit, and none to someone who only sees the project', () => {
    setup(F.listManager.data!, ['Projects.View']);
    expect(byId('mtg-import-btn')).toBeNull();
    for (const c of cards()) expect(buttonsOf(c)).toEqual(['mtg-file']);
    TestBed.resetTestingModule();
    setup(F.listViewer.data!);
    expect(byId('mtg-import-btn')).toBeNull();
    expect(el.querySelector('.mtg-note')).toBeNull();
    for (const c of cards()) expect(buttonsOf(c)).toEqual(['mtg-file']);
  });

  it('follows each row\'s flags: Retry for the uploader of a failed import, Remove for the managers', () => {
    setup(F.listManager.data!);
    expect(buttonsOf(card(F.ids.failedMine)!)).toEqual(['mtg-file', 'mtg-retry', 'mtg-remove']);
    expect(buttonsOf(card(F.ids.failedOther)!)).toEqual(['mtg-file', 'mtg-remove']);
    expect(buttonsOf(card(F.ids.ready)!)).toEqual(['mtg-file', 'mtg-remove']);
    // Retry waits for the feature (the server answers 503 otherwise).
    fixture.componentRef.setInput('importEnabled', false);
    fixture.detectChanges();
    expect(buttonsOf(card(F.ids.failedMine)!)).toEqual(['mtg-file', 'mtg-remove']);
  });

  it('shows the closed reason on a closed project: no Import, Remove only', () => {
    setup(F.listClosed.data!);
    expect(text(el.querySelector('.mtg-note'))).toBe(F.listClosed.data!.closedReason!);
    expect(byId('mtg-import-btn')).toBeNull();
    expect(buttonsOf(card(F.ids.failedMine)!)).toEqual(['mtg-file', 'mtg-remove']);
  });

  it('says so when there are no meetings', () => {
    setup(F.listEmpty.data!);
    expect(text(el.querySelector('.mtg-empty'))).toBe('No meetings yet. Import the minutes of a meeting to have its actions proposed.');
    TestBed.resetTestingModule();
    setup(F.listEmptyViewer.data!);
    expect(text(el.querySelector('.mtg-empty'))).toBe('No meetings yet.');
    expect(counts).toEqual([0]);
  });

  it('invites no import without Projects.Edit, even where the list allows one', () => {
    setup(F.listEmpty.data!, ['Projects.View']);
    expect(F.listEmpty.data!.canImport).toBeTrue();
    expect(text(el.querySelector('.mtg-empty'))).toBe('No meetings yet.');
    expect(byId('mtg-import-btn')).toBeNull();
  });

  it('downloads the minutes file through the documents route', () => {
    setup(F.listManager.data!);
    const blob = new Blob(['x']);
    docSvc.download.and.returnValue(of(blob));
    spyOn(URL, 'createObjectURL').and.returnValue('blob:x');
    spyOn(URL, 'revokeObjectURL');
    spyOn(HTMLAnchorElement.prototype, 'click');
    byId<HTMLButtonElement>('mtg-file-' + F.ids.ready)!.click();
    expect(docSvc.download).toHaveBeenCalledOnceWith(F.listManager.data!.items[2].documentId!);
  });

  // ── The import dialog ─────────────────────────────────────────────────
  it('says where the document goes (Q3) — never that it stays inside the university — then that confidential minutes are not uploaded', () => {
    setup(F.listEmpty.data!);
    openDialog();
    const sentence = text(byId('mtg-destination'));
    expect(sentence).toBe(MEETING_UPLOAD_DESTINATION);
    expect(sentence).toContain('outside the university');
    expect(sentence.toLowerCase()).not.toMatch(/stays|within the university|inside the university|on campus|internal/);
    expect(text(byId('mtg-confidential'))).toBe('Do not upload minutes that are marked confidential.');
    expect(text(byId('mtg-confidential'))).toBe(MEETING_UPLOAD_CONFIDENTIAL);
    // the second sentence below the first, before the file field
    const box = byId('mtg-destination')!.closest('.mtg-destination')!;
    expect(Array.from(box.querySelectorAll('p')).map(p => p.id)).toEqual(['mtg-destination', 'mtg-confidential']);
    expect(box.compareDocumentPosition(byId('mtg-f-file')!) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(byId('mtg-f-file')!.getAttribute('accept')).toBe('.pdf,.docx');
    expect(document.querySelector('.mtg-drawer')!.getAttribute('aria-describedby')).toBe('mtg-destination mtg-confidential');
  });

  it('checks the file before sending it, in the server\'s words', () => {
    setup(F.listEmpty.data!);
    openDialog();
    submit();
    expect(text(byId('mtg-file-problem'))).toBe(F.messages.fileMissing);
    pickFile(pdf(2048, 'notes.txt', 'text/plain'));
    expect(text(byId('mtg-file-problem'))).toBe(F.messages.fileType);
    pickFile(pdf(0));
    expect(text(byId('mtg-file-problem'))).toBe(F.messages.fileEmpty);
    pickFile(pdf(F.limits.fileMaxBytes + 1));
    expect(text(byId('mtg-file-problem'))).toBe(F.messages.fileSize);
    submit();
    expect(svc.upload).not.toHaveBeenCalled();
    pickFile(pdf(F.limits.fileMaxBytes));
    expect(byId('mtg-file-problem')).toBeNull();
  });

  it('sends the file and the trimmed title, shows the new row processing and closes', () => {
    setup(F.listEmpty.data!);
    svc.upload.and.returnValue(of(F.uploadedTitled as any));
    openDialog();
    const file = pdf();
    pickFile(file);
    typeTitle('  Steering committee 15  ');
    submit();
    expect(svc.upload).toHaveBeenCalledOnceWith(F.ids.project, file, 'Steering committee 15', false);
    expect(document.querySelector('.mtg-drawer')).toBeNull();
    expect(cards().map(c => c.id)).toEqual(['mtg-' + F.ids.new]);
    expect(text(cards()[0].querySelector('[class*="mtg-badge"]'))).toBe('Processing');
    expect(counts).toEqual([0, 1]);
    expect(toast.success).toHaveBeenCalled();
  });

  it('sends no title when it is left empty', () => {
    setup(F.listEmpty.data!);
    svc.upload.and.returnValue(of(F.uploaded as any));
    openDialog();
    pickFile(pdf());
    typeTitle('   ');
    submit();
    expect(svc.upload.calls.mostRecent().args[2]).toBeNull();
  });

  for (const [name, status, key] of [
    ['the hourly limit', 429, 'limit'], ['an import already running', 409, 'inProgress'], ['the feature off', 503, 'featureOff'],
    ['a file that is not readable', 400, 'fileContent'], ['a closed project', 409, 'projectClosed'], ['no manage right', 403, 'forbidden'],
  ] as const) {
    it(`shows ${name} (${status}) in the dialog, without a toast`, () => {
      setup(F.listEmpty.data!);
      const err = refusal(status, F[key]);
      svc.upload.and.returnValue(throwError(() => err));
      openDialog();
      pickFile(pdf());
      submit();
      expect(text(byId('mtg-dialog-error'))).toBe((F[key] as { message: string }).message);
      expect(isShownHere(err)).toBeTrue();
      expect(document.querySelector('.mtg-drawer')).not.toBeNull();
    });
  }

  it('asks through the shared confirm dialog when the same file was imported before, and sends it again only on Confirm', async () => {
    setup(F.listManager.data!);
    const err = refusal(409, F.duplicate);
    svc.upload.and.returnValues(throwError(() => err), of(F.uploaded as any));
    openDialog();
    const file = pdf();
    pickFile(file);
    submit();
    await settle();
    const confirm = dialog('Already imported');
    expect(confirm.opened).toBe(1);
    expect(confirm.message()).toContain('Sara Second already imported this file to this project');
    expect(byId('mtg-dialog-error')).toBeNull();
    expect(isShownHere(err)).toBeTrue();
    confirm.confirmed.emit(true);
    fixture.detectChanges();
    expect(svc.upload.calls.count()).toBe(2);
    expect(svc.upload.calls.mostRecent().args).toEqual([F.ids.project, file, null, true]);
    expect(document.querySelector('.mtg-drawer')).toBeNull();
  });

  it('keeps the dialog open and sends nothing when the duplicate is not confirmed', async () => {
    setup(F.listManager.data!);
    svc.upload.and.returnValue(throwError(() => refusal(409, F.duplicate)));
    openDialog();
    pickFile(pdf());
    submit();
    await settle();
    dialog('Already imported').confirmed.emit(false);
    fixture.detectChanges();
    expect(svc.upload.calls.count()).toBe(1);
    expect(document.querySelector('.mtg-drawer')).not.toBeNull();
  });

  it('closes the dialog on Escape, but not while a confirm dialog takes the key', () => {
    setup(F.listEmpty.data!);
    openDialog();
    const modal = document.createElement('div');
    modal.className = 'modal';
    const inner = document.createElement('button');
    modal.appendChild(inner);
    document.body.appendChild(modal);
    inner.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    fixture.detectChanges();
    expect(document.querySelector('.mtg-drawer')).not.toBeNull();
    modal.remove();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    fixture.detectChanges();
    expect(document.querySelector('.mtg-drawer')).toBeNull();
  });

  // ── Row actions ───────────────────────────────────────────────────────
  it('retries a failed import: the row turns processing', () => {
    setup(F.listManager.data!);
    svc.retry.and.returnValue(of(F.retried as any));
    byId<HTMLButtonElement>('mtg-retry-' + F.ids.failedMine)!.click();
    fixture.detectChanges();
    expect(svc.retry).toHaveBeenCalledOnceWith(F.ids.project, F.ids.failedMine);
    expect(text(card(F.ids.failedMine)!.querySelector('[class*="mtg-badge"]'))).toBe('Processing');
  });

  it('shows a refused retry on its row', () => {
    setup(F.listManager.data!);
    const err = refusal(403, F.retryUploaderOnly);
    svc.retry.and.returnValue(throwError(() => err));
    byId<HTMLButtonElement>('mtg-retry-' + F.ids.failedMine)!.click();
    fixture.detectChanges();
    expect(text(card(F.ids.failedMine)!.querySelector('.mtg-callout--row'))).toBe(F.retryUploaderOnly.message);
    expect(isShownHere(err)).toBeTrue();
  });

  it('removes a meeting after the confirm dialog', () => {
    setup(F.listManager.data!);
    svc.delete.and.returnValue(of(undefined));
    byId<HTMLButtonElement>('mtg-remove-' + F.ids.ready)!.click();
    fixture.detectChanges();
    const confirm = dialog('Remove meeting');
    expect(confirm.opened).toBe(1);
    expect(confirm.message()).toContain('Action items already created from it stay.');
    confirm.confirmed.emit(true);
    fixture.detectChanges();
    expect(svc.delete).toHaveBeenCalledOnceWith(F.ids.project, F.ids.ready);
    expect(card(F.ids.ready)).toBeNull();
    expect(counts).toEqual([6, 5]);
  });

  it('removes nothing when the confirm dialog is cancelled', () => {
    setup(F.listManager.data!);
    byId<HTMLButtonElement>('mtg-remove-' + F.ids.ready)!.click();
    fixture.detectChanges();
    dialog('Remove meeting').confirmed.emit(false);
    fixture.detectChanges();
    expect(svc.delete).not.toHaveBeenCalled();
  });

  it('brings a notification\'s meeting into view and focuses it', async () => {
    setup(F.listManager.data!);
    fixture.componentRef.setInput('focusMeetingId', F.ids.arabic);
    fixture.detectChanges();
    await fixture.whenStable();
    expect(document.activeElement).toBe(card(F.ids.arabic));
  });

  // ── Refreshing processing rows ────────────────────────────────────────
  describe('refreshing a processing row', () => {
    function onlyProcessing(): ProjectMeetingList {
      return { items: [F.uploaded.data!], canImport: true };
    }

    it('reads the row every 5 seconds and the list once its status changes', fakeAsync(() => {
      setup(onlyProcessing());
      svc.get.and.returnValues(of(F.processingPages as any), of(F.readyDetail as any));
      tick(MEETING_POLL_MS - 1);
      expect(svc.get).not.toHaveBeenCalled();
      tick(1);
      fixture.detectChanges();
      expect(svc.get).toHaveBeenCalledOnceWith(F.ids.project, F.ids.new);
      expect(text(card(F.ids.new)!.querySelector('.mtg-progress__text'))).toBe('Reading the minutes — page 3 of 7');
      svc.list.and.returnValue(of({ success: true, data: { items: [F.readyDetail.data!], canImport: true } } as any));
      tick(MEETING_POLL_MS);
      fixture.detectChanges();
      expect(svc.get).toHaveBeenCalledTimes(2);
      expect(svc.list).toHaveBeenCalledTimes(2);
      expect(text(card(F.ids.new)!.querySelector('[class*="mtg-badge"]'))).toBe('Ready for review');
      expect(text(el.querySelector('[aria-live="polite"]'))).toContain('are ready for review');
      // Nothing processing any more: no further request.
      tick(MEETING_POLL_MS * 4);
      expect(svc.get).toHaveBeenCalledTimes(2);
    }));

    it('stops when the view leaves the page, and cancels a request in flight', fakeAsync(() => {
      setup(onlyProcessing());
      const inFlight = new Subject<any>();
      svc.get.and.returnValue(inFlight as Observable<any>);
      tick(MEETING_POLL_MS);
      expect(svc.get).toHaveBeenCalledTimes(1);
      expect(inFlight.observed).toBeTrue();
      fixture.destroy();
      expect(inFlight.observed).toBeFalse();
      expect(FakeIntersectionObserver.last!.disconnected).toBeTrue();
      tick(MEETING_POLL_MS * 6);
      expect(svc.get).toHaveBeenCalledTimes(1);
    }));

    it('stops after the view is destroyed between two reads', fakeAsync(() => {
      setup(onlyProcessing());
      svc.get.and.returnValue(of(F.processingPages as any));
      tick(MEETING_POLL_MS);
      expect(svc.get).toHaveBeenCalledTimes(1);
      fixture.destroy();
      tick(MEETING_POLL_MS * 6);
      expect(svc.get).toHaveBeenCalledTimes(1);
    }));

    it('stops while the section is scrolled out of the window, and goes on when it is back', fakeAsync(() => {
      setup(onlyProcessing());
      svc.get.and.returnValue(of(F.processingPages as any));
      FakeIntersectionObserver.last!.show(false);
      fixture.detectChanges();
      tick(MEETING_POLL_MS * 4);
      expect(svc.get).not.toHaveBeenCalled();
      FakeIntersectionObserver.last!.show(true);
      fixture.detectChanges();
      tick(MEETING_POLL_MS);
      expect(svc.get).toHaveBeenCalledTimes(1);
      fixture.destroy();
      flush();
    }));

    it('stops while the browser tab is hidden', fakeAsync(() => {
      setup(onlyProcessing());
      svc.get.and.returnValue(of(F.processingPages as any));
      const state = spyOnProperty(document, 'visibilityState', 'get').and.returnValue('hidden');
      document.dispatchEvent(new Event('visibilitychange'));
      fixture.detectChanges();
      tick(MEETING_POLL_MS * 3);
      expect(svc.get).not.toHaveBeenCalled();
      state.and.returnValue('visible');
      document.dispatchEvent(new Event('visibilitychange'));
      fixture.detectChanges();
      tick(MEETING_POLL_MS);
      expect(svc.get).toHaveBeenCalledTimes(1);
      fixture.destroy();
      flush();
    }));

    it('stops after a failed read and says so, without a toast; Refresh goes on', fakeAsync(() => {
      setup(onlyProcessing());
      const err = refusal(500, { success: false, message: 'Server error' });
      svc.get.and.returnValue(throwError(() => err));
      tick(MEETING_POLL_MS);
      fixture.detectChanges();
      expect(isShownHere(err)).toBeTrue();
      expect(byId('mtg-refresh')).not.toBeNull();
      tick(MEETING_POLL_MS * 4);
      expect(svc.get).toHaveBeenCalledTimes(1);
      svc.get.and.returnValue(of(F.processingPages as any));
      byId<HTMLButtonElement>('mtg-refresh')!.click();
      fixture.detectChanges();
      tick(MEETING_POLL_MS);
      expect(svc.get).toHaveBeenCalledTimes(2);
      fixture.destroy();
      discardPeriodicTasks();
      flush();
    }));

    it('goes on reading the other rows when one is no longer there (404): the list is read again, no stop', fakeAsync(() => {
      const other = F.listManager.data!.items.find(m => m.id === F.ids.processing)!;
      setup({ items: [F.uploaded.data!, other], canImport: true });
      const otherDetail = { ...F.processingPages.data!, id: F.ids.processing };
      const gone = refusal(404, F.meetingNotFound);
      svc.get.and.callFake(((_p: string, id: string) => id === F.ids.new
        ? throwError(() => gone)
        : of({ success: true, data: otherDetail })) as any);
      svc.list.and.returnValue(of({ success: true, data: { items: [other], canImport: true } } as any));
      tick(MEETING_POLL_MS);
      fixture.detectChanges();
      expect(svc.get).toHaveBeenCalledTimes(2);
      expect(isShownHere(gone)).toBeTrue();
      expect(svc.list).toHaveBeenCalledTimes(2);
      expect(card(F.ids.new)).toBeNull();
      expect(byId('mtg-refresh')).toBeNull();
      tick(MEETING_POLL_MS);
      expect(svc.get).toHaveBeenCalledTimes(3);
      expect(svc.get.calls.mostRecent().args).toEqual([F.ids.project, F.ids.processing]);
      fixture.destroy();
      discardPeriodicTasks();
      flush();
    }));

    it('asks for nothing when no row is processing', fakeAsync(() => {
      setup({ items: [F.readyDetail.data!], canImport: true });
      tick(MEETING_POLL_MS * 5);
      expect(svc.get).not.toHaveBeenCalled();
    }));

    it('starts reading a row imported from the dialog', fakeAsync(() => {
      setup(F.listEmpty.data!);
      svc.upload.and.returnValue(of(F.uploaded as any));
      svc.get.and.returnValue(of(F.processingPages as any));
      openDialog();
      pickFile(pdf());
      submit();
      tick(MEETING_POLL_MS);
      expect(svc.get).toHaveBeenCalledOnceWith(F.ids.project, F.ids.new);
      fixture.destroy();
      flush();
    }));
  });
});
