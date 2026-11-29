import { Comment, Fragment, Text, createTextVNode, h, isVNode, type VNode } from 'vue';

/**
 * Lays out the content of a `TSettingRow` label so it reads as a sentence.
 *
 * A label is often a name followed by an info tip or a tag:
 * `{{ name }}<TInfoTip text="..." />`. In a flex line the bare text is one
 * anonymous item, so a long name took the whole line and the tip wrapped
 * alone under it. Here, from the first piece of text on, the content is one
 * inline-flow item (`t-setting-row__label-text`): the text wraps word by
 * word and the elements after it flow with it. The text's last character and
 * the elements that end the label are joined in a span that does not wrap
 * (`t-setting-row__label-keep`), so the tip always stays beside the last
 * word. Only one character is taken: an inline box boundary is not a break
 * opportunity, so an English word still moves as a whole, and Chinese text
 * still breaks between any two characters before it.
 *
 * Elements before the first text (a link button with tags after it) stay
 * items of the flex line, as before. Each element in the inline flow is
 * wrapped in a span of the label's own (`t-setting-row__label-item`) that gives
 * it the gap the flex line would and centres it on the text: a class put on a
 * component's node may not reach its root (`TPopover` passes its attributes to
 * the panel). Whitespace next to an element is dropped, since that gap
 * replaces it.
 */
export const LABEL_TEXT_CLASS = 't-setting-row__label-text';
export const LABEL_KEEP_CLASS = 't-setting-row__label-keep';
export const LABEL_ITEM_CLASS = 't-setting-row__label-item';

type Piece = { kind: 'text'; text: string } | { kind: 'element'; node: VNode };

/** The label's pieces in order: fragments opened, comments (`v-if` placeholders) dropped. */
function piecesOf(nodes: readonly unknown[]): Piece[] {
  return nodes.flatMap((node): Piece[] => {
    if (node == null || typeof node === 'boolean') return [];
    if (typeof node === 'string' || typeof node === 'number') return [{ kind: 'text', text: String(node) }];
    if (Array.isArray(node)) return piecesOf(node);
    if (!isVNode(node) || node.type === Comment) return [];
    if (node.type === Text) return [{ kind: 'text', text: String(node.children ?? '') }];
    if (node.type === Fragment) return Array.isArray(node.children) ? piecesOf(node.children) : [];
    return [{ kind: 'element', node }];
  });
}

/** Trims text where it meets an element and drops what is left empty. */
function trimAroundElements(pieces: readonly Piece[]): Piece[] {
  return pieces
    .map((piece, i): Piece => {
      if (piece.kind !== 'text') return piece;
      let text = piece.text;
      if (pieces[i - 1]?.kind === 'element') text = text.trimStart();
      if (pieces[i + 1]?.kind === 'element') text = text.trimEnd();
      return { kind: 'text', text };
    })
    .filter((piece) => piece.kind === 'element' || piece.text.length > 0);
}

/** The text split before its last character (a whole grapheme: an emoji, a letter with its accent). */
function splitLastCharacter(text: string): [string, string] {
  const characters =
    typeof Intl.Segmenter === 'function'
      ? Array.from(new Intl.Segmenter(undefined, { granularity: 'grapheme' }).segment(text), (s) => s.segment)
      : Array.from(text);
  const last = characters.pop() ?? '';
  return [characters.join(''), last];
}

/** A piece as an item of the flex line: text as it is, an element untouched. */
function asFlexItem(piece: Piece): VNode {
  return piece.kind === 'text' ? createTextVNode(piece.text) : piece.node;
}

/** A piece in the inline flow: an element inside an item span. */
function inFlow(piece: Piece): VNode {
  return piece.kind === 'text' ? createTextVNode(piece.text) : h('span', { class: LABEL_ITEM_CLASS }, [piece.node]);
}

/**
 * The label's content arranged as described above. `nodes` is what the `label`
 * slot rendered (or the `label` prop as text); `tip`, when given, is placed at
 * the end, as if it were written last in the slot.
 */
export function arrangeSettingRowLabel(nodes: readonly unknown[], tip?: VNode | null): VNode[] {
  const pieces = trimAroundElements([...piecesOf(nodes), ...(tip ? [{ kind: 'element' as const, node: tip }] : [])]);
  const firstText = pieces.findIndex((piece) => piece.kind === 'text');
  if (firstText < 0) return pieces.map(asFlexItem);

  const lastText = pieces.length - 1 - [...pieces].reverse().findIndex((piece) => piece.kind === 'text');
  const leading = pieces.slice(0, firstText).map(asFlexItem);
  const middle = pieces.slice(firstText, lastText).map(inFlow);
  const trailing = pieces.slice(lastText + 1);

  const last = pieces[lastText] as Extract<Piece, { kind: 'text' }>;
  const flow =
    trailing.length === 0
      ? [...middle, createTextVNode(last.text)]
      : (() => {
          const [head, tail] = splitLastCharacter(last.text);
          const keep = h('span', { class: LABEL_KEEP_CLASS }, [createTextVNode(tail), ...trailing.map(inFlow)]);
          return [...middle, ...(head ? [createTextVNode(head)] : []), keep];
        })();
  return [...leading, h('span', { class: LABEL_TEXT_CLASS }, flow)];
}
