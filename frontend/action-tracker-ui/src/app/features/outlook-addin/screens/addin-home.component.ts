import { formatDate } from '@angular/common';
import { Component, ElementRef, Injector, OnDestroy, OnInit, computed, inject, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { allowedConvertPaths } from '../models/convert-paths';
import { ConvertKind, EmailLinkRecord } from '../models/outlook-addin.models';
import { UnsupportedReason, contentReadable } from '../models/outlook-mail.models';
import { AddinMailboxStore } from '../services/addin-mailbox.store';
import { ADDIN_BASE } from '../services/addin-route-lock.service';
import { ADDIN_PRODUCTION_BUILD, AddinSessionService } from '../services/addin-session.service';
import { focusHeading } from './focus-heading';

const UNSUPPORTED_TEXT: Record<UnsupportedReason, string> = {
  meeting: 'This is a meeting request or a reply to one. The add-in works with e-mails.',
  'not-message': 'The add-in works with e-mails. Select an e-mail in Outlook.',
  compose: 'This e-mail is still being written. Open a received or sent e-mail to use the add-in.',
  'no-message-id':
    'Outlook has not given this e-mail its message identity yet (a draft, or an e-mail just sent). Try again in a moment, or choose another e-mail.',
};

/**
 * WO-2026-13 O-4: the pane's home — the selected e-mail (subject, sender, date, attachment count), "Already in KUmmand
 * Center" (`GET /links`, each record opening in the browser) and up to three paths, each only when `GET /context`
 * allows it. States: reading, nothing selected, an item the add-in does not use, content that could not be read (the
 * paths stay: a record can still be made from the subject and the user's own text), Outlook not answering (Try again).
 * E-mail values are shown as text only.
 */
@Component({
  selector: 'app-addin-home',
  standalone: true,
  templateUrl: './addin-home.component.html',
})
export class AddinHomeComponent implements OnInit, OnDestroy {
  protected readonly session = inject(AddinSessionService);
  protected readonly store = inject(AddinMailboxStore);
  protected readonly production = inject(ADDIN_PRODUCTION_BUILD);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  private readonly heading = viewChild<ElementRef<HTMLElement>>('heading');

  protected readonly state = this.store.state;
  protected readonly email = this.store.email;

  protected readonly paths = computed(() => allowedConvertPaths(this.session.context()));

  protected readonly readable = computed(() => {
    const email = this.email();
    return !email || contentReadable(email);
  });

  protected readonly received = computed(() => {
    const at = this.email()?.receivedAt;
    return at ? formatDate(at, 'EEE d MMM y, HH:mm', 'en-US') : null;
  });

  protected readonly attachmentText = computed(() => {
    const list = this.email()?.attachments;
    if (list === null || list === undefined) return 'Attachments could not be read';
    if (list.length === 0) return 'No attachments';
    return list.length === 1 ? '1 attachment' : `${list.length} attachments`;
  });

  protected readonly unsupportedText = computed(() => {
    const state = this.state();
    return state.kind === 'unsupported' ? UNSUPPORTED_TEXT[state.reason] : '';
  });

  protected readonly unsupportedRetry = computed(() => {
    const state = this.state();
    return state.kind === 'unsupported' && state.reason === 'no-message-id';
  });

  protected readonly records = computed(() => {
    const links = this.store.links();
    return links.kind === 'ready' ? links.records : [];
  });

  protected readonly linksMessage = computed(() => {
    const links = this.store.links();
    return links.kind === 'failed' ? links.message : '';
  });

  ngOnInit(): void {
    const quiet = this.store.openHome();
    // Opened because Outlook's selection changed: the live region speaks, focus stays where the user is.
    if (!quiet) focusHeading(this.heading, this.injector);
  }

  ngOnDestroy(): void {
    this.store.closeHome();
  }

  protected retry(): void {
    void this.store.reload();
  }

  protected open(kind: ConvertKind): void {
    void this.router.navigate([ADDIN_BASE, 'convert', kind], { replaceUrl: true });
  }

  protected typeLabel(record: EmailLinkRecord): string {
    return record.entityType === 'Project' ? 'Project' : 'Action item';
  }
}
