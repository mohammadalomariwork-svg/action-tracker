import { Component, computed, input, output } from '@angular/core';
import { ConvertResultView } from './addin-convert-runner';
import { DESCRIPTION_LIMIT, PROJECT_FILES_SENTENCE, formatSize } from './convert-email';

/**
 * WO-2026-13 O-5, form 4: what was created — code and title, "Open in KUmmand Center" (the browser), each file attached
 * or not with the reason, and "Create another from this e-mail". "Back to the e-mail" is the frame's. Values are shown as
 * text only.
 */
@Component({
  selector: 'app-addin-convert-result',
  standalone: true,
  template: `
    <div class="addin-result" id="addin-result">
      <div class="addin-card addin-result__card">
        <span class="addin-result__code" id="addin-result-code">{{ view().code }}</span>
        <span class="addin-result__title" id="addin-result-title">{{ view().title }}</span>
        <span class="addin-result__meta">{{ typeLabel() }} · {{ view().statusLabel }}</span>
        <a class="addin-btn addin-btn--primary" id="addin-result-open" [href]="view().url" target="_blank" rel="noopener noreferrer">
          Open in KUmmand Center<span class="visually-hidden"> (opens in your browser)</span>
        </a>
      </div>

      @if (view().recovered) {
        <div class="addin-note" role="note" id="addin-result-recovered">
          <p>The answer was lost on the way, so the e-mail's records were read again: this one is new. Check its files in KUmmand Center.</p>
        </div>
      }
      @if (view().type === 'Project') {
        <p id="addin-result-draft">The project is a Draft. Submit it for approval from KUmmand Center.</p>
      }
      @if (view().descriptionCut) {
        <p id="addin-result-cut">The description was longer than {{ limit }} characters and was cut. The e-mail's whole text is kept with the record.</p>
      }
      @if (view().emailTextCut) {
        <p id="addin-result-text-cut">The e-mail's text was very long; what is kept with the record ends at 100,000 characters.</p>
      }

      @if (!view().recovered) {
        <section class="addin-section" aria-labelledby="addin-result-files-title">
          <h2 id="addin-result-files-title">Files</h2>
          @if (view().files.length) {
            <ul class="addin-files" id="addin-result-files">
              @for (f of view().files; track $index) {
                <li class="addin-files__row addin-files__row--plain" [class.is-off]="!f.attached">
                  <span class="addin-files__name">{{ f.name || '(no name)' }}</span><span class="visually-hidden">, </span>
                  <span class="addin-files__size">{{ size(f.size) }}</span><span class="visually-hidden">, </span>
                  <span class="addin-files__state">{{ f.attached ? 'Attached' : 'Not attached' + (f.reason ? ': ' + f.reason : '') }}</span>
                </li>
              }
            </ul>
          } @else if (view().type === 'Project') {
            <p id="addin-result-no-files">{{ projectSentence }}</p>
          } @else {
            <p id="addin-result-no-files">No files were attached.</p>
          }
        </section>
      }

      <button type="button" class="addin-btn addin-btn--secondary" id="addin-result-another" (click)="another.emit()">
        Create another from this e-mail
      </button>
    </div>
  `,
})
export class AddinConvertResultComponent {
  readonly view = input.required<ConvertResultView>();
  readonly another = output<void>();

  protected readonly limit = DESCRIPTION_LIMIT.toLocaleString('en-US');
  protected readonly projectSentence = PROJECT_FILES_SENTENCE;
  protected readonly typeLabel = computed(() => (this.view().type === 'Project' ? 'Project' : 'Action item'));

  protected size(bytes: number): string {
    return formatSize(bytes);
  }
}
