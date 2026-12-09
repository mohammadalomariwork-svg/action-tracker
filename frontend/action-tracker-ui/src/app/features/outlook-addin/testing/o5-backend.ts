// WO-2026-13 O-5: a small stand-in backend for the convert forms' specs over HttpTestingController. Every open request
// is answered by the newest route whose test matches (`on`), with an `o5()` / `o4()` / `o3()` fixture — never a
// hand-written body; `hold` leaves a request open so a spec can look at the form while it waits. Every request
// answered or held is kept in `log`. An unknown request fails the spec with its URL.
import { HttpRequest } from '@angular/common/http';
import { HttpTestingController, TestRequest } from '@angular/common/http/testing';
import { ComponentFixture } from '@angular/core/testing';

export type Reply = { status?: number; body: object | null } | 'hold';
type Test = (req: HttpRequest<unknown>) => boolean;

/** A route by method and a part of the path (`/outlook-addin/links`), optionally with a query value. */
export function route(method: string, path: string | RegExp, param?: [string, string]): Test {
  return req => req.method === method
    && (typeof path === 'string' ? req.url.includes(path) : path.test(req.url))
    && (!param || req.params.get(param[0]) === param[1]);
}

/**
 * Forgets the workspace each convert form remembers (`ku-addin-workspace:…`): call it before and after every spec that
 * draws a form, so no spec's choice preselects a workspace in another (the specs run in random order).
 */
export function forgetRememberedWorkspaces(): void {
  Object.keys(localStorage).filter(k => k.startsWith('ku-addin-workspace')).forEach(k => localStorage.removeItem(k));
}

export class FakeBackend {
  readonly log: HttpRequest<unknown>[] = [];
  readonly held: TestRequest[] = [];
  private routes: { test: Test; reply: (req: HttpRequest<unknown>) => Reply }[] = [];

  constructor(private readonly http: HttpTestingController) {}

  /** Newer routes win. */
  on(test: Test, reply: Reply | ((req: HttpRequest<unknown>) => Reply)): this {
    this.routes.unshift({ test, reply: typeof reply === 'function' ? reply : () => reply });
    return this;
  }

  /** Answers every open request (repeatedly, as answers start new ones) and draws, until nothing new is asked. */
  async run(f: ComponentFixture<unknown>, rounds = 8): Promise<void> {
    for (let i = 0; i < rounds; i++) {
      await new Promise(r => setTimeout(r, 0));
      f.detectChanges();
      for (const req of this.http.match(() => true)) this.answer(req);
      f.detectChanges();
    }
  }

  /** The requests logged since `from` that match. */
  sent(test: Test, from = 0): HttpRequest<unknown>[] {
    return this.log.slice(from).filter(test);
  }

  private answer(req: TestRequest): void {
    this.log.push(req.request);
    const hit = this.routes.find(r => r.test(req.request));
    if (!hit) throw new Error(`No route for ${req.request.method} ${req.request.urlWithParams}`);
    const reply = hit.reply(req.request);
    if (reply === 'hold') {
      this.held.push(req);
      return;
    }
    const status = reply.status ?? 200;
    if (status === 0) req.error(new ProgressEvent('error'));   // no answer: the network dropped it
    else if (status === 200) req.flush(reply.body);
    else req.flush(reply.body, { status, statusText: 'Error' });
  }
}

/** `{ success: true, data }` for a web route the forms reuse whose fixture is a bare value. */
export const ok = (data: unknown) => ({ success: true, data });
