import { DOCUMENT } from '@angular/common';
import { Injectable, InjectionToken, inject, signal } from '@angular/core';
import {
  AUTH_DIALOG_SOURCE,
  AuthDialogMessage,
  AuthDialogResult,
  OfficeHostState,
} from '../models/outlook-addin.models';
import { OfficeDialog, OfficeGlobal } from './office-js.types';

/** Microsoft's CDN address of Office.js (Microsoft Learn, "Reference the Office JavaScript API library", 2026-12). */
export const OFFICE_JS_URL = 'https://officeapis.public.onecdn.static.microsoft/1/office.js';

/** How long the pane waits for Office.js to load and report ready before it says so. */
export const OFFICE_READY_TIMEOUT_MS = 20_000;

/**
 * Adds the Office.js script to the page and resolves when it has run. A token so specs can put a fake in its place;
 * the real one is used only on the pane's routes (the guard of `/outlook-addin`), never by the rest of the app.
 */
export const OFFICE_JS_LOADER = new InjectionToken<(doc: Document) => Promise<void>>('OFFICE_JS_LOADER', {
  providedIn: 'root',
  factory: () => addOfficeScript,
});

function addOfficeScript(doc: Document): Promise<void> {
  return new Promise<void>((resolve, reject) => {
    const script = doc.createElement('script');
    script.src = OFFICE_JS_URL;
    script.type = 'text/javascript';
    script.onload = () => resolve();
    script.onerror = () => reject(new Error('Office.js could not be loaded.'));
    doc.head.appendChild(script);
  });
}

function withTimeout<T>(promise: Promise<T>, ms: number): Promise<T> {
  return new Promise<T>((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error('Office.js did not become ready.')), ms);
    promise.then(
      value => { clearTimeout(timer); resolve(value); },
      error => { clearTimeout(timer); reject(error); },
    );
  });
}

/** The sign-in dialog's size, in per cent of the screen. */
const DIALOG_SIZE = { height: 60, width: 30 } as const;

/** Office dialog errors the pane can say something useful about. */
const DIALOG_OPEN_MESSAGES: Record<number, string> = {
  12007: 'A sign-in window is already open. Finish or close it, then try again.',
  12009: 'The sign-in window was blocked. Allow it and try again.',
  12011: 'Your browser blocked the sign-in window. Allow pop-ups for Outlook and try again.',
};
const DIALOG_CLOSED = 12006;

/**
 * WO-2026-13 O-3: the pane's only door to Office.js.
 *
 * - {@link ready} loads Office.js from Microsoft's CDN the first time a pane route is opened and waits for
 *   `Office.onReady`. Office.js replaces `history.pushState` / `replaceState` with `null` when it loads, which stops
 *   Angular's router; they are kept and put back (Microsoft's documented workaround for framework routers).
 * - {@link naaSupported}: whether Outlook offers nested app authentication (`NestedAppAuth` 1.1). Microsoft: check it
 *   at run time; an Outlook manifest cannot declare it.
 * - {@link openAuthDialog} / {@link messageParent}: the Office dialog used for Microsoft sign-in where NAA is not
 *   available. Only the result travels between the two windows, never through a URL.
 */
@Injectable({ providedIn: 'root' })
export class OfficeHostService {
  private readonly doc = inject(DOCUMENT);
  private readonly loader = inject(OFFICE_JS_LOADER);

  private loading: Promise<OfficeHostState> | null = null;

  /** Where the pane runs; null until {@link ready} has finished. */
  readonly state = signal<OfficeHostState | null>(null);

  /**
   * O-6: the Office platform `Office.onReady` reports (`PC`, `OfficeOnline`, `Mac`, `Universal`, `iOS`, `Android`), or
   * null outside Office. Sent with a conversion as `client` for the server's log line — the server keeps only a value
   * it knows (`ConversionLogRules.Client`).
   */
  readonly platform = signal<string | null>(null);

  /** Loads Office.js once and resolves with where the pane runs. Never rejects. */
  ready(): Promise<OfficeHostState> {
    return (this.loading ??= this.load());
  }

  /** Office.js as loaded on this page, or null. */
  office(): OfficeGlobal | null {
    return ((this.doc.defaultView as unknown as { Office?: OfficeGlobal } | null)?.Office) ?? null;
  }

  /** Whether Outlook offers nested app authentication here. False outside Office and on any error. */
  naaSupported(): boolean {
    if (this.state() !== 'outlook') return false;
    try {
      return this.office()?.context?.requirements?.isSetSupported('NestedAppAuth', '1.1') === true;
    } catch {
      return false;
    }
  }

  /** Whether the Office dialog API exists here (inside an Office application only). */
  dialogAvailable(): boolean {
    const state = this.state();
    return (state === 'outlook' || state === 'other-host') && typeof this.office()?.context?.ui?.displayDialogAsync === 'function';
  }

