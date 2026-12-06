/**
 * PostCSS plugin: keep Framework7's element-level styles inside the shell.
 *
 * Framework7's stylesheet resets plain elements for the whole document:
 * `a { color: var(--f7-theme-color) }`, `button { width: 100%; appearance: none }`,
 * `input[type='text'] { border: none; background: none; ... }`, `p { margin }`,
 * `body { overflow: hidden; background: #fff }`. In an app that also renders
 * its own web controls (a sign-in page outside the shell, a control reused
 * from a desktop package inside a page) those resets break them.
 *
 * This plugin rewrites, in the Framework7 files only:
 *
 * - selectors whose subject is `html` / `body` are dropped (the shell root
 *   carries what it needs from them; see `src/engine/shell.css`);
 * - selectors that start with a bare element (`a`, `input[type='text']`,
 *   `button`, `*`, ...) after any document-level theme classes (`.ios`,
 *   `.dark`, ...) are scoped to the Framework7 root, and skip anything inside
 *   a `.tnzi-mobile-native` island.
 *
 * Both additions sit in `:where()`, so the rules keep Framework7's original
 * specificity: a consumer's class still beats a reset exactly as before.
 * Rules scoped by a class (`.list input`, `.button`) are already confined to
 * Framework7's own markup and are left alone.
 */

export const ROOT_SCOPE = ':where(.framework7-root)';
export const NATIVE_ISLAND_CLASS = 'tnzi-mobile-native';
const NATIVE_EXCLUSION = `:where(:not(.${NATIVE_ISLAND_CLASS}, .${NATIVE_ISLAND_CLASS} *))`;

/** Classes Framework7 (or the theme owner) puts on `<html>`. */
const DOCUMENT_CLASS = /^(ios|md|dark|light|device-[\w-]+|with-[\w-]+|ios-translucent-[\w-]+)$/;

/** Split a selector into compounds and the combinators between them. */
export function splitCompounds(selector) {
  const parts = [];
  let current = '';
  let depth = 0;
  let pendingCombinator = null;
  const flush = () => {
    if (current) {
      parts.push({ combinator: pendingCombinator, compound: current });
      current = '';
      pendingCombinator = null;
    }
  };
  for (let i = 0; i < selector.length; i += 1) {
    const ch = selector[i];
    if (ch === '(' || ch === '[') depth += 1;
    if (ch === ')' || ch === ']') depth -= 1;
    if (depth === 0 && (ch === ' ' || ch === '>' || ch === '+' || ch === '~')) {
      flush();
      if (ch !== ' ') pendingCombinator = ch;
      else if (!pendingCombinator) pendingCombinator = ' ';
      continue;
    }
    current += ch;
  }
  flush();
  return parts;
}

/** `html`, `:root`, `body`, or a compound made only of document-level classes. */
function isDocumentCompound(compound) {
  if (/^(html|:root|body)(?![a-z-])/.test(compound)) {
    // Pseudo-class arguments (`html:has(.sheet-modal-push-in)`) describe the
    // document's state, not another element: only the compound's own classes count.
    const rest = compound.replace(/^(html|:root|body)/, '').replace(/\([^)]*\)/g, '()');
    return rest === '' || rest.split('.').filter(Boolean).every(c => DOCUMENT_CLASS.test(c) || c.startsWith(':'));
  }
  if (!compound.startsWith('.')) return false;
  return compound.split('.').filter(Boolean).every(c => DOCUMENT_CLASS.test(c));
}

/** A type selector or `*` with no class or id: matches elements anywhere. */
function isBareElementCompound(compound) {
  if (!/^([a-z][a-z0-9-]*|\*)/i.test(compound)) return false;
  const withoutBrackets = compound.replace(/\[[^\]]*\]/g, '').replace(/\([^)]*\)/g, '');
  return !/[.#]/.test(withoutBrackets);
}

function excludeNativeIslands(compound) {
  const pseudoElement = compound.indexOf('::');
  if (pseudoElement < 0) return compound + NATIVE_EXCLUSION;
  return compound.slice(0, pseudoElement) + NATIVE_EXCLUSION + compound.slice(pseudoElement);
}

function join(parts) {
  return parts
    .map((p, i) => (i === 0 ? p.compound : `${p.combinator === ' ' ? ' ' : ` ${p.combinator} `}${p.compound}`))
    .join('');
}

/**
 * Rewrite one selector. Returns `null` when the selector targets the
 * document itself and is dropped, or the selector (unchanged or scoped).
 */
export function scopeSelector(selector) {
  const parts = splitCompounds(selector.trim());
  let lead = 0;
  while (lead < parts.length && isDocumentCompound(parts[lead].compound)) lead += 1;
  const rest = parts.slice(lead);
  const docParts = parts.slice(0, lead);
  if (rest.length === 0) {
    // `:root`, `.ios`, `.dark`, `.ios .dark`: theme variables, kept.
    // `html`, `body`, `.dark body`, `html.device-full-viewport`: the document
    // itself, which the shell does not own; dropped.
    const subject = docParts[docParts.length - 1]?.compound ?? '';
    return /^(html|body)/.test(subject) ? null : selector.trim();
  }
  // `html ...` / `body ...` targeting their own children outside the root
  // (`body > .x`) never apply to the shell's markup either way.
  if (docParts.some(p => /^body/.test(p.compound)) && rest.length > 0 && rest[0].combinator === '>') return null;
  const first = rest[0];
  if (!first || !isBareElementCompound(first.compound)) return selector.trim();
  const scopedRest = rest.map((p, i) =>
    i === rest.length - 1 ? { ...p, compound: excludeNativeIslands(p.compound) } : p,
  );
  const lead$ = docParts.filter(p => !/^body/.test(p.compound));
  const scoped = [...lead$, { combinator: ' ', compound: ROOT_SCOPE }, { ...scopedRest[0], combinator: ' ' }, ...scopedRest.slice(1)];
  return join(scoped);
}

/** Does this CSS file belong to the engine (Framework7)? */
function isEngineFile(file) {
  return typeof file === 'string' && /[\\/]framework7[\\/]/.test(file);
}

export default function scopeEngineCss(options = {}) {
  const matches = options.include ?? isEngineFile;
  return {
    postcssPlugin: 'tnzi-mobile-scope-engine-css',
    Once(root) {
      if (!matches(root.source?.input?.file)) return;
      root.walkRules(rule => {
        // Keyframe steps (`from`, `50%`) are not selectors.
        if (rule.parent && rule.parent.type === 'atrule' && /keyframes$/i.test(rule.parent.name)) return;
        const next = [...new Set(rule.selectors.map(scopeSelector).filter(s => s !== null))];
        if (next.length === 0) rule.remove();
        else rule.selectors = next;
      });
    },
  };
}
scopeEngineCss.postcss = true;
