/**
 * WO-2026-13 O-3: the few parts of Office.js the pane uses, typed here so no `@types/office-js` package is needed.
 * Office.js itself is loaded from Microsoft's CDN by {@link OfficeHostService}, only on the pane's routes.
 */
export interface OfficeAsyncResult<T> {
  /** `Office.AsyncResultStatus`: "succeeded" | "failed". */
  status: string;
  value: T;
  error?: { code: number; message: string; name?: string };
}

export interface OfficeDialogMessageArgs {
  message: string;
  /** The sender's origin (DialogApi 1.2); missing on older clients. */
  origin?: string;
}

export interface OfficeDialogEventArgs {
  /** 12002 page not found, 12003 HTTP page, 12006 closed by the user. */
  error: number;
}

export interface OfficeDialog {
  close(): void;
  addEventHandler(eventType: string, handler: (args: OfficeDialogMessageArgs & OfficeDialogEventArgs) => void): void;
}

export interface OfficeDialogOptions {
  height?: number;
  width?: number;
  displayInIframe?: boolean;
  promptBeforeOpen?: boolean;
}

export interface OfficeReadyInfo {
  host: string | null;
  platform: string | null;
}

export interface OfficeGlobal {
  onReady(): Promise<OfficeReadyInfo>;
  EventType: { DialogMessageReceived: string; DialogEventReceived: string };
  AsyncResultStatus: { Succeeded: string; Failed: string };
  context: {
    requirements: { isSetSupported(name: string, minVersion?: string): boolean };
    ui: {
      displayDialogAsync(url: string, options: OfficeDialogOptions, callback: (result: OfficeAsyncResult<OfficeDialog>) => void): void;
      messageParent(message: string, options?: { targetOrigin: string }): void;
    };
    officeTheme?: { bodyBackgroundColor?: string };
  };
}
