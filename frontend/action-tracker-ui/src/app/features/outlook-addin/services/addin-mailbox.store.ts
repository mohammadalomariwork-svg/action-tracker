import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { showErrorHere } from '../../../core/http/server-reason';
import { EmailLinksState } from '../models/outlook-addin.models';
import { MailReadState, OutlookEmail } from '../models/outlook-mail.models';
import { AddinFormState } from './addin-form-state.service';
import { ADDIN_BASE } from './addin-route-lock.service';
import { OutlookAddinApiService } from './outlook-addin-api.service';
import { OutlookMailService } from './outlook-mail.service';

export const LINKS_FAILED_MESSAGE = 'The records made from this e-mail could not be loaded. Try again.';

/**
 * WO-2026-13 O-4: the e-mail the pane shows and "Already in KUmmand Center" for it, kept while the pane is open.
 *
 * - The e-mail is read when the home screen opens on a selection it has not shown yet; the links (`GET /links`, the
 *   message id only) every time home opens, so a record made meanwhile appears.
 * - A pinned pane follows Outlook's selection (`ItemChanged`): home reads the new e-mail and its links; an untouched
 *   convert form is discarded (the pane goes home quietly, without taking focus from Outlook); a form with changes, or
 *   one creating its record, stays with its own e-mail and asks first ({@link AddinFormState.selectionChanged}).
 * - Answers that arrive after the selection moved on are dropped.
 *
 * Provided on the pane's route (one per pane).
 */
@Injectable()
export class AddinMailboxStore {
  private readonly mail = inject(OutlookMailService);
  private readonly api = inject(OutlookAddinApiService);
  private readonly forms = inject(AddinFormState);
  private readonly router = inject(Router);

  /** The selected item as last read. */
  readonly state = signal<MailReadState>({ kind: 'loading' });

  /** The e-mail shown, when it can be used. */
  readonly email = computed<OutlookEmail | null>(() => {
    const state = this.state();
    return state.kind === 'ready' ? state.email : null;
  });

  readonly links = signal<EmailLinksState>({ kind: 'idle' });

  /** A sentence for screen readers after the pane followed a new selection. */
  readonly announcement = signal('');

  /** Whether Outlook reports selection changes to this pane; null until known. */
  readonly following = signal<boolean | null>(null);

  /** Whether the sample e-mails are in use (development builds). */
  readonly isSample = this.mail.isSample;

  /** Bumped by every `ItemChanged`. */
  private selection = 0;
  /** The selection whose read is shown; -1 before the first. */
  private shown = -1;
  private readSeq = 0;
  private linksSub: Subscription | null = null;
  private homeOpen = false;
  private watching = false;
  /** The next home screen opens because the selection changed, not by the user's hand in the pane. */
  private quietOpen = false;

  /**
   * The home screen opened. Returns true when it opened because Outlook's selection changed: the screen then announces
   * the e-mail instead of moving focus (which would take it from Outlook's message list).
   */
  openHome(): boolean {
    this.homeOpen = true;
    this.startWatching();
    const quiet = this.quietOpen;
    this.quietOpen = false;
    const kind = this.state().kind;
    if (this.shown !== this.selection || kind === 'failed' || kind === 'loading') void this.reload(quiet);
    else this.refreshLinks();
    return quiet;
  }

  closeHome(): void {
    this.homeOpen = false;
  }

  /** Reads the selected item again ("Try again"), then its links. */
  async reload(announce = false): Promise<void> {
    const seq = ++this.readSeq;
    const selection = this.selection;
    this.cancelLinks();
    this.state.set({ kind: 'loading' });
    this.links.set({ kind: 'idle' });
    const state = await this.mail.read();
    if (seq !== this.readSeq) return;
    this.state.set(state);
    this.shown = selection;
    if (announce) this.announcement.set(announcementFor(state));
    if (state.kind === 'ready') this.loadLinks(state.email.internetMessageId, seq);
  }

  /** Reads "Already in KUmmand Center" again for the e-mail shown. */
  refreshLinks(): void {
    const email = this.email();
    if (email) this.loadLinks(email.internetMessageId, this.readSeq);
  }

  /** The form's "Show the new e-mail": the form is discarded and home reads the current selection. */
  showCurrent(): Promise<boolean> {
    return this.router.navigate([ADDIN_BASE, 'home'], { replaceUrl: true });
  }

  private startWatching(): void {
    if (this.watching) return;
    this.watching = true;
    void this.mail.watch(() => this.onItemChanged()).then(ok => this.following.set(ok));
  }

  private onItemChanged(): void {
    this.selection++;
    if (this.forms.open()) {
      // O-5: a form creating its record is never discarded under it.
      if (this.forms.dirty() || this.forms.busy()) {
        this.forms.selectionChanged.set(true);
        return;
      }
      this.quietOpen = true;
      void this.router.navigate([ADDIN_BASE, 'home'], { replaceUrl: true });
      return;
    }
    if (this.homeOpen) void this.reload(true);
  }

  private loadLinks(internetMessageId: string, seq: number): void {
    this.cancelLinks();
    this.links.set({ kind: 'loading' });
    this.linksSub = this.api.links(internetMessageId).subscribe({
      next: records => {
        if (seq === this.readSeq) this.links.set({ kind: 'ready', records });
      },
      error: (error: unknown) => {
        // The reason is shown in the list itself: no toast.
        const reason = showErrorHere(error);
        if (seq === this.readSeq) this.links.set({ kind: 'failed', message: reason ?? LINKS_FAILED_MESSAGE });
      },
    });
  }

  private cancelLinks(): void {
    this.linksSub?.unsubscribe();
    this.linksSub = null;
  }
}

/** What a screen reader hears after the pane followed a new selection. Exported for the specs. */
export function announcementFor(state: MailReadState): string {
  switch (state.kind) {
    case 'ready': return `Now showing the e-mail “${state.email.subject.trim() || 'No subject'}”.`;
    case 'none': return 'No e-mail is selected.';
    case 'unsupported': return 'The selected item cannot be used with KUmmand Center.';
    case 'failed': return 'Outlook did not give the pane the selected e-mail.';
    default: return '';
  }
}
