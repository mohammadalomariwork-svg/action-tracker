import {
  ChangeDetectionStrategy, Component, Injector, afterNextRender, computed, inject, input, model, signal,
} from '@angular/core';

import {
  MAX_FILES_PER_RECORD, STAGED_FILE_ACCEPT, formatFileSize, stageFiles,
} from '../../utils/staged-files.util';

/**
 * "Attach files" for a record that is not saved yet (2026-12-08): a status update or a new
 * decision. The picked files are only staged here (`files`, two-way); the host creates the
 * record and then uploads them (`DocumentService.upload`). The checks are the client copy in
 * `staged-files.util.ts`. The label is the visible button; the file input stays focusable
 * (visually hidden), so the keyboard reaches it. Removing a file returns focus to the button.
 */
@Component({
  selector: 'app-staged-files',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './staged-files.component.html',
  styleUrl: './staged-files.component.scss',
})
export class StagedFilesComponent {
  /** The staged files (two-way). */
  readonly files    = model<File[]>([]);
  /** Element-id prefix, unique on the page. */
  readonly idPrefix = input.required<string>();
  /** Names the record in the cap message: "at most 10 files per update". */
  readonly perWhat  = input('record');
  readonly max      = input(MAX_FILES_PER_RECORD);
  readonly disabled = input(false);

  private readonly injector = inject(Injector);

  readonly accept = STAGED_FILE_ACCEPT;
  readonly error  = signal<string | null>(null);
  readonly full   = computed(() => this.files().length >= this.max());
  readonly inputId = computed(() => `${this.idPrefix()}-attach`);

  add(event: Event): void {
    const el = event.target as HTMLInputElement;
    const picked = Array.from(el.files ?? []);
    el.value = '';
    const result = stageFiles(this.files(), picked, this.max(), this.perWhat());
    this.files.set(result.files);
    this.error.set(result.error);
  }

  remove(index: number): void {
    this.files.set(this.files().filter((_, i) => i !== index));
    this.error.set(null);
    afterNextRender(() => document.getElementById(this.inputId())?.focus(), { injector: this.injector });
  }

  /** Clears the files and the message (the host calls it after a save). */
  clear(): void {
    this.files.set([]);
    this.error.set(null);
  }

  size(bytes: number): string {
    return formatFileSize(bytes);
  }
}
