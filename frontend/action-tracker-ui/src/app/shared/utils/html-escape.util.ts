/**
 * HTML written by hand (the My Actions print page) — every value is escaped.
 *
 * `html` is a tagged template: each `${value}` is HTML-encoded unless it is
 * itself the result of `html` (a fragment built the same way). Arrays are
 * joined, null and undefined write nothing. So a page built only with `html`
 * cannot carry markup from data: a title such as `<img onerror=…>` prints as
 * that text. Attribute values must be quoted in the template (`style="${x}"`);
 * quotes are encoded too.
 */
export class HtmlFragment {
  constructor(readonly value: string) {}
  toString(): string { return this.value; }
}

const ENTITIES: Record<string, string> = {
  '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;', '`': '&#96;',
};

/** Encodes a value as HTML text (also safe inside a quoted attribute). */
export function escapeHtml(value: unknown): string {
  return String(value ?? '').replace(/[&<>"'`]/g, c => ENTITIES[c]);
}

function render(value: unknown): string {
  if (value instanceof HtmlFragment) return value.value;
  if (Array.isArray(value)) return value.map(render).join('');
  if (value === null || value === undefined) return '';
  return escapeHtml(value);
}

export function html(strings: TemplateStringsArray, ...values: unknown[]): HtmlFragment {
  let out = strings[0];
  values.forEach((value, i) => { out += render(value) + strings[i + 1]; });
  return new HtmlFragment(out);
}
