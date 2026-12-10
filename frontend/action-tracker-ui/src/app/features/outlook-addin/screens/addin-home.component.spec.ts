import { HttpRequest, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { environment } from '../../../../environments/environment';
import { OutlookAddinContext } from '../models/outlook-addin.models';
import { AddinFormState } from '../services/addin-form-state.service';
import { AddinMailboxStore } from '../services/addin-mailbox.store';
import { ADDIN_PRODUCTION_BUILD, AddinSessionService } from '../services/addin-session.service';
import { FakeOutlookMailService, MailSampleKey } from '../services/fake-outlook-mail.service';
import { OutlookMailService } from '../services/outlook-mail.service';
import { o3 } from '../testing/o3-fixtures';
import { o4 } from '../testing/o4-fixtures';
import { AddinHomeComponent } from './addin-home.component';

const LINKS = `${environment.apiUrl}/outlook-addin/links`;
/** The message id a links request asks about — in the POST body since O-6. */
const messageIdOf = (r: HttpRequest<unknown>) => (r.body as { internetMessageId?: string } | null)?.internetMessageId;

interface Setup {
  context?: OutlookAddinContext;
  sample?: MailSampleKey;
  production?: boolean;
}

function setup(opts: Setup = {}) {
  const router = { navigate: jasmine.createSpy('navigate').and.resolveTo(true) };
  TestBed.configureTestingModule({
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      AddinMailboxStore,
      AddinFormState,
      FakeOutlookMailService,
      { provide: OutlookMailService, useExisting: FakeOutlookMailService },
      { provide: AddinSessionService, useValue: { context: signal(opts.context ?? o3().contextAll.data) } },
      { provide: ADDIN_PRODUCTION_BUILD, useValue: opts.production ?? false },
      { provide: Router, useValue: router },
    ],
  });
  const fake = TestBed.inject(FakeOutlookMailService);
  fake.delayMs = 0;
  fake.selected.set(opts.sample ?? 'standard');
  return { fake, router, http: TestBed.inject(HttpTestingController) };
}

/** Waits for the fake's read (a 0 ms timer) and draws. */
async function settled(f: ComponentFixture<unknown>): Promise<void> {
  for (let i = 0; i < 3; i++) {
    await new Promise(r => setTimeout(r, 0));
    f.detectChanges();
  }
}

async function render(): Promise<ComponentFixture<AddinHomeComponent>> {
  const f = TestBed.createComponent(AddinHomeComponent);
  document.body.appendChild(f.nativeElement);
  f.detectChanges();
  await settled(f);
  return f;
}

const q = (f: ComponentFixture<unknown>, sel: string) => (f.nativeElement as HTMLElement).querySelector(sel) as HTMLElement | null;
const all = (f: ComponentFixture<unknown>, sel: string) => [...(f.nativeElement as HTMLElement).querySelectorAll(sel)] as HTMLElement[];
const text = (el: Element | null) => (el?.textContent ?? '').replace(/\s+/g, ' ').trim();

