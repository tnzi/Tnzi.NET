/**
 * The action rows under messages (docs/design/ui-ai-design-system.md, decision 33):
 * under a question the relative time, Retry, Edit and Copy; under an answer Copy, Read
 * aloud (only when the app gave the conversation a voice), Like, Dislike, Regenerate and
 * the relative time. Every button is named and has a tooltip; the last answer is marked
 * so its row stays in view. Visibility itself is CSS (hover, focus, `is-last`,
 * `is-revealed`), checked here as declared rules since happy-dom does no layout.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, type App } from 'vue';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

const { default: TThreadMessage } = await import('../../src/components/chat/TThreadMessage.vue');
const { provideReadAloud } = await import('../../src/headless/read-aloud');
const { en } = await import('../../src/locales/en');

import type { ChatMessage } from '../../src/headless/useChat';
import type { TtsAdapter } from '../../src/headless/read-aloud';

let app: App | null = null;
let host: HTMLElement | null = null;

async function mount(render: () => unknown, setup?: () => void): Promise<HTMLElement> {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(defineComponent({ setup() { setup?.(); return render; } }));
  app.mount(host);
  for (let i = 0; i < 3; i += 1) await nextTick();
  return host;
}

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
});

const question: ChatMessage = { id: 'u1', role: 'user', content: 'Which plan?', createdAt: '2026-11-23T10:27:00Z' };
const answer: ChatMessage = { id: 'a1', role: 'assistant', content: 'The **Team** plan.', createdAt: '2026-11-23T10:28:00Z', status: 'done' };

const labels = (el: Element) => [...el.querySelectorAll('button')].map((b) => b.getAttribute('aria-label'));

describe('the action row under a question', () => {
  it('has the time, then Retry, Edit and Copy, each with a tooltip', async () => {
    const el = await mount(() => h(TThreadMessage, { message: question, enableEdit: true, enableRetry: true }));
    const row = el.querySelector('.t-thread-message__actions--user')!;
    expect(row.firstElementChild!.tagName).toBe('TIME');
    expect(row.querySelector('time')!.getAttribute('datetime')).toBe('2026-11-23T10:27:00.000Z');
    expect(labels(row)).toEqual([en.common.retry, en.chat.editMessage, en.chat.copy]);
  });

  it('asks for the answer again with Retry and copies with Copy', async () => {
    const onRetry = vi.fn();
    const onCopy = vi.fn();
    const el = await mount(() => h(TThreadMessage, { message: question, enableRetry: true, onRetry, onCopy }));
    el.querySelector<HTMLButtonElement>('[data-message-retry]')!.click();
    el.querySelector<HTMLButtonElement>('[data-message-copy]')!.click();
    expect(onRetry).toHaveBeenCalledWith('u1');
    expect(onCopy).toHaveBeenCalledWith('u1');
  });

  it('has no Retry unless asked, and no time when showTime is off', async () => {
    const el = await mount(() => h(TThreadMessage, { message: question, showTime: false }));
    const row = el.querySelector('.t-thread-message__actions--user')!;
    expect(row.querySelector('time')).toBeNull();
    expect(labels(row)).toEqual([en.chat.copy]);
  });
});

describe('the action row under an answer', () => {
  it('has Copy, Like, Dislike, Regenerate and the time, without a voice', async () => {
    const el = await mount(() => h(TThreadMessage, { message: answer }));
    const row = el.querySelector('.t-thread-message__actions')!;
    expect(labels(row)).toEqual([en.chat.copy, en.chat.like, en.chat.dislike, en.chat.regenerate]);
    expect(row.lastElementChild!.tagName).toBe('TIME');
  });

  it('adds Read aloud when the app gave a voice, and reads the answer as plain words', async () => {
    const speak = vi.fn<TtsAdapter['speak']>(() => new Promise(() => undefined));
    const el = await mount(() => h(TThreadMessage, { message: answer, lang: 'en' }), () => provideReadAloud({ speak }));
    const row = el.querySelector('.t-thread-message__actions')!;
    expect(labels(row)).toEqual([en.chat.copy, en.chat.readAloud, en.chat.like, en.chat.dislike, en.chat.regenerate]);
    const button = el.querySelector<HTMLButtonElement>('[data-message-read-aloud]')!;
    button.click();
    await nextTick();
    expect(speak).toHaveBeenCalledWith('The Team plan.', expect.objectContaining({ lang: 'en' }));
    expect(button.getAttribute('aria-pressed')).toBe('true');
    expect(button.getAttribute('aria-label')).toBe(en.chat.stopReading);
    button.click();
    await nextTick();
    expect(button.getAttribute('aria-pressed')).toBe('false');
  });

  it('marks the last answer so its row stays in view', async () => {
    const el = await mount(() => [h(TThreadMessage, { message: answer, last: true })]);
    expect(el.querySelector('.t-thread-message')!.classList.contains('is-last')).toBe(true);
  });
});

describe('when the rows show (declared rules)', () => {
  const sfc = readFileSync(resolve(__dirname, '../../src/components/chat/TThreadMessage.vue'), 'utf8');
  const css = (/<style scoped>([\s\S]*?)<\/style>/.exec(sfc)?.[1] ?? '').replace(/\/\*[\s\S]*?\*\//g, '');
  const rule = (selector: string) => {
    const match = [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)].find((m) => m[1]!.split(',').map((s) => s.trim()).includes(selector));
    return match?.[2] ?? '';
  };

  it('hides the row at rest and fades it out in 60ms', () => {
    expect(rule('.t-thread-message__actions')).toMatch(/opacity: 0;/);
    expect(rule('.t-thread-message__actions')).toMatch(/transition: opacity var\(--tnzi-ai-duration-instant\)/);
  });

  it('shows it on hover after 100ms (120ms, snap), on keyboard focus, for the last answer and a tapped message', () => {
    for (const selector of [
      '.t-thread-message:hover .t-thread-message__actions',
      '.t-thread-message:has(:focus-visible) .t-thread-message__actions',
      '.t-thread-message.is-last .t-thread-message__actions',
      '.t-thread-message.is-revealed .t-thread-message__actions',
    ]) {
      expect(rule(selector), selector).toMatch(/opacity: 1;/);
    }
    expect(css).toMatch(/\.t-thread-message:hover \.t-thread-message__actions \{\s*transition: opacity var\(--tnzi-ai-duration-fast\) var\(--tnzi-ai-easing-snap\) 100ms;/);
  });

  it('draws 24px buttons that change colour on hover, with no fill', () => {
    expect(rule('.t-thread-message__action')).toMatch(/width: var\(--tnzi-ai-message-action-size, 24px\);/);
    expect(rule('.t-thread-message__action:hover:not(:disabled)')).toBe('\n  color: var(--tnzi-ai-text);\n');
  });

  it('draws the question as a grey bubble, 85% wide at most, no border', () => {
    const bubble = rule('.t-thread-message__bubble--user');
    expect(bubble).toMatch(/background: var\(--tnzi-ai-fill-bubble\);/);
    expect(bubble).toMatch(/max-width: var\(--tnzi-ai-message-bubble-max-width, 85%\);/);
    expect(bubble).not.toMatch(/border:/);
  });
});
