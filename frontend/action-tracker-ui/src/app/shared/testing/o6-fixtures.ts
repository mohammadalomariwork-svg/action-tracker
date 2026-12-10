// WO-2026-13 O-6 responses for specs: `GET /api/email-links` (an action item's link with a name and a text full of
// markup, a project's link with only the address and no text, none, a 404) and the 429 of the convert routes' rate
// limit. Generated from the DTOs with the API's JSON options by the scratch `apishape-o6` tool — the JSON the API
// really sends; the texts come from the classes that hold them (OutlookAddinService.RecordNotFound,
// OutlookAddinRateLimiting.TooManyMessage). Do not edit api-fixtures-o6.json by hand; regenerate it.
import RAW from './api-fixtures-o6.json';
import { ApiResponse } from '../../core/models/api-response.model';
import { EmailLinkDetail } from '../../models/email-link.model';

export interface O6Fixtures {
  itemId: string;
  projectId: string;
  /** From Sara Facilities, received 8 Dec 2026 06:15 UTC; the text holds `<b>` and `<script>` and line breaks. */
  emailLinksItem: ApiResponse<EmailLinkDetail[]>;
  /** Only the address omar.planning@…, no received time, no text. */
  emailLinksProject: ApiResponse<EmailLinkDetail[]>;
  emailLinksNone: ApiResponse<EmailLinkDetail[]>;
  /** 404 "The record was not found." */
  notFound: ApiResponse<unknown>;
  /** 429 "Too many records created from Outlook: …" */
  tooMany: ApiResponse<unknown>;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function o6(): O6Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as O6Fixtures;
}
