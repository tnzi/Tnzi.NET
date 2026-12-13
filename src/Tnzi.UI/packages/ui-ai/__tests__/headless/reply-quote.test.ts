import { describe, expect, it } from 'vitest';
import {
  REPLY_EXCERPT_MAX,
  REPLY_QUOTE_HEADERS,
  isSlashCommandText,
  parseReplyQuote,
  replyExcerpt,
  withReplyQuote,
} from '../../src/headless/reply-quote';
import { en } from '../../src/locales/en';
import { zhCn } from '../../src/locales/zh-cn';

const EN = en.chat.replyQuoteHeader;
const ZH = zhCn.chat.replyQuoteHeader;

describe('replyExcerpt', () => {
  it('takes markdown marks off and keeps the words', () => {
    const text = '# Title\n\nSome **bold**, *em*, `code` and [a link](https://x.y).\n\n- one\n- two\n1. three';
    expect(replyExcerpt(text)).toBe('Title\n\nSome bold, em, code and a link.\n\none\ntwo\nthree');
  });

  it('drops code fences and rules but keeps the code', () => {
    expect(replyExcerpt('Run:\n```bash\nnpm test\n```\n---\nDone')).toBe('Run:\nnpm test\nDone');
  });

  it('drops an older reply quote and keeps what was written', () => {
    const body = withReplyQuote('my answer', { messageId: 'm', author: 'A', excerpt: 'old words' }, EN);
    expect(replyExcerpt(body)).toBe('my answer');
  });

  it('takes the marker off other blockquotes', () => {
    expect(replyExcerpt('> quoted line\nafter')).toBe('quoted line\nafter');
  });

  it('keeps snake_case words intact', () => {
    expect(replyExcerpt('call some_function_name now')).toBe('call some_function_name now');
  });

  it('is at most 500 characters, ending with an ellipsis when cut', () => {
    const excerpt = replyExcerpt('字'.repeat(800));
    expect(Array.from(excerpt)).toHaveLength(REPLY_EXCERPT_MAX);
    expect(excerpt.endsWith('…')).toBe(true);
    expect(replyExcerpt('short')).toBe('short');
  });
});

describe('withReplyQuote', () => {
  const quote = { messageId: 'a1', author: 'Claude', excerpt: 'line one\n\nline two' };

  it('starts the body with the header and the excerpt as quoted lines', () => {
    expect(withReplyQuote('Thanks', quote, EN)).toBe(
      "> Replying to Claude's earlier message:\n> line one\n>\n> line two\n\nThanks",
    );
    expect(withReplyQuote('好', quote, ZH).startsWith('> 回复 Claude 之前的消息：\n> line one')).toBe(true);
  });

  it('leaves slash commands and missing quotes alone', () => {
    expect(withReplyQuote('/compact now', quote, EN)).toBe('/compact now');
    expect(withReplyQuote('hi', null, EN)).toBe('hi');
    expect(withReplyQuote('hi', { ...quote, excerpt: '  ' }, EN)).toBe('hi');
  });

  it('knows a slash command', () => {
    expect(isSlashCommandText('  /team:review x')).toBe(true);
    expect(isSlashCommandText('/ not')).toBe(false);
    expect(isSlashCommandText('a/b')).toBe(false);
  });
});

describe('parseReplyQuote', () => {
  it('reads back both languages', () => {
    const quote = { messageId: 'a1', author: '助手', excerpt: 'a\n\nb' };
    for (const header of [EN, ZH]) {
      expect(parseReplyQuote(withReplyQuote('body\nmore', quote, header))).toEqual({
        author: '助手',
        excerpt: 'a\n\nb',
        body: 'body\nmore',
      });
    }
  });

  it('is null for an ordinary message', () => {
    expect(parseReplyQuote('> just a quote\n\ntext')).toBeNull();
    expect(parseReplyQuote('hello')).toBeNull();
  });

  it('lists every locale header', () => {
    expect(REPLY_QUOTE_HEADERS).toContain(EN);
    expect(REPLY_QUOTE_HEADERS).toContain(ZH);
  });
});
