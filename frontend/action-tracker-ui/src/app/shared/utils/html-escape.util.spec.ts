import { escapeHtml, html, HtmlFragment } from './html-escape.util';

describe('html-escape.util', () => {
  it('encodes the characters that start markup or end an attribute', () => {
    expect(escapeHtml(`<img src=x onerror="alert('x')">&\``))
      .toBe('&lt;img src=x onerror=&quot;alert(&#39;x&#39;)&quot;&gt;&amp;&#96;');
  });

  it('writes numbers as text and null / undefined as nothing', () => {
    expect(escapeHtml(42)).toBe('42');
    expect(escapeHtml(null)).toBe('');
    expect(escapeHtml(undefined)).toBe('');
  });

  it('html escapes every value but keeps fragments built with html', () => {
    const name = '<script>alert(1)</script>';
    const cell = html`<td>${name}</td>`;
    const row = html`<tr>${cell}${[html`<td>${'a&b'}</td>`, html`<td>${null}</td>`]}</tr>`;
    expect(row).toEqual(jasmine.any(HtmlFragment));
    expect(row.value).toBe('<tr><td>&lt;script&gt;alert(1)&lt;/script&gt;</td><td>a&amp;b</td><td></td></tr>');
  });

  it('a value cannot leave a quoted attribute', () => {
    const colour = '#fff" onmouseover="alert(1)';
    expect(html`<span style="color:${colour}">x</span>`.value)
      .toBe('<span style="color:#fff&quot; onmouseover=&quot;alert(1)">x</span>');
  });

  it('a plain string is escaped even when it looks like markup the page wrote', () => {
    expect(html`${'<b>bold</b>'}`.value).toBe('&lt;b&gt;bold&lt;/b&gt;');
  });
});
