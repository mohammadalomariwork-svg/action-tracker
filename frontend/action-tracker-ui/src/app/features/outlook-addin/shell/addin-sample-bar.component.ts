import { Component, inject } from '@angular/core';
import { FakeOutlookMailService, MAIL_SAMPLE_LABELS, MailSampleKey } from '../services/fake-outlook-mail.service';

/**
 * WO-2026-13 O-4: development builds only, with `?mock=1` outside Outlook — picks the sample e-mail the pane reads, as
 * selecting another e-mail in Outlook would (it plays `ItemChanged`).
 */
@Component({
  selector: 'app-addin-sample-bar',
  standalone: true,
  template: `
    <div class="addin-sample-bar" role="region" aria-label="Sample e-mails, development build">
      <label for="addin-sample-select">Sample e-mail <span class="addin-sample-bar__hint">(development, ?mock=1)</span></label>
      <select id="addin-sample-select" class="form-select form-select-sm" (change)="pick($event)">
        @for (key of keys; track key) {
          <option [value]="key" [selected]="key === fake.selected()">{{ labels[key] }}</option>
        }
      </select>
    </div>
  `,
})
export class AddinSampleBarComponent {
  protected readonly fake = inject(FakeOutlookMailService);
  protected readonly labels = MAIL_SAMPLE_LABELS;
  protected readonly keys = Object.keys(MAIL_SAMPLE_LABELS) as MailSampleKey[];

  protected pick(event: Event): void {
    this.fake.select((event.target as HTMLSelectElement).value as MailSampleKey);
  }
}
