/**
 * An answer cut off by a restart or a process exit: the renderers say why in plain words, and
 * `TThreadMessage` offers Continue only where the consumer allows it and until the answer was
 * continued. The platform's prompt that continued it shows as a notice, not as the user's words.
 */
import { afterEach, describe, expect, it, vi } from 'vitest';
import { createApp, h, nextTick, type App } from 'vue';

const { default: TThreadMessage } = await import('../../src/components/chat/TThreadMessage.vue');
const { default: TChatMessage } = await import('../../src/components/chat/TChatMessage.vue');
const { en } = await import('../../src/locales/en');

import type { ChatMessage } from '../../src/headless/useChat';

let app: App | null = null;
let host: HTMLElement | null = null;

async function mount(render: () => unknown): Promise<HTMLElement> {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp({ render });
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

function interrupted(cause: string | null, continuedAt: string | null = null): ChatMessage {
  return {
    id: 'a1',
    role: 'assistant',
    content: 'Renamed the tokenizer',
    createdAt: '2026-12-12T10:00:00Z',
    status: 'interrupted',
    interruption: { cause, detail: 'The service stopped.', runId: 'run-1', continuedAt },
  };
}

const continuation: ChatMessage = {
  id: 'u2',
  role: 'user',
  content: 'Continue the previous turn, which was interrupted before it finished.',
  createdAt: '2026-12-12T10:01:00Z',
  status: 'continuation',
};

describe('TThreadMessage on an interrupted answer', () => {
  it.each([
    ['service_restart', en.chat.interruptedByRestart],
    ['process_exited', en.chat.interruptedByProcessExit],
    [null, en.chat.interrupted],
  ])('says why it was cut off (%s) and keeps its words', async (cause, words) => {
    const el = await mount(() => h(TThreadMessage, { message: interrupted(cause) }));
    expect(el.querySelector('[data-interrupted]')?.textContent).toContain(words);
    expect(el.textContent).toContain('Renamed the tokenizer');
    expect(el.querySelector('.t-thread-message__error')).toBeNull();
  });

  it('offers Continue where allowed, and emits it', async () => {
    const onContinue = vi.fn();
    const el = await mount(() => h(TThreadMessage, { message: interrupted('service_restart'), enableContinue: true, onContinue }));
    const button = el.querySelector<HTMLButtonElement>('[data-continue]');
    expect(button?.textContent).toContain(en.chat.continueAnswer);
    button!.click();
    expect(onContinue).toHaveBeenCalledWith('a1');
  });

  it('has no Continue once continued, where not allowed, or read only', async () => {
    for (const props of [
      { message: interrupted('service_restart', '2026-12-12T10:01:00Z'), enableContinue: true },
      { message: interrupted('service_restart') },
      { message: interrupted('service_restart'), enableContinue: true, readonly: true },
    ]) {
      const el = await mount(() => h(TThreadMessage, props));
      expect(el.querySelector('[data-interrupted]')).not.toBeNull();
      expect(el.querySelector('[data-continue]')).toBeNull();
      app?.unmount();
      host?.remove();
    }
  });

  it('shows the continuing prompt as a notice that the message was not sent again', async () => {
    const el = await mount(() => h(TThreadMessage, { message: continuation, enableEdit: true }));
    expect(el.querySelector('[data-continuation]')?.textContent).toContain(en.chat.continuationNotice);
    expect(el.textContent).not.toContain('Continue the previous turn');
    expect(el.querySelector('.t-thread-message__bubble')).toBeNull();
    expect(el.querySelector('[data-message-edit]')).toBeNull();
  });
});

describe('TChatMessage on an interrupted answer', () => {
  it('says why it was cut off, and shows the continuing prompt as a notice', async () => {
    const el = await mount(() => [
      h(TChatMessage, { message: interrupted('process_exited') }),
      h(TChatMessage, { message: continuation }),
    ]);
    expect(el.querySelector('[data-interrupted]')?.textContent).toContain(en.chat.interruptedByProcessExit);
    expect(el.querySelector('[data-continuation]')?.textContent).toContain(en.chat.continuationNotice);
    expect(el.textContent).not.toContain('Continue the previous turn');
  });
});
