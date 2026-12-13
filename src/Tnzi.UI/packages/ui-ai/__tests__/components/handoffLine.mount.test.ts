/**
 * A turn that moved to another external CLI (`message.handoff`, from the `handoff` stream event): one quiet line above
 * that turn's answer, the server's own words, or "Switched from {from} to {to}" when it gave none.
 */
import { afterEach, describe, expect, it } from 'vitest';
import { createApp, defineComponent, h, nextTick, type App } from 'vue';
import { handoffLine, type ChatMessage } from '../../src/headless/useChat';
import { en } from '../../src/locales/en';
import { zhCn } from '../../src/locales/zh-cn';

const { default: TThreadMessage } = await import('../../src/components/chat/TThreadMessage.vue');

let app: App | null = null;
let host: HTMLElement | null = null;

async function mount(message: ChatMessage): Promise<HTMLElement> {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(defineComponent({ setup: () => () => h(TThreadMessage, { message }) }));
  app.mount(host);
  for (let i = 0; i < 3; i += 1) await nextTick();
  return host;
}

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
});

const reply = (over: Partial<ChatMessage> = {}): ChatMessage => ({
  id: 'a1',
  role: 'assistant',
  content: 'Picking up from here.',
  timestamp: new Date('2026-12-12T09:00:00Z'),
  status: 'done',
  ...over,
} as ChatMessage);

describe('handoffLine', () => {
  it('takes the server’s line, else names the two CLIs, else says nothing', () => {
    expect(handoffLine({ text: '  Switched, handed over 2 turns.  ', fromProviderName: 'A', toProviderName: 'B' }, en.chat.handoffFallback))
      .toBe('Switched, handed over 2 turns.');
    expect(handoffLine({ fromProviderName: 'Claude Code', toProviderName: 'Codex' }, en.chat.handoffFallback))
      .toBe('Switched from Claude Code to Codex');
    expect(handoffLine({ fromProviderName: 'Claude Code', toProviderName: 'Codex' }, zhCn.chat.handoffFallback))
      .toBe('已从 Claude Code 换到 Codex');
    expect(handoffLine({ fromProviderName: 'Claude Code' }, en.chat.handoffFallback)).toBe('');
    expect(handoffLine(null, en.chat.handoffFallback)).toBe('');
  });
});

describe('TThreadMessage', () => {
  it('draws the handoff as a note above the answer', async () => {
    const el = await mount(reply({ handoff: { text: 'Switched from Claude Code to Codex, handed over the last 4 turn(s).' } }));
    const note = el.querySelector('[data-handoff]')!;
    expect(note.getAttribute('role')).toBe('note');
    expect(note.textContent?.trim()).toBe('Switched from Claude Code to Codex, handed over the last 4 turn(s).');
    /* First in the turn's answer: before anything the answer shows. */
    const message = el.querySelector('.t-thread-message')!;
    expect(message.firstElementChild).toBe(note);
  });

  it('draws nothing without a handoff, or on a user message', async () => {
    const el = await mount(reply());
    expect(el.querySelector('[data-handoff]')).toBeNull();
    app?.unmount();
    host?.remove();
    const user = await mount({ ...reply({ role: 'user', content: 'go on' }), handoff: { text: 'x' } } as ChatMessage);
    expect(user.querySelector('[data-handoff]')).toBeNull();
  });
});

describe('notices', () => {
  it('draws each of the application’s lines as a note before the message, on a user message too', async () => {
    const el = await mount({
      ...reply({ role: 'user', content: 'go on' }),
      notices: [{ text: ' Switched from account A to account B and continued ' }, { text: '  ' }, { text: 'Second line' }],
    } as ChatMessage);
    const notes = [...el.querySelectorAll('[data-notice]')];
    expect(notes.map((n) => n.textContent?.trim())).toEqual(['Switched from account A to account B and continued', 'Second line']);
    expect(notes[0].getAttribute('role')).toBe('note');
    expect(el.querySelector('.t-thread-message')!.firstElementChild).toBe(notes[0]);
  });

  it('draws them before the handoff line of an answer', async () => {
    const el = await mount(reply({ notices: [{ text: 'Notice' }], handoff: { text: 'Handoff' } }));
    const lines = [...el.querySelectorAll('[data-notice], [data-handoff]')].map((n) => n.textContent?.trim());
    expect(lines).toEqual(['Notice', 'Handoff']);
  });
});
