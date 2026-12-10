import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { environment } from '../../../../environments/environment';
import { EmailLinkEntityType } from '../../../models/email-link.model';
import { o6 } from '../../testing/o6-fixtures';
import { EmailOriginComponent, emailFromLabel, emailSenderLabel } from './email-origin.component';

@Component({
  standalone: true,
  imports: [EmailOriginComponent],
  template: `<app-email-origin [entityType]="type()" [entityId]="id()" />`,
})
class HostComponent {
  readonly type = signal<EmailLinkEntityType>('ActionItem');
  readonly id = signal<string | null>(o6().itemId);
}

describe('EmailOriginComponent (WO-2026-13 O-6, AM-3)', () => {
  const URL = `${environment.apiBaseUrl}/email-links`;
  let f: ComponentFixture<HostComponent>;
  let http: HttpTestingController;
  let host: HTMLElement;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function render(type: EmailLinkEntityType = 'ActionItem', id: string | null = o6().itemId): void {
    f = TestBed.createComponent(HostComponent);
    f.componentInstance.type.set(type);
    f.componentInstance.id.set(id);
    f.detectChanges();
    host = f.nativeElement;
  }

  const answer = (body: object | null, status = 200) => {
    const req = http.expectOne(r => r.url === URL);
    if (status === 200) req.flush(body);
    else req.flush(body, { status, statusText: 'Error' });
    f.detectChanges();
    return req;
  };
  const q = <T extends Element = HTMLElement>(sel: string) => host.querySelector(sel) as T | null;
  const text = (sel: string) => q(sel)?.textContent?.replace(/\s+/g, ' ').trim() ?? null;

  it('asks once with the record\'s type and id, and shows "Created from e-mail — sender, date"', () => {
    render();
    const req = answer(o6().emailLinksItem);
    expect(req.request.method).toBe('GET');
    expect(req.request.params.get('entityType')).toBe('ActionItem');
    expect(req.request.params.get('entityId')).toBe(o6().itemId);
    expect(text('.eo__summary')).toBe('Created from e-mail — Sara Facilities, Dec 8, 2026');
    const toggle = q<HTMLButtonElement>('.eo__toggle')!;
    expect(toggle.textContent!.trim()).toBe('Show the e-mail text');
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(q('.eo__mail')).toBeNull();
  });

  it('"Show the e-mail text" opens the subject, sender, dates and the text — as text, never as HTML — and closes again', () => {
    render();
    answer(o6().emailLinksItem);
    const toggle = q<HTMLButtonElement>('.eo__toggle')!;
    toggle.click();
    f.detectChanges();
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(toggle.textContent!.trim()).toBe('Hide the e-mail text');
    const panel = q('.eo__mail')!;
    expect(toggle.getAttribute('aria-controls')).toBe(panel.id);
    const meta = [...panel.querySelectorAll('.eo__meta > div')].map(d => [d.querySelector('dt')!.textContent!.trim(), d.querySelector('dd')!.textContent!.trim()]);
    expect(meta.map(m => m[0])).toEqual(['Subject', 'From', 'Received', 'Added by']);
    expect(meta[0][1]).toBe('RE: Library wing refit <phase 2>');
    expect(meta[1][1]).toBe('Sara Facilities (sara.facilities@ku-sample.invalid)');
    expect(meta[3][1]).toMatch(/^Mariam Pane, Dec 9, 2026/);

    const body = q('.eo__text')!;
    expect(body.textContent).toBe(o6().emailLinksItem.data[0].bodyText!);
    expect(body.querySelector('b, script')).withContext('markup stays text').toBeNull();
    expect(body.children.length).toBe(0);
    expect(getComputedStyle(body).whiteSpace).toBe('pre-wrap');
    expect(body.getAttribute('tabindex')).toBe('0');
    expect(body.getAttribute('role')).toBe('region');

    toggle.click();
    f.detectChanges();
    expect(q('.eo__mail')).toBeNull();
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
  });

  it('names a sender without a name by the address, and says when no text or received time was kept', () => {
    render('Project', o6().projectId);
    const req = answer(o6().emailLinksProject);
    expect(req.request.params.get('entityType')).toBe('Project');
    // No received time: the date is when the record was created from it.
    expect(text('.eo__summary')).toBe('Created from e-mail — omar.planning@ku-sample.invalid, Dec 9, 2026');
    q<HTMLButtonElement>('.eo__toggle')!.click();
    f.detectChanges();
    expect(q('.eo__text')).toBeNull();
    expect(text('.eo__no-text')).toBe('No text was kept for this e-mail.');
    const received = [...host.querySelectorAll('.eo__meta > div')].find(d => d.querySelector('dt')!.textContent!.trim() === 'Received');
    expect(received!.querySelector('dd')!.textContent!.trim()).toBe('Not known');
  });

  it('draws nothing for a record that was not created from an e-mail', () => {
    render();
    answer(o6().emailLinksNone);
    expect(host.textContent!.trim()).toBe('');
  });

  it('draws nothing when the read fails (404, 403, 500) — the page around it stays as it was', () => {
    for (const [body, status] of [[o6().notFound, 404], [{ success: false, message: 'No.' }, 403], [null, 500]] as const) {
      render();
      answer(body, status);
      expect(host.textContent!.trim()).withContext(String(status)).toBe('');
      f.destroy();
    }
  });

  it('asks again for another record, drops the first answer\'s line, and asks nothing without an id', () => {
    render();
    answer(o6().emailLinksItem);
    q<HTMLButtonElement>('.eo__toggle')!.click();
    f.detectChanges();
    f.componentInstance.type.set('Project');
    f.componentInstance.id.set(o6().projectId);
    f.detectChanges();
    expect(q('.eo')).withContext('the old line goes at once').toBeNull();
    const req = answer(o6().emailLinksProject);
    expect(req.request.params.get('entityId')).toBe(o6().projectId);
    expect(q('.eo__mail')).withContext('a new record starts closed').toBeNull();
    f.componentInstance.id.set(null);
    f.detectChanges();
    http.expectNone(r => r.url === URL);
    expect(q('.eo')).toBeNull();
  });

  it('labels: name, else address, else "an unknown sender"; "Name (address)" unless they are the same', () => {
    expect(emailSenderLabel({ senderName: ' Sara ', senderEmail: 's@x.invalid' })).toBe('Sara');
    expect(emailSenderLabel({ senderName: '  ', senderEmail: 's@x.invalid' })).toBe('s@x.invalid');
    expect(emailSenderLabel({})).toBe('an unknown sender');
    expect(emailFromLabel({ senderName: 'Sara', senderEmail: 's@x.invalid' })).toBe('Sara (s@x.invalid)');
    expect(emailFromLabel({ senderName: 'S@X.invalid', senderEmail: 's@x.invalid' })).toBe('S@X.invalid');
    expect(emailFromLabel({ senderEmail: 's@x.invalid' })).toBe('s@x.invalid');
    expect(emailFromLabel({})).toBe('Not known');
  });
});