  /** Office's own background colour when it reports one, else null. */
  themeBackground(): string | null {
    try {
      const colour = this.office()?.context?.officeTheme?.bodyBackgroundColor;
      return typeof colour === 'string' && colour.trim() ? colour.trim() : null;
    } catch {
      return null;
    }
  }

  /**
   * Opens `url` (a page of this app, same origin as the pane) in an Office dialog and resolves with the one
   * {@link AuthDialogMessage} it sends, or with "closed" when the user closes it. Messages from another origin or of
   * another shape are ignored.
   */
  openAuthDialog(url: string): Promise<AuthDialogResult> {
    const office = this.office();
    if (!office || !this.dialogAvailable()) {
      return Promise.resolve({ status: 'error', message: 'Microsoft sign-in is available inside Outlook only.' });
    }
    const origin = this.doc.defaultView?.location.origin ?? '';
    return new Promise<AuthDialogResult>(resolve => {
      let settled = false;
      let dialog: OfficeDialog | null = null;
      const finish = (result: AuthDialogResult) => {
        if (settled) return;
        settled = true;
        try { dialog?.close(); } catch { /* already closed */ }
        resolve(result);
      };
      office.context.ui.displayDialogAsync(url, { ...DIALOG_SIZE, displayInIframe: false }, result => {
        if (result.status !== office.AsyncResultStatus.Succeeded) {
          const code = result.error?.code ?? 0;
          finish({ status: 'error', message: DIALOG_OPEN_MESSAGES[code] ?? 'The sign-in window could not be opened. Try again.' });
          return;
        }
        dialog = result.value;
        dialog.addEventHandler(office.EventType.DialogMessageReceived, args => {
          if (args.origin && args.origin !== origin) return;
          const message = parseAuthDialogMessage(args.message);
          if (!message) return;
          finish(message.status === 'ok'
            ? { status: 'ok', accessToken: message.accessToken }
            : { status: 'error', message: message.message });
        });
        dialog.addEventHandler(office.EventType.DialogEventReceived, args => {
          finish(args.error === DIALOG_CLOSED
            ? { status: 'closed' }
            : { status: 'error', message: 'The sign-in window stopped. Try again.' });
        });
      });
    });
  }

  /** From the sign-in dialog: hands its result to the pane. Restricted to this origin where Office allows it. */
  messageParent(message: AuthDialogMessage): void {
    const office = this.office();
    if (!office) return;
    const text = JSON.stringify(message);
    let targeted = false;
    try {
      targeted = office.context.requirements.isSetSupported('DialogApi', '1.2');
    } catch { /* older client */ }
    const origin = this.doc.defaultView?.location.origin;
    if (targeted && origin) office.context.ui.messageParent(text, { targetOrigin: origin });
    else office.context.ui.messageParent(text);
  }

  private async load(): Promise<OfficeHostState> {
    const history = this.doc.defaultView?.history;
    const pushState = history?.pushState;
    const replaceState = history?.replaceState;
    const restoreHistory = () => {
      if (!history || !pushState || !replaceState) return;
      if (history.pushState !== pushState) history.pushState = pushState;
      if (history.replaceState !== replaceState) history.replaceState = replaceState;
    };
    let state: OfficeHostState;
    try {
      if (!this.office()) await withTimeout(this.loader(this.doc), OFFICE_READY_TIMEOUT_MS);
      restoreHistory();
      const office = this.office();
      if (!office) throw new Error('Office.js is missing.');
      const info = await withTimeout(office.onReady(), OFFICE_READY_TIMEOUT_MS);
      state = info?.host === 'Outlook' ? 'outlook' : info?.host ? 'other-host' : 'outside';
      this.platform.set(info?.host && typeof info.platform === 'string' && info.platform ? info.platform : null);
    } catch {
      state = 'unavailable';
    }
    restoreHistory();
    this.state.set(state);
    return state;
  }
}

/** The dialog's message if it is one of ours, else null. Exported for the specs. */
export function parseAuthDialogMessage(text: unknown): AuthDialogMessage | null {
  if (typeof text !== 'string') return null;
  let value: unknown;
  try {
    value = JSON.parse(text);
  } catch {
    return null;
  }
  const m = value as Partial<{ source: string; status: string; accessToken: unknown; message: unknown }> | null;
  if (!m || m.source !== AUTH_DIALOG_SOURCE) return null;
  if (m.status === 'ok' && typeof m.accessToken === 'string' && m.accessToken) {
    return { source: AUTH_DIALOG_SOURCE, status: 'ok', accessToken: m.accessToken };
  }
  if (m.status === 'error') {
    const message = typeof m.message === 'string' && m.message.trim() ? m.message : 'Microsoft sign-in did not finish. Try again.';
    return { source: AUTH_DIALOG_SOURCE, status: 'error', message };
  }
  return null;
}
