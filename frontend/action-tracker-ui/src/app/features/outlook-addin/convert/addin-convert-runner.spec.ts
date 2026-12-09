import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { EmailLinkRecord } from '../models/outlook-addin.models';
import { ATTACHMENT_EMAIL_CHANGED_MESSAGE, MailAttachmentError, OutlookEmail } from '../models/outlook-mail.models';
import { AddinFormState } from '../services/addin-form-state.service';
import { OutlookAddinApiService } from '../services/outlook-addin-api.service';
import { OutlookMailService } from '../services/outlook-mail.service';
import { o4 } from '../testing/o4-fixtures';
import { o5 } from '../testing/o5-fixtures';
import { AddinConvertRunner, ConvertResultView, outcomeMessage, recoveredResult } from './addin-convert-runner';

const EMAIL = { internetMessageId: '<m-1@ku-sample.invalid>' } as OutlookEmail;
const VIEW: ConvertResultView = {
  type: 'ActionItem', code: 'ACT-160', title: 'T', url: 'u', statusLabel: 'To Do', files: [], descriptionCut: false,
  emailTextCut: false, recovered: false,
};

function setup(links: () => Observable<EmailLinkRecord[]>) {
  const api = { links: jasmine.createSpy('links').and.callFake(links) };
  const mail = { readAttachment: jasmine.createSpy('readAttachment') };
  TestBed.configureTestingModule({
    providers: [
      AddinConvertRunner,
      AddinFormState,
      { provide: OutlookAddinApiService, useValue: api },
      { provide: OutlookMailService, useValue: mail },
    ],
  });
  const forms = TestBed.inject(AddinFormState);
  forms.enter();
  return { runner: TestBed.inject(AddinConvertRunner), api, mail, forms };
}

const lost = (status: number) => throwError(() => new HttpErrorResponse({ status, error: null }));

describe('AddinConvertRunner (WO-2026-13 O-5)', () => {
  it('start / stop: busy on the form state too, with the progress line', () => {
    const { runner, forms } = setup(() => of([]));
    runner.start('Checking…');
    expect(runner.busy()).toBeTrue();
    expect(forms.busy()).toBeTrue();
    expect(runner.progress()).toBe('Checking…');
    runner.stop();
    expect(runner.busy()).toBeFalse();
    expect(forms.busy()).toBeFalse();
    expect(runner.progress()).toBeNull();
  });

  it('created: the view of the answer', async () => {
    const { runner, api } = setup(() => of([]));
    const outcome = await runner.send('ActionItem', of(o5().itemCreated.data), EMAIL, [], () => VIEW, recoveredResult);
    expect(outcome).toEqual({ kind: 'created', view: VIEW });
    expect(api.links).not.toHaveBeenCalled();
  });

  it('refused (400 / 503): the server reason, nothing re-read', async () => {
    const { runner, api } = setup(() => of([]));
    const refused = throwError(() => new HttpErrorResponse({ status: 400, error: o5().refusalNonWorking }));
    const outcome = await runner.send('ActionItem', refused, EMAIL, [], () => VIEW, recoveredResult);
    expect(outcome).toEqual({ kind: 'refused', message: o5().refusalNonWorking.message! });
    const tags = throwError(() => new HttpErrorResponse({ status: 503, error: o5().refusalTagsUnavailable }));
    expect(await runner.send('ActionItem', tags, EMAIL, [], () => VIEW, recoveredResult))
      .toEqual({ kind: 'refused', message: o5().refusalTagsUnavailable.message! });
    const bare = throwError(() => new HttpErrorResponse({ status: 422, error: null }));
    expect(await runner.send('Project', bare, EMAIL, [], () => VIEW, recoveredResult))
      .toEqual({ kind: 'refused', message: 'The project could not be created.' });
    expect(api.links).not.toHaveBeenCalled();
  });

  it('lost answer, the record is among the e-mail\'s records now: created, found (files unknown)', async () => {
    const after = [...o5().linksAfterItem.data, ...o4().linksSome.data];
    const { runner, api } = setup(() => of(after));
    const outcome = await runner.send('ActionItem', lost(0), EMAIL, o4().linksSome.data, () => VIEW, recoveredResult);
    expect(api.links).toHaveBeenCalledOnceWith(EMAIL.internetMessageId);
    expect(outcome.kind).toBe('created');
    const view = (outcome as { view: ConvertResultView }).view;
    expect(view).toEqual(jasmine.objectContaining({ code: 'ACT-160', recovered: true, files: [] }));
  });

  it('lost answer (500), nothing new: not created', async () => {
    const { runner } = setup(() => of(o4().linksSome.data));
    expect(await runner.send('ActionItem', lost(500), EMAIL, o4().linksSome.data, () => VIEW, recoveredResult))
      .toEqual({ kind: 'not-created' });
  });

  it('lost answer and the records cannot be read — or could not be read before: unknown', async () => {
    let { runner } = setup(() => lost(0));
    expect(await runner.send('Project', lost(0), EMAIL, [], () => VIEW, recoveredResult)).toEqual({ kind: 'unknown' });
    TestBed.resetTestingModule();
    ({ runner } = setup(() => of(o5().linksAfterProject.data)));
    expect(await runner.send('Project', lost(504), EMAIL, null, () => VIEW, recoveredResult)).toEqual({ kind: 'unknown' });
  });

  it('the sentences', () => {
    expect(outcomeMessage({ kind: 'not-created' }, 'ActionItem')).toContain('Nothing was created');
    expect(outcomeMessage({ kind: 'unknown' }, 'Project')).toContain('Could not tell whether the project was created');
    expect(outcomeMessage({ kind: 'unknown' }, 'ActionItem')).toContain('Already in KUmmand Center');
    expect(outcomeMessage({ kind: 'refused', message: 'No.' }, 'ActionItem')).toBe('No.');
  });

  it('reads the ticked files one by one; one Outlook does not give is reported, the others still go', async () => {
    const { runner, mail } = setup(() => of([]));
    const a = { id: 'a', name: 'A.pdf', size: 10, extension: '.pdf', kind: 'file' as const };
    const b = { id: 'b', name: 'B.pdf', size: 20, extension: '.pdf', kind: 'file' as const };
    const c = { id: 'c', name: 'C.pdf', size: 30, extension: '.pdf', kind: 'file' as const };
    const seen: string[] = [];
    mail.readAttachment.and.callFake(async (_e: OutlookEmail, id: string) => {
      seen.push(runner.progress()!);
      if (id === 'b') throw new MailAttachmentError(ATTACHMENT_EMAIL_CHANGED_MESSAGE);
      if (id === 'c') throw new Error('boom');
      return new File(['x'], `${id.toUpperCase()}.pdf`);
    });
    const { files, unread } = await runner.readFiles(EMAIL, [a, b, c]);
    expect(seen).toEqual([
      'Reading file 1 of 3 from Outlook: A.pdf…', 'Reading file 2 of 3 from Outlook: B.pdf…', 'Reading file 3 of 3 from Outlook: C.pdf…',
    ]);
    expect(files.map(f => f.name)).toEqual(['A.pdf']);
    expect(unread).toEqual([
      { name: 'B.pdf', size: 20, attached: false, reason: ATTACHMENT_EMAIL_CHANGED_MESSAGE },
      { name: 'C.pdf', size: 30, attached: false, reason: 'Outlook could not give the pane this file.' },
    ]);
  });
});
