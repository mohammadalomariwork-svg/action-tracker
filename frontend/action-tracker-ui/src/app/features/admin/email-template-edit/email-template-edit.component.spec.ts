import { TestBed } from '@angular/core/testing';

import { provideApi } from '../../../shared/testing/api-responder';
import { EmailTemplateEditComponent } from './email-template-edit.component';

// GET /api/email-templates/{id} answers EmailTemplateDto (description null → left out).
const TEMPLATE = {
  id: '0a0a0a0a-1111-4222-8333-444444444444',
  templateKey: 'ActionItem.Assigned',
  name: 'Action item assigned',
  subject: 'You\'ve been assigned: {{Title}} ({{ActionId}})',
  htmlBody: '<p>Hello</p><img src="x" onerror="window.__emailPreviewXss = true"><script>window.__emailPreviewXss = true</script>',
  isActive: true,
  createdAt: '2026-04-22T18:59:46.123Z',
  updatedAt: '2026-11-25T10:00:00.000Z',
};

describe('EmailTemplateEditComponent — preview', () => {
  const w = window as unknown as { bootstrap?: unknown; __emailPreviewXss?: boolean };
  let saved: unknown;
  beforeEach(() => {
    saved = w.bootstrap;
    w.bootstrap = { Modal: class { show() {} hide() {} dispose() {} } };
    delete w.__emailPreviewXss;
  });
  afterEach(() => { w.bootstrap = saved; });

  it('draws the body in a sandboxed frame, never as markup of the page', async () => {
    TestBed.configureTestingModule({ providers: provideApi({ [`/email-templates/${TEMPLATE.id}`]: TEMPLATE }).providers });
    const f = TestBed.createComponent(EmailTemplateEditComponent);
    f.componentInstance.templateId = TEMPLATE.id;
    f.detectChanges();
    f.componentInstance.showPreview.set(true);
    f.detectChanges();
    const host = f.nativeElement as HTMLElement;

    const frame = host.querySelector<HTMLIFrameElement>('iframe.preview-frame')!;
    expect(frame).withContext('preview frame').not.toBeNull();
    expect(frame.getAttribute('sandbox')).toBe('');
    expect(frame.srcdoc).toContain(TEMPLATE.htmlBody);
    expect(host.querySelector('[onerror], script')).withContext('nothing of the body in the page').toBeNull();

    await new Promise<void>(r => frame.addEventListener('load', () => r(), { once: true }));
    expect(w.__emailPreviewXss).withContext('no script of the body ran').toBeUndefined();
    const first = f.componentInstance.previewDoc;
    f.detectChanges();
    expect(f.componentInstance.previewDoc).withContext('same body, same document').toBe(first);
    f.destroy();
  });
});
