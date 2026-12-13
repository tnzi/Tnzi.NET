/**
 * Replying to an earlier message: the excerpt the quote carries, the body the agent receives, and
 * reading such a body back for display.
 *
 * A reply is plain text at the start of the message, so it reaches any agent (and any CLI) as it is:
 *
 * ```
 * > Replying to Claude's earlier message:
 * > the excerpt, line by line
 *
 * what the user typed
 * ```
 *
 * The header is the current locale's (`chat.replyQuoteHeader`); `parseReplyQuote` recognises every
 * header in {@link REPLY_QUOTE_HEADERS}, so a conversation written in one language still reads in the
 * other. The excerpt has no code fences, markdown marks or older quotes, and at most
 * {@link REPLY_EXCERPT_MAX} characters.
 */

/** The longest excerpt a quote carries, in characters (an ellipsis included). */
export const REPLY_EXCERPT_MAX = 500;

/** Every header a reply may start with; `{author}` is whose message is quoted. The locales' `chat.replyQuoteHeader` are among them. */
export const REPLY_QUOTE_HEADERS: readonly string[] = [
  "Replying to {author}'s earlier message:",
  '回复 {author} 之前的消息：',
];

/** A message chosen to reply to, held by the page until it is sent or cancelled. */
export interface ReplyQuote {
  /** The quoted message's id (to scroll back to it). */
  readonly messageId: string;
  /** Whose message it is, as the header names them. */
  readonly author: string;
  /** `replyExcerpt` of the message's text. */
  readonly excerpt: string;
}

/** A body that starts with a reply quote, split. */
export interface ParsedReplyQuote {
  readonly author: string;
  readonly excerpt: string;
  /** What the user wrote after the quote. */
  readonly body: string;
}

const FENCE = /^\s*(```|~~~)/;
const HR = /^\s*([-*_])(\s*\1){2,}\s*$/;

/** A line of markdown with its marks taken off (headings, list and quote markers, emphasis, links, inline code). */
function plainLine(line: string): string {
  return line
    .replace(/^\s{0,3}#{1,6}\s+/, '')
    .replace(/^\s*(?:>\s?)+/, '')
    .replace(/^\s*(?:[-*+]|\d+[.)])\s+(?:\[[ xX]\]\s+)?/, '')
    .replace(/!\[([^\]]*)\]\([^)]*\)/g, '$1')
    .replace(/\[([^\]]+)\]\([^)]*\)/g, '$1')
    .replace(/`+([^`]*)`+/g, '$1')
    .replace(/(\*\*|__)(?=\S)([\s\S]*?\S)\1/g, '$2')
    .replace(/(^|[^\w*])\*(?=\S)([^*]*?\S)\*(?!\w)/g, '$1$2')
    .replace(/(^|[^\w])_(?=\S)([^_]*?\S)_(?![\w])/g, '$1$2')
    .replace(/~~(?=\S)([\s\S]*?\S)~~/g, '$1');
}

/** Cuts `text` to at most `max` characters (code points), ending with an ellipsis when cut. */
function cut(text: string, max: number): string {
  const chars = Array.from(text);
  if (chars.length <= max) return text;
  return `${chars.slice(0, Math.max(0, max - 1)).join('').trimEnd()}…`;
}

/**
 * The excerpt a quote carries of `content`: a leading reply quote dropped (a reply to a reply quotes
 * only what was written), code fences and horizontal rules removed (the code itself stays), markdown
 * marks taken off, blank runs folded to one, at most `max` characters.
 */
export function replyExcerpt(content: string, max = REPLY_EXCERPT_MAX): string {
  const own = parseReplyQuote(content)?.body ?? content;
  const lines: string[] = [];
  for (const raw of own.replace(/\r\n?/g, '\n').split('\n')) {
    if (FENCE.test(raw) || HR.test(raw)) continue;
    const line = plainLine(raw).trimEnd();
    if (line === '' && (lines.length === 0 || lines[lines.length - 1] === '')) continue;
    lines.push(line);
  }
  while (lines.length > 0 && lines[lines.length - 1] === '') lines.pop();
  return cut(lines.join('\n'), max);
}

/** The text is a slash command (`/name ...`): it goes to the agent as it is, without a quote. */
export function isSlashCommandText(text: string): boolean {
  return /^\/\S/.test(text.trimStart());
}

/** `header` with `{author}` filled in. */
function fillHeader(header: string, author: string): string {
  return header.replace('{author}', author);
}

/**
 * The body the agent receives: the quote (`> ` + the header, then the excerpt line by line), a blank
 * line, then `text`. A slash command, or a quote with no excerpt, leaves `text` as it is.
 * `header` is the locale's `chat.replyQuoteHeader`.
 */
export function withReplyQuote(text: string, quote: ReplyQuote | null | undefined, header: string): string {
  if (!quote || isSlashCommandText(text)) return text;
  const excerpt = quote.excerpt.trim();
  if (!excerpt) return text;
  const quoted = excerpt.split('\n').map((line) => (line ? `> ${line}` : '>'));
  return [`> ${fillHeader(header, quote.author)}`, ...quoted, '', text].join('\n');
}

function escapeRegExp(text: string): string {
  return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

const HEADER_PATTERNS: readonly RegExp[] = REPLY_QUOTE_HEADERS.map((header) => {
  const [before, after] = header.split('{author}');
  return new RegExp(`^> ${escapeRegExp(before ?? '')}(.+?)${escapeRegExp(after ?? '')}$`);
});

/** A message body that starts with a reply quote, split into the quote and what follows; null otherwise. */
export function parseReplyQuote(content: string): ParsedReplyQuote | null {
  const lines = content.replace(/\r\n?/g, '\n').split('\n');
  const first = lines[0] ?? '';
  let author: string | null = null;
  for (const pattern of HEADER_PATTERNS) {
    const match = pattern.exec(first);
    if (match) {
      author = match[1]!;
      break;
    }
  }
  if (author === null) return null;
  let index = 1;
  const excerpt: string[] = [];
  while (index < lines.length && lines[index]!.startsWith('>')) {
    excerpt.push(lines[index]!.replace(/^> ?/, ''));
    index += 1;
  }
  if (index < lines.length && lines[index] === '') index += 1;
  return { author, excerpt: excerpt.join('\n'), body: lines.slice(index).join('\n') };
}
