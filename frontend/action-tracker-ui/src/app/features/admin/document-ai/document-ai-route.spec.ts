import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { BehaviorSubject, of } from 'rxjs';

import { ADMIN_ROUTES } from '../admin.routes';
import { AdminPanelComponent } from '../components/admin-panel/admin-panel.component';
import { DocumentAiSettingsComponent } from './document-ai-settings.component';
import { DocumentAiConfigService } from '../../../services/document-ai-config.service';
import { ToastService } from '../../../core/services/toast.service';
import { PermissionStateService } from '../../permissions/services/permission-state.service';
import { mm4 } from '../../../shared/testing/mm4-fixtures';

@Component({ template: 'denied' })
class DeniedStubComponent {}

// WO-2026-14 MM-4: the settings page is reached only with DocumentAi.View — its route's guard and
// the Admin Panel card that leads to it.
describe('AI document parsing — route and Admin Panel card (WO-2026-14 MM-4)', () => {
  let granted: Set<string>;

  function setUp(perms: string[]): void {
    granted = new Set(perms);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: 'admin', children: ADMIN_ROUTES },
          { path: 'access-denied', component: DeniedStubComponent },
        ]),
        { provide: DocumentAiConfigService, useValue: { get: () => of(mm4().configOn), save: () => of(mm4().saved), test: () => of(mm4().testOk) } },
        { provide: ToastService, useValue: jasmine.createSpyObj<ToastService>('ToastService', ['success', 'error', 'info', 'warning']) },
        {
          provide: PermissionStateService,
          useValue: {
            // not empty: the guard reads the loaded permissions without asking for them
            permissions$: new BehaviorSubject<unknown[]>([{}]),
            hasPermission: (area: string, action: string) => granted.has(`${area}.${action}`),
          },
        },
      ],
    });
  }

  it('/admin/document-ai opens the settings page for a holder of DocumentAi.View', async () => {
    setUp(['DocumentAi.View']);
    const harness = await RouterTestingHarness.create();
    const page = await harness.navigateByUrl('/admin/document-ai', DocumentAiSettingsComponent);
    expect(page).toBeInstanceOf(DocumentAiSettingsComponent);
    expect(TestBed.inject(Router).url).toBe('/admin/document-ai');
  });

  it('/admin/document-ai sends anyone without DocumentAi.View to access denied (Edit alone is not enough)', async () => {
    setUp(['DocumentAi.Edit', 'MailServerConfig.View']);
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl('/admin/document-ai');
    expect(TestBed.inject(Router).url).toBe('/access-denied?reason=insufficient-permissions');
    expect(harness.routeNativeElement?.textContent).toContain('denied');
  });

  async function panel(perms: string[]): Promise<HTMLElement> {
    setUp(perms);
    const fixture = TestBed.createComponent(AdminPanelComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }
  const cardTitles = (el: HTMLElement) => Array.from(el.querySelectorAll('.admin-card')).map(c => (c.textContent ?? '').replace(/\s+/g, ' ').trim());

  it('the Admin Panel shows the "AI document parsing" card with DocumentAi.View, and its click opens /admin/document-ai', async () => {
    const el = await panel(['DocumentAi.View']);
    const card = Array.from(el.querySelectorAll<HTMLElement>('.admin-card')).find(c => (c.textContent ?? '').includes('AI document parsing'));
    expect(card).withContext(cardTitles(el).join(' | ')).toBeTruthy();
    const router = TestBed.inject(Router);
    const nav = spyOn(router, 'navigate').and.resolveTo(true);
    card!.click();
    expect(nav).toHaveBeenCalledWith(['/admin/document-ai']);
  });

  it('the Admin Panel has no "AI document parsing" card without DocumentAi.View', async () => {
    const el = await panel(['DocumentAi.Edit', 'MailServerConfig.View']);
    expect(cardTitles(el).some(t => t.includes('AI document parsing'))).toBeFalse();
    expect(cardTitles(el).some(t => t.includes('Mail'))).withContext('another card is shown, so the panel was drawn').toBeTrue();
  });
});
