// WO-2026-13 O-3 responses for the pane's specs: `GET /api/outlook-addin/context` (all three paths, action item only,
// none) and the sign-in answers of `/api/auth/login` / `/api/auth/azure-login` (success, refused). Generated from the
// DTOs (OutlookAddinContextDto with the document limits read from DocumentService, AuthResponseDto, ApiResponse) and
// serialised with the API's JSON options by the scratch `apishape-o3` tool — the JSON the API really sends. Do not edit
// api-fixtures-o3.json by hand; regenerate it.
import RAW from './api-fixtures-o3.json';
import { ApiResponse } from '../../../core/models/api-response.model';
import { AuthResponse } from '../../../core/models/auth.models';
import { OutlookAddinContext } from '../models/outlook-addin.models';

export interface O3Fixtures {
  contextAll: ApiResponse<OutlookAddinContext>;
  contextItemOnly: ApiResponse<OutlookAddinContext>;
  contextNone: ApiResponse<OutlookAddinContext>;
  authOk: ApiResponse<AuthResponse>;
  /** A 401 body of `/api/auth/azure-login` (`ApiResponse<string>.Fail`). */
  authRefused: ApiResponse<string>;
}

/** A fresh deep copy per call, so a spec can change what it got. */
export function o3(): O3Fixtures {
  return JSON.parse(JSON.stringify(RAW)) as O3Fixtures;
}
