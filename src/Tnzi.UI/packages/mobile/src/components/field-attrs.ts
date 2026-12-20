/**
 * Attributes of a wrapped form field: the row gets `class`, `style` and the
 * listeners, the input element gets the rest. The engine's row component
 * only forwards the attributes it knows to its input, so the rest are
 * written onto the element after each render.
 */

export interface SplitFieldAttrs {
  root: Record<string, unknown>;
  field: Record<string, unknown>;
}

export function splitFieldAttrs(attrs: Readonly<Record<string, unknown>>): SplitFieldAttrs {
  const root: Record<string, unknown> = {};
  const field: Record<string, unknown> = {};
  Object.entries(attrs).forEach(([key, value]) => {
    if (key === 'class' || key === 'style' || /^on[A-Z]/.test(key)) root[key] = value;
    else field[key] = value;
  });
  return { root, field };
}

/**
 * HTML boolean attributes: present means on, so `false` removes them. Every
 * other attribute takes `false` as the text "false", as Vue writes it
 * (`:spellcheck="false"`, `:aria-expanded="false"`, `autocorrect`).
 */
const BOOLEAN_ATTRS = new Set([
  'allowfullscreen', 'async', 'autofocus', 'autoplay', 'checked', 'controls', 'default', 'defer', 'disabled',
  'formnovalidate', 'hidden', 'inert', 'ismap', 'itemscope', 'loop', 'multiple', 'muted', 'nomodule',
  'novalidate', 'open', 'playsinline', 'readonly', 'required', 'reversed', 'selected',
]);

/**
 * Write `attrs` onto `el`, removing what an earlier call wrote and is gone
 * now. Returns the names written (pass them to the next call). `null` and
 * `undefined` remove the attribute, and so does `false` on a boolean
 * attribute (`required`, `readonly`...); elsewhere `false` is written as
 * "false". `true` writes a boolean attribute empty, others as "true".
 */
export function syncElementAttrs(el: Element | null, attrs: Readonly<Record<string, unknown>>, previous: readonly string[]): string[] {
  if (!el) return [...previous];
  const written: string[] = [];
  Object.entries(attrs).forEach(([key, value]) => {
    const boolean = BOOLEAN_ATTRS.has(key.toLowerCase());
    if (value === null || value === undefined || (value === false && boolean)) {
      el.removeAttribute(key);
      return;
    }
    const text = value === true ? (boolean ? '' : 'true') : String(value);
    if (el.getAttribute(key) !== text) el.setAttribute(key, text);
    written.push(key);
  });
  previous.filter(key => !written.includes(key)).forEach(key => el.removeAttribute(key));
  return written;
}
