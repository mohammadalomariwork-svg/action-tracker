import {
  documentAiApiKeyProblem, documentAiBaseUrlProblem, documentAiChanges, documentAiFieldErrors, documentAiFormOf,
  documentAiImportsProblem, documentAiMaxWaitProblem, documentAiProblems, normalizeDocumentAiBaseUrl,
} from './document-ai-rules.util';
// Generated from the DTOs with the API's JSON options (scratch apishape-mm4): the server's limits and answers.
import { mm4 } from '../testing/mm4-fixtures';

// WO-2026-14 MM-4: the client copy of DocumentAiRules and what a save sends.
describe('document-ai-rules.util (WO-2026-14 MM-4)', () => {
  const F = mm4();
  const saved = F.configOn.data!;

  it('fills the form without a key', () => {
    expect(documentAiFormOf(saved)).toEqual({
      baseUrl: saved.baseUrl, apiKey: '', isEnabled: true, maxWaitMinutes: '30', importsPerUserPerHour: '10',
    });
  });

  it('sends only what changed, the key only when typed (trimmed)', () => {
    const form = documentAiFormOf(saved);
    expect(documentAiChanges(saved, form)).toEqual({});
    expect(documentAiChanges(saved, { ...form, apiKey: '   ' })).toEqual({});
    expect(documentAiChanges(saved, { ...form, apiKey: ' K1 ' })).toEqual({ apiKey: 'K1' });
    expect(documentAiChanges(saved, { ...form, baseUrl: saved.baseUrl + '//' })).toEqual({});
    expect(documentAiChanges(saved, { ...form, baseUrl: '' })).toEqual({ baseUrl: '' });
    expect(documentAiChanges(saved, { ...form, isEnabled: false, importsPerUserPerHour: '12' }))
      .toEqual({ isEnabled: false, importsPerUserPerHour: 12 });
  });

  it('keeps the server\'s rules and sentences', () => {
    expect(normalizeDocumentAiBaseUrl(' https://a/b/// ')).toBe('https://a/b');
    expect(documentAiBaseUrlProblem('')).toBeNull();
    expect(documentAiBaseUrlProblem('https://converter.example.invalid/OConverter')).toBeNull();
    expect(documentAiBaseUrlProblem('http://a/b')).toBe(F.invalid.errors['BaseUrl'][0]);
    expect(documentAiBaseUrlProblem('https://' + 'a'.repeat(F.limits.baseUrlMax))).toBe('The address may be at most 500 characters.');
    expect(documentAiBaseUrlProblem('https://a/b#x')).toBe('The address must not hold a query (?…) or a fragment (#…).');
    expect(documentAiApiKeyProblem('A-b_c.1~')).toBeNull();
    expect(documentAiApiKeyProblem('a'.repeat(F.limits.apiKeyMax + 1))).toBe('The API key may be at most 500 characters.');
    expect(documentAiApiKeyProblem('a\tb')).toBe('The API key may hold only visible ASCII characters, without spaces.');
    expect(documentAiMaxWaitProblem(String(F.limits.maxWaitMin))).toBeNull();
    expect(documentAiMaxWaitProblem(String(F.limits.maxWaitMax))).toBeNull();
    expect(documentAiMaxWaitProblem(String(F.limits.maxWaitMax + 1))).toBe(F.invalid.errors['MaxWaitMinutes'][0]);
    expect(documentAiMaxWaitProblem('7.5')).toBe(F.invalid.errors['MaxWaitMinutes'][0]);
    expect(documentAiImportsProblem(String(F.limits.importsMin))).toBeNull();
    expect(documentAiImportsProblem(String(F.limits.importsMax))).toBeNull();
    expect(documentAiImportsProblem(String(F.limits.importsMin - 1))).toBe('Imports per user per hour must be from 1 to 100.');
  });

  it('checks only the fields a save would send', () => {
    // A saved address the client would refuse is not checked again while unchanged.
    const odd = { ...saved, baseUrl: 'http://legacy/x' };
    expect(documentAiProblems(odd, documentAiFormOf(odd))).toEqual({});
    expect(documentAiProblems(saved, { ...documentAiFormOf(saved), maxWaitMinutes: '' }))
      .toEqual({ maxWaitMinutes: 'The longest wait must be from 5 to 120 minutes.' });
  });

  it('maps the 400\'s PascalCase keys onto the fields', () => {
    expect(documentAiFieldErrors(F.invalid.errors)).toEqual({
      fields: { baseUrl: F.invalid.errors['BaseUrl'][0], maxWaitMinutes: F.invalid.errors['MaxWaitMinutes'][0] },
      other: [],
    });
    expect(documentAiFieldErrors({ '$.maxWaitMinutes': ['x'], Body: ['y'] })).toEqual({ fields: { maxWaitMinutes: 'x' }, other: ['y'] });
    expect(documentAiFieldErrors(null)).toEqual({ fields: {}, other: [] });
  });
});
