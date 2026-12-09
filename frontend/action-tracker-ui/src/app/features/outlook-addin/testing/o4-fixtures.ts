// WO-2026-13 O-4 responses for the pane's specs: `GET /api/outlook-addin/links` (two records, none, a 400 body).
// Generated from the DTOs (EmailLinkRecordDto built as OutlookAddinService.GetLinksAsync builds it, ApiResponse) and
// serialised with the API's JSON options by the scratch `apishape-o4` tool — the JSON the API really sends. Do not edit
// api-fixtures-o4.json by hand; regenerate it.
import RAW from './api-fixtures-o4.json';
import { ApiResponse } from '../../../core/models/api-response.model';
import { EmailLinkRecord } from '../models/outlook-addin.models';

export interface O4Fixtures {
  /** A Draft project (title with "<phase 2>") and an In Progress action item, newest first. */
  linksSome: ApiResponse<EmailLinkRecord[]>;
  linksNone: ApiResponse<EmailLinkRecord[]>;
  /** The 400 body for a missing message id. */
  linksBadRequest: ApiResponse<unknown>;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function o4(): O4Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as O4Fixtures;
}
