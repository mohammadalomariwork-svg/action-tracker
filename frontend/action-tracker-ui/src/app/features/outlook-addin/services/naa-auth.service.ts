import { Injectable, InjectionToken, inject } from '@angular/core';
import {
  Configuration,
  IPublicClientApplication,
  createNestablePublicClientApplication,
} from '@azure/msal-browser';
import { environment } from '../../../../environments/environment';

/**
 * Creates the nestable MSAL client. A token so specs can put a fake in its place.
 * `createNestablePublicClientApplication` is in the installed `@azure/msal-browser` 3.30.0 (owner, 2026-12-09:
 * keep 3.30.0; the 3.x line is no longer the supported one).
 */
export const NAA_CLIENT_FACTORY = new InjectionToken<(config: Configuration) => Promise<IPublicClientApplication>>(
  'NAA_CLIENT_FACTORY',
  { providedIn: 'root', factory: () => createNestablePublicClientApplication },
);

/** MSAL error codes for "the user closed or cancelled the sign-in". */
const CANCEL_CODES = new Set(['user_cancelled', 'user_canceled']);

/** Whether an MSAL error means the user cancelled. */
export function isUserCancel(error: unknown): boolean {
  const code = (error as { errorCode?: unknown } | null)?.errorCode;
  return typeof code === 'string' && CANCEL_CODES.has(code);
}

/**
 * WO-2026-13 O-3: Microsoft sign-in through Outlook's nested app authentication (NAA).
 *
 * Asks for the same scope the web app asks for (`environment.msalScopes`, the API's `access_as_user`), so the token
 * is the one `/api/auth/azure-login` already accepts (issuer, audience `api://<clientId>`, signature, lifetime — no
 * server change). Used only after {@link OfficeHostService.naaSupported} said yes; the client is created after
 * `Office.onReady`, because Office.js provides the bridge MSAL talks to. Tokens are never logged.
 */
@Injectable({ providedIn: 'root' })
export class NaaAuthService {
  private readonly factory = inject(NAA_CLIENT_FACTORY);
  private client: Promise<IPublicClientApplication> | null = null;

  /** A token without any prompt (MSAL's cache, else Outlook's signed-in account), or null when that is not possible. */
  async silentToken(): Promise<string | null> {
    try {
      const pca = await this.pca();
      const result = await pca.acquireTokenSilent({ scopes: environment.msalScopes });
      return result?.accessToken || null;
    } catch {
      return null;
    }
  }

  /** A token through Outlook's own sign-in prompt (NAA's popup). Rejects with MSAL's error; see {@link isUserCancel}. */
  async interactiveToken(): Promise<string> {
    const pca = await this.pca();
    const result = await pca.acquireTokenPopup({ scopes: environment.msalScopes });
    if (!result?.accessToken) throw new Error('Microsoft sign-in returned no token.');
    return result.accessToken;
  }

  private pca(): Promise<IPublicClientApplication> {
    if (!this.client) {
      const { clientId, authority } = environment.msalConfig.auth;
      this.client = this.factory({ auth: { clientId, authority }, cache: { cacheLocation: 'localStorage' } })
        .catch(error => {
          this.client = null;
          throw error;
        });
    }
    return this.client;
  }
}