describe('Outlook add-in home (WO-2026-13 O-4)', () => {
  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
    document.querySelectorAll('app-addin-home').forEach(e => e.remove());
  });

  it('the e-mail card: subject, sender and address, received time, attachment count — as text; focus on the heading', async () => {
    const { http } = setup();
    const f = await render();
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
    f.detectChanges();
    expect(document.activeElement).toBe(q(f, 'h1'));
    expect(text(q(f, '#addin-mail-subject'))).toBe('RE: FW: Library wing refit — revised floor plan <phase 2>');
    expect(q(f, '#addin-mail-card phase')).toBeNull();
    expect(text(q(f, '#addin-mail-sender'))).toBe('From Sara Facilities <sara.facilities@ku-sample.invalid>');
    expect(q(f, '#addin-mail-received time')?.getAttribute('datetime')).toBe('2026-12-09T06:42:00.000Z');
    expect(text(q(f, '#addin-mail-received'))).toMatch(/^Wed 9 Dec 2026, \d\d:\d\d$/);
    expect(text(q(f, '#addin-mail-attachments'))).toBe('5 attachments');
    expect(q(f, '#addin-mail-unreadable')).toBeNull();
  });

  it('"Already in KUmmand Center": each record opens in the browser; titles are text', async () => {
    const { http } = setup();
    const f = await render();
    expect(q(f, '#addin-links-loading')?.getAttribute('role')).toBe('status');
    http.expectOne(r => r.url === LINKS).flush(o4().linksSome);
    f.detectChanges();
    const rows = all(f, '#addin-links-list li');
    expect(rows.map(row => [text(row.querySelector('a')), text(row.querySelector('.addin-links__meta'))])).toEqual([
      ['PRJ-2026-031 Library wing refit <phase 2> (opens in your browser)', 'Project · Draft'],
      ['ACT-142 Send the revised floor plan to Facilities (opens in your browser)', 'Action item · In Progress'],
    ]);
    const links = all(f, '#addin-links-list a') as HTMLAnchorElement[];
    expect(links.map(a => a.href)).toEqual(o4().linksSome.data.map(r => r.url));
    expect(links.every(a => a.target === '_blank' && a.rel.split(' ').includes('noopener'))).toBeTrue();
    expect(q(f, '#addin-links-list phase')).toBeNull();
  });

  it('none yet; a failure with its reason and Try again', async () => {
    const { http } = setup();
    const f = await render();
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
    f.detectChanges();
    expect(text(q(f, '#addin-links-none'))).toBe('Nothing has been created from this e-mail yet.');

    // Back to home later: the list is read again.
    TestBed.inject(AddinMailboxStore).refreshLinks();
    http.expectOne(r => r.url === LINKS).flush({ success: false, message: 'Not now.' }, { status: 409, statusText: 'Conflict' });
    f.detectChanges();
    expect(q(f, '#addin-links-failed')?.getAttribute('role')).toBe('alert');
    expect(text(q(f, '#addin-links-failed'))).toBe('Not now.');
    q(f, '#addin-links-retry')!.click();
    http.expectOne(r => r.url === LINKS).flush(o4().linksSome);
    f.detectChanges();
    expect(all(f, '#addin-links-list li').length).toBe(2);
  });

  describe('the paths, each only when the context allows it', () => {
    async function paths(context: OutlookAddinContext) {
      const { http, router } = setup({ context });
      const f = await render();
      http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
      f.detectChanges();
      return { f, router };
    }

    it('all three, the first one primary; a click opens its form', async () => {
      const { f, router } = await paths(o3().contextAll.data);
      const buttons = all(f, '#addin-actions button');
      expect(buttons.map(text)).toEqual(['Create action item', 'Add action item to a project', 'Create project']);
      expect(buttons.map(b => b.classList.contains('addin-btn--primary'))).toEqual([true, false, false]);
      expect(q(f, '#addin-actions-none')).toBeNull();
      q(f, '#addin-action-project-item')!.click();
      expect(router.navigate).toHaveBeenCalledWith(['/outlook-addin', 'convert', 'project-item'], { replaceUrl: true });
    });

    it('one flag at a time', async () => {
      const ctx = o3().contextNone.data;
      for (const [flag, label] of [['canAddToProject', 'Add action item to a project'], ['canCreateProject', 'Create project']] as const) {
        TestBed.resetTestingModule();
        const { f } = await paths({ ...ctx, [flag]: true });
        expect(all(f, '#addin-actions button').map(text)).toEqual([label]);
        f.destroy();
      }
      TestBed.resetTestingModule();
      const { f } = await paths(o3().contextItemOnly.data);
      expect(all(f, '#addin-actions button').map(text)).toEqual(['Create action item']);
    });

    it('none: an explanation and no button', async () => {
      const { f } = await paths(o3().contextNone.data);
      expect(q(f, '#addin-actions')).toBeNull();
      expect(text(q(f, '#addin-actions-none'))).toContain('cannot create action items or projects');
    });
  });

  it('a protected e-mail: the pane says the content could not be read; the paths stay; Read it again reads again', async () => {
    const { http, fake } = setup({ sample: 'protected' });
    const f = await render();
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
    f.detectChanges();
    expect(q(f, '#addin-mail-unreadable')?.getAttribute('role')).toBe('note');
    expect(text(q(f, '#addin-mail-unreadable'))).toContain('could not be read');
    expect(text(q(f, '#addin-mail-attachments'))).toBe('Attachments could not be read');
    expect(all(f, '#addin-actions button').length).toBe(3);
    q(f, '#addin-mail-read-again')!.click();
    await settled(f);
    expect(fake.reads).toBe(2);
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
  });

  describe('states without a usable e-mail: no card, no list, no path, nothing asked of the server', () => {
    const cases: [MailSampleKey, string, string][] = [
      ['meeting', '#addin-mail-unsupported', 'meeting request'],
      ['compose', '#addin-mail-unsupported', 'still being written'],
      ['appointment', '#addin-mail-unsupported', 'works with e-mails'],
      ['no-message-id', '#addin-mail-unsupported', 'message identity'],
      ['none', '#addin-mail-none', 'Select an e-mail in Outlook'],
      ['failure', '#addin-mail-failed', 'did not give the pane'],
    ];
    for (const [sample, selector, words] of cases) {
      it(sample, async () => {
        setup({ sample });
        const f = await render();
        expect(text(q(f, selector))).toContain(words);
        expect(q(f, '#addin-mail-card')).toBeNull();
        expect(q(f, '#addin-links-title')).toBeNull();
        expect(q(f, '#addin-actions')).toBeNull();
      });
    }

    it('Try again where it may help (a failure, a message without an id)', async () => {
      const { fake } = setup({ sample: 'failure' });
      const f = await render();
      expect(q(f, '#addin-mail-failed')?.getAttribute('role')).toBe('alert');
      q(f, '#addin-mail-retry')!.click();
      await settled(f);
      expect(fake.reads).toBe(2);
      fake.selected.set('meeting');
      TestBed.inject(AddinMailboxStore).reload();
      await settled(f);
      expect(q(f, '#addin-mail-retry')).toBeNull();
    });
  });

  it('pinned: another e-mail selected refreshes card and links, is announced, and leaves focus alone', async () => {
    const { http, fake } = setup();
    const f = await render();
    http.expectOne(r => r.url === LINKS).flush(o4().linksSome);
    f.detectChanges();
    const outside = document.createElement('button');
    document.body.appendChild(outside);
    outside.focus();

    fake.select('second');
    await settled(f);
    expect(text(q(f, '#addin-mail-subject'))).toBe('Committee minutes — follow-up items');
    expect(text(q(f, '#addin-mail-attachments'))).toBe('No attachments');
    expect(q(f, '#addin-links-loading')).not.toBeNull();
    http.expectOne(r => r.url === LINKS && messageIdOf(r) === '<sample-second-0002@ku-sample.invalid>')
      .flush(o4().linksNone);
    f.detectChanges();
    expect(text(q(f, '#addin-links-none'))).toContain('Nothing has been created');
    expect(text(q(f, '#addin-home-announce'))).toBe('Now showing the e-mail “Committee minutes — follow-up items”.');
    expect(q(f, '#addin-home-announce')?.getAttribute('aria-live')).toBe('polite');
    expect(document.activeElement).toBe(outside);
    outside.remove();
  });

  it('opened by a selection change (an untouched form discarded): announced, focus left where it is', async () => {
    const { http, fake, router } = setup();
    let f = await render();
    http.expectOne(r => r.url === LINKS).flush(o4().linksNone);
    f.destroy();
    const forms = TestBed.inject(AddinFormState);
    forms.enter();
    const outside = document.createElement('button');
    document.body.appendChild(outside);
    outside.focus();

    fake.select('second');
    expect(router.navigate).toHaveBeenCalledWith(['/outlook-addin', 'home'], { replaceUrl: true });
    forms.leave();
    f = await render();
    http.expectOne(r => r.url === LINKS && messageIdOf(r) === '<sample-second-0002@ku-sample.invalid>')
      .flush(o4().linksNone);
    f.detectChanges();
    expect(text(q(f, '#addin-home-announce'))).toBe('Now showing the e-mail “Committee minutes — follow-up items”.');
    expect(document.activeElement).toBe(outside);
    outside.remove();
  });

  it('outside Outlook: a development build names ?mock=1, a production build does not', async () => {
    const { fake } = setup();
    spyOn(fake, 'read').and.resolveTo({ kind: 'no-host' });
    let f = await render();
    expect(text(q(f, '#addin-mail-no-host'))).toBe('Open this pane from an e-mail in Outlook.');
    expect(text(q(f, '#addin-mail-no-host-dev'))).toContain('?mock=1');
    f.destroy();

    TestBed.resetTestingModule();
    const prod = setup({ production: true });
    spyOn(prod.fake, 'read').and.resolveTo({ kind: 'no-host' });
    f = await render();
    expect(q(f, '#addin-mail-no-host')).not.toBeNull();
    expect(q(f, '#addin-mail-no-host-dev')).toBeNull();
  });
});
