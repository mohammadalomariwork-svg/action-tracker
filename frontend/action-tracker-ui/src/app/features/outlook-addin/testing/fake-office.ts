// WO-2026-13 O-3: a fake of the parts of Office.js the pane uses, for specs. No jasmine here: this file is part of the
// app's TypeScript program (only *.spec.ts files are excluded from it).
import { OfficeDialogEventArgs, OfficeDialogMessageArgs, OfficeGlobal } from '../services/office-js.types';

type Handler = (args: OfficeDialogMessageArgs & OfficeDialogEventArgs) => void;

export interface FakeOfficeOptions {
  /** `Office.onReady`'s host; default "Outlook", null = a plain browser tab. */
  host?: string | null;
  /** Requirement sets answered "supported", e.g. `{ NestedAppAuth: true }`. */
  sets?: Record<string, boolean>;
  /** Makes `displayDialogAsync` fail with this code. */
  openError?: number;
  /** `Office.context.officeTheme.bodyBackgroundColor`. */
  theme?: string;
  /** `Office.onReady`'s platform; default "OfficeOnline". */
  platform?: string | null;
}

export function fakeOffice(opts: FakeOfficeOptions = {}) {
  const handlers: Record<string, Handler> = {};
  const calls = {
    dialogUrl: '',
    dialogOptions: null as unknown,
    dialogsOpened: 0,
    dialogClosed: 0,
    parentMessages: [] as { text: string; options?: unknown }[],
  };
  const dialog = {
    close: () => { calls.dialogClosed++; },
    addEventHandler: (type: string, handler: Handler) => { handlers[type] = handler; },
  };
  const office: OfficeGlobal = {
    onReady: () => Promise.resolve({ host: opts.host === undefined ? 'Outlook' : opts.host, platform: opts.platform === undefined ? 'OfficeOnline' : opts.platform }),
    EventType: { DialogMessageReceived: 'dialogMessageReceived', DialogEventReceived: 'dialogEventReceived' },
    AsyncResultStatus: { Succeeded: 'succeeded', Failed: 'failed' },
    context: {
      requirements: { isSetSupported: (name: string) => !!opts.sets?.[name] },
      ui: {
        displayDialogAsync: (url, options, callback) => {
          calls.dialogUrl = url;
          calls.dialogOptions = options;
          calls.dialogsOpened++;
          if (opts.openError) callback({ status: 'failed', value: dialog, error: { code: opts.openError, message: 'x' } });
          else callback({ status: 'succeeded', value: dialog });
        },
        messageParent: (text, options) => { calls.parentMessages.push({ text, options }); },
      },
      officeTheme: opts.theme ? { bodyBackgroundColor: opts.theme } : undefined,
    },
  };
  /** The dialog sends a message (an object is JSON-encoded, as `messageParent` does). */
  const send = (message: unknown, origin?: string) =>
    handlers['dialogMessageReceived']?.({ message: typeof message === 'string' ? message : JSON.stringify(message), origin, error: 0 });
  /** A dialog event: 12006 = closed by the user. */
  const event = (error: number) => handlers['dialogEventReceived']?.({ message: '', error });
  return { office, dialog, calls, send, event };
}
