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
 * Write `attrs` onto `el`, removing what an earlier call wrote and is gone
 * now. Returns the names written (pass them to the next call). `false`,
 * `null` and `undefined` remove the attribute; `true` writes it empty.
 */
export function syncElementAttrs(el: Element | null, attrs: Readonly<Record<string, unknown>>, previous: readonly string[]): string[] {
  if (!el) return [...previous];
  const written: string[] = [];
  Object.entries(attrs).forEach(([key, value]) => {
    if (value === false || value === null || value === undefined) {
      el.removeAttribute(key);
      return;
    }
    const text = value === true ? '' : String(value);
    if (el.getAttribute(key) !== text) el.setAttribute(key, text);
    written.push(key);
  });
  previous.filter(key => !written.includes(key)).forEach(key => el.removeAttribute(key));
  return written;
}
