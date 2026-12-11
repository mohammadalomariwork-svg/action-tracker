import { ComponentFixture, TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { provideRouter } from '@angular/router';
import { BehaviorSubject, Subject, of, throwError } from 'rxjs';

import { DocumentAiSettingsComponent } from './document-ai-settings.component';
import { DocumentAiConfigService } from '../../../services/document-ai-config.service';
import { ToastService } from '../../../core/services/toast.service';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { isShownHere } from '../../../core/http/server-reason';
import { DocumentAiConfig } from '../../../models/document-ai.model';
// Generated from the DTOs with the API's JSON options (scratch apishape-mm4) — not written by hand.
import { Mm4Fixtures, mm4 } from '../../../shared/testing/mm4-fixtures';

// WO-2026-14 MM-4: Admin Panel → AI document parsing — the saved settings on the form (never a key),
// a save that sends only what changed (the key only when typed), the client's checks and the server's
// refusals, and the connection test on the saved settings.
describe('DocumentAiSettingsComponent (WO-2026-14 MM-4)', () => {
  let fixture: ComponentFixture<DocumentAiSettingsComponent>;
  let svc: jasmine.SpyObj<DocumentAiConfigService>;
  let toast: jasmine.SpyObj<ToastService>;
  let granted: Set<string>;
  let permissions$: BehaviorSubject<unknown[]>;
  let el: HTMLElement;
  let F: Mm4Fixtures;

  async function render(config: DocumentAiConfig | null = F.configOn.data!, perms = ['DocumentAi.View', 'DocumentAi.Edit']): Promise<void> {
    granted = new Set(perms);
    permissions$ = new BehaviorSubject<unknown[]>([]);
    if (config) svc.get.and.returnValue(of({ success: true, data: config } as any));
    await TestBed.configureTestingModule({
      imports: [DocumentAiSettingsComponent],
      providers: [
        provideRouter([]),
        { provide: DocumentAiConfigService, useValue: svc },
        { provide: ToastService, useValue: toast },
        {
          provide: PermissionStateService,
          useValue: {
            permissions$,
            hasPermission: (area: string, action: string) => granted.has(`${area}.${action}`),
          },
        },
      ],
    }).compileComponents();
    fixture = TestBed.createComponent(DocumentAiSettingsComponent);
    await settle();
    el = fixture.nativeElement as HTMLElement;
  }

  async function settle(): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  const text = (node: Element | null | undefined) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
  const byId = <T extends HTMLElement>(id: string) => el.querySelector<T>(`#${id}`);

  function type(id: string, value: string): void {
    const input = byId<HTMLInputElement>(id)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  function toggleEnabled(): void {
    const input = byId<HTMLInputElement>('dai-enabled')!;
    input.checked = !input.checked;
    input.dispatchEvent(new Event('change'));
    fixture.detectChanges();
  }

  async function save(): Promise<void> {
    byId<HTMLButtonElement>('dai-save')!.click();
    await settle();
  }

  beforeEach(() => {
    F = mm4();
    svc = jasmine.createSpyObj<DocumentAiConfigService>('DocumentAiConfigService', ['get', 'save', 'test']);
    toast = jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error']);
  });

  // ── What is shown ─────────────────────────────────────────────────────
  it('fills the form from the saved settings and never with a key', async () => {
    await render();
    expect(byId<HTMLInputElement>('dai-base-url')!.value).toBe(F.configOn.data!.baseUrl);
    const key = byId<HTMLInputElement>('dai-api-key')!;
    expect(key.type).toBe('password');
    expect(key.value).toBe('');
    expect(key.getAttribute('autocomplete')).toBe('new-password');
    expect(key.getAttribute('placeholder')).toBe('A key is saved');
    expect(byId<HTMLInputElement>('dai-enabled')!.checked).toBeTrue();
    expect(byId<HTMLInputElement>('dai-max-wait')!.value).toBe('30');
    expect(byId<HTMLInputElement>('dai-imports')!.value).toBe('10');
    expect(text(el.querySelector('.dai-badge'))).toBe('On');
    // The id of whoever saved last is not a name: not shown.
    expect(el.textContent).not.toContain(F.configOn.data!.updatedBy!);
  });

  it('says nothing is saved yet and lists the problems', async () => {
    await render(F.configNew.data!);
    expect(byId('dai-api-key')!.getAttribute('placeholder')).toBe('No key is saved');
    expect(text(el.querySelector('.dai-badge'))).toBe('Off');
    expect([...el.querySelectorAll('.dai-problems li')].map(li => text(li))).toEqual(F.configNew.data!.problems);
  });

  it('says when it is switched on but not working', async () => {
    await render(F.configNoProtector.data!);
    expect(text(el.querySelector('.dai-badge'))).toBe('Switched on, but not working');
    expect(text(el.querySelector('.dai-problems'))).toContain('SecretProtection:Key');
  });

  it('is read-only without DocumentAi.Edit: no buttons, no test', async () => {
    await render(F.configOn.data!, ['DocumentAi.View']);
    expect(el.querySelector('fieldset')!.disabled).toBeTrue();
    expect(byId('dai-save')).toBeNull();
    expect(byId('dai-test')).toBeNull();
    expect(text(el.querySelector('.dai-note'))).toContain('Changing them needs the permission to edit AI document parsing');
  });

  it('sends nothing once DocumentAi.Edit is withdrawn while the page is open, also on Enter', async () => {
    await render(F.configOn.data!);
    svc.save.and.returnValue(of(F.saved as any));
    svc.test.and.returnValue(of(F.testOk as any));
    const setEdit = async (on: boolean) => {
      if (on) granted.add('DocumentAi.Edit'); else granted.delete('DocumentAi.Edit');
      permissions$.next([{}]);
      await settle();
    };
    // the test on the saved settings
    await setEdit(false);
    expect(byId('dai-test')).toBeNull();
    fixture.componentInstance.test();
    await settle();
    expect(svc.test).not.toHaveBeenCalled();
    // a change typed while it was still held
    await setEdit(true);
    type('dai-max-wait', '60');
    expect(byId<HTMLButtonElement>('dai-save')!.disabled).toBeFalse();
    await setEdit(false);
    expect(byId('dai-save')).toBeNull();
    el.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
    expect(svc.save).not.toHaveBeenCalled();
  });

  // ── Saving ────────────────────────────────────────────────────────────
  it('enables Save only after a change, and sends only what changed', async () => {
    await render(F.configOff.data!);
    expect(byId<HTMLButtonElement>('dai-save')!.disabled).toBeTrue();
    svc.save.and.returnValue(of(F.saved as any));
    type('dai-max-wait', '30');
    toggleEnabled();
    expect(byId<HTMLButtonElement>('dai-save')!.disabled).toBeFalse();
    await save();
    expect(svc.save).toHaveBeenCalledOnceWith({ isEnabled: true, maxWaitMinutes: 30 });
    expect(toast.success).toHaveBeenCalledWith('AI document parsing settings saved.');
    expect(text(el.querySelector('.dai-badge'))).toBe('On');
    expect(byId<HTMLButtonElement>('dai-save')!.disabled).toBeTrue();
  });

  it('sends a typed key, trimmed, and empties the field after the save', async () => {
    await render(F.configOn.data!);
    svc.save.and.returnValue(of(F.saved as any));
    type('dai-api-key', '  NEW-key_123  ');
    await save();
    expect(svc.save).toHaveBeenCalledOnceWith({ apiKey: 'NEW-key_123' });
    expect(byId<HTMLInputElement>('dai-api-key')!.value).toBe('');
    expect(el.textContent).not.toContain('NEW-key_123');
  });

  it('sends no key when the field is left empty, and the address without trailing slashes', async () => {
    await render(F.configOn.data!);
    svc.save.and.returnValue(of(F.saved as any));
    type('dai-base-url', ' https://other.example.invalid/OConverter/ ');
    await save();
    expect(svc.save).toHaveBeenCalledOnceWith({ baseUrl: 'https://other.example.invalid/OConverter' });
  });

  it('a change back to the saved values is no change', async () => {
    await render(F.configOn.data!);
    type('dai-base-url', F.configOn.data!.baseUrl + '/');
    type('dai-imports', '10');
    expect(byId<HTMLButtonElement>('dai-save')!.disabled).toBeTrue();
  });

  for (const [field, value, message] of [
    ['dai-base-url', 'http://converter.example.invalid/OConverter', 'The address must start with https://.'],
    ['dai-base-url', 'converter', 'The address must be an absolute address, such as https://server/OConverter.'],
    ['dai-base-url', 'https://u:p@converter.example.invalid/x', 'The address must not hold a user name or password.'],
    ['dai-base-url', 'https://converter.example.invalid/x?a=1', 'The address must not hold a query (?…) or a fragment (#…).'],
    ['dai-api-key', 'two words', 'The API key may hold only visible ASCII characters, without spaces.'],
    ['dai-api-key', 'ключ', 'The API key may hold only visible ASCII characters, without spaces.'],
    ['dai-max-wait', '4', 'The longest wait must be from 5 to 120 minutes.'],
    ['dai-max-wait', '121', 'The longest wait must be from 5 to 120 minutes.'],
    ['dai-imports', '0', 'Imports per user per hour must be from 1 to 100.'],
    ['dai-imports', '101', 'Imports per user per hour must be from 1 to 100.'],
  ] as const) {
    it(`checks ${field} = "${value}" before sending, in the server's words`, async () => {
      await render(F.configOn.data!);
      type(field, value);
      await save();
      expect(svc.save).not.toHaveBeenCalled();
      expect(text(byId(`${field}-error`))).toBe(message);
      expect(byId(field)!.getAttribute('aria-invalid')).toBe('true');
      expect(byId(field)!.getAttribute('aria-describedby')).toContain(`${field}-error`);
      expect(document.activeElement).toBe(byId(field));
      // The sentence never repeats a key.
      if (field === 'dai-api-key') expect(el.textContent).not.toContain(value);
    });
  }

  it('shows the server\'s 400 under its fields, without a toast', async () => {
    await render(F.configOn.data!);
    const err = new HttpErrorResponse({ status: 400, error: F.invalid });
    svc.save.and.returnValue(throwError(() => err));
    type('dai-imports', '20');
    await save();
    expect(text(byId('dai-base-url-error'))).toBe(F.invalid.errors['BaseUrl'][0]);
    expect(text(byId('dai-max-wait-error'))).toBe(F.invalid.errors['MaxWaitMinutes'][0]);
    expect(isShownHere(err)).toBeTrue();
    // Changing the field takes its sentence away.
    type('dai-base-url', 'https://x.example.invalid');
    expect(byId('dai-base-url-error')).toBeNull();
  });

  for (const [name, status, key] of [
    ['cannot be switched on', 422, 'cannotEnable'], ['the key cannot be protected', 422, 'keyCannotBeSaved'], ['a conflict', 409, 'saveConflict'],
  ] as const) {
    it(`shows a refused save (${name}) on the page, without a toast`, async () => {
      await render(F.configOff.data!);
      const err = new HttpErrorResponse({ status, error: F[key] });
      svc.save.and.returnValue(throwError(() => err));
      toggleEnabled();
      await save();
      expect(text(byId('dai-save-error'))).toContain(F[key].message);
      expect(isShownHere(err)).toBeTrue();
      expect(!!byId('dai-save-error')!.querySelector('button')).toBe(status === 409);
      expect(document.activeElement).toBe(byId('dai-save-error'));
    });
  }

  it('discards the changes, the typed key included', async () => {
    await render(F.configOn.data!);
    type('dai-api-key', 'secret-1');
    type('dai-max-wait', '60');
    byId<HTMLButtonElement>('dai-discard')!.click();
    await settle();
    expect(byId<HTMLInputElement>('dai-api-key')!.value).toBe('');
    expect(byId<HTMLInputElement>('dai-max-wait')!.value).toBe('30');
    expect(byId<HTMLButtonElement>('dai-save')!.disabled).toBeTrue();
  });

  // ── The connection test ───────────────────────────────────────────────
  it('tests only the saved settings: disabled while there are changes', async () => {
    await render(F.configOn.data!);
    type('dai-max-wait', '60');
    expect(byId<HTMLButtonElement>('dai-test')!.disabled).toBeTrue();
    expect(text(byId('dai-test-unsaved'))).toBe('Save or discard the changes first.');
  });

  it('shows a passed test', async () => {
    await render(F.configOn.data!);
    svc.test.and.returnValue(of(F.testOk as any));
    byId<HTMLButtonElement>('dai-test')!.click();
    await settle();
    expect(svc.test).toHaveBeenCalledTimes(1);
    const result = byId('dai-test-result')!;
    expect(text(result.querySelector('.dai-result__title'))).toBe('Connection test passed');
    const facts = [...result.querySelectorAll('.dai-facts > div')].map(d => `${text(d.querySelector('dt'))}: ${text(d.querySelector('dd'))}`);
    expect(facts).toContain('Reads PDF and Word (.docx): Yes');
    expect(facts).toContain('Key accepted: Yes');
    expect(facts).toContain('Largest PDF: 50 MB');
    expect(text(result)).toContain(F.testOk.data!.jobsNote);
    expect(document.activeElement).toBe(result);
  });

  it('shows a failed test with the service\'s own words as text only', async () => {
    await render(F.configOn.data!);
    svc.test.and.returnValue(of(F.testBadKey as any));
    byId<HTMLButtonElement>('dai-test')!.click();
    await settle();
    const result = byId('dai-test-result')!;
    expect(text(result.querySelector('.dai-result__title'))).toBe('Connection test failed');
    expect(text(result.querySelector('.dai-failure'))).toContain(F.testBadKey.data!.failure!.message);
    const service = result.querySelector('.dai-service-text')!;
    expect(service.textContent).toBe(F.testBadKey.data!.failure!.serviceMessage!);
    expect(service.querySelector('b')).toBeNull();
  });

  it('shows a test that could not be run, without a toast', async () => {
    await render(F.configOn.data!);
    const err = new HttpErrorResponse({ status: 403, error: { title: 'Forbidden', status: 403, message: 'You do not have permission.' } });
    svc.test.and.returnValue(throwError(() => err));
    byId<HTMLButtonElement>('dai-test')!.click();
    await settle();
    expect(text(byId('dai-test-result'))).toBe('You do not have permission.');
    expect(isShownHere(err)).toBeTrue();
  });

  it('says so when the settings cannot be loaded', async () => {
    svc.get.and.returnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    await render(null);
    expect(text(el.querySelector('.dai-callout'))).toContain('The settings could not be loaded.');
  });

  it('keeps Save disabled while a save runs', async () => {
    await render(F.configOn.data!);
    const pending = new Subject<any>();
    svc.save.and.returnValue(pending);
    type('dai-max-wait', '60');
    await save();
    expect(byId<HTMLButtonElement>('dai-save')!.disabled).toBeTrue();
    expect(el.querySelector('fieldset')!.disabled).toBeTrue();
    pending.next(F.saved);
    pending.complete();
    await settle();
    expect(svc.save).toHaveBeenCalledTimes(1);
  });
});
