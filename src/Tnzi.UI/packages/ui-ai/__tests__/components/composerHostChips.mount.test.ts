/**
 * A host's own items in the composer's attachment strip (`TThreadComposer`
 * `#attachments`, `TLandingPage` `#composer-attachments`, `TChatApp`
 * `#composer-attachments` on both composers), drawn with `TComposerChip`:
 *
 * - the chip shows a name, a quieter detail, an icon or a thumbnail and a
 *   remove button named after the item, and emits `remove`;
 * - the slot renders inside the box, in the same strip as the file chips and
 *   before them, and the file chips are the same component;
 * - the strip is there with only the host's items, and an empty one is not drawn;
 * - `extraAttachmentCount` makes the items content: send with nothing else, the
 *   queue rules for attachments;
 * - removing a chip puts the focus in the text box.
 */
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, type App, type Component } from 'vue';
import type { ChatMessage } from '../../src/headless/useChat';

const { default: TThreadComposer } = await import('../../src/components/chat/TThreadComposer.vue');
const { default: TComposerChip } = await import('../../src/components/chat/TComposerChip.vue');
const { default: TChatApp } = await import('../../src/components/chat/TChatApp.vue');
const { en } = await import('../../src/locales/en');

let app: App | null = null;
let host: HTMLElement | null = null;

function mount(component: Component, props: () => Record<string, unknown>, slots?: Record<string, (props?: any) => unknown>): HTMLElement {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(defineComponent({ setup: () => () => h(component, props(), slots) }));
  app.mount(host);
  return host;
}

async function settle(): Promise<void> {
  for (let i = 0; i < 6; i += 1) {
    await Promise.resolve();
    await nextTick();
  }
}

const primary = (el: HTMLElement) =>
  el.querySelector('.t-thread-composer__send:not(.t-thread-composer__side-stop)') as HTMLButtonElement;
const enter = () => new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });

beforeEach(() => {
  globalThis.URL.createObjectURL = vi.fn(() => 'blob:mock');
  globalThis.URL.revokeObjectURL = vi.fn();
});

afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  document.body.innerHTML = '';
});

const report = () => h(TComposerChip, { class: 'host-chip', name: 'Feedback #42', detail: 'Report', icon: 'lucide:message-square' });

describe('TComposerChip', () => {
  it('shows the name, the detail, an icon and a remove button named after the item', async () => {
    const remove = vi.fn();
    const el = mount(TComposerChip, () => ({ name: 'Feedback #42', detail: 'Report', onRemove: remove }));
    await settle();
    const chip = el.querySelector('.t-composer-chip') as HTMLElement;
    expect(chip.querySelector('.t-composer-chip__name')?.textContent).toBe('Feedback #42');
    expect(chip.querySelector('.t-composer-chip__detail')?.textContent).toBe('Report');
    expect(chip.querySelector('.t-composer-chip__icon')).not.toBeNull();
    expect(chip.title).toBe('Feedback #42 · Report');
    const x = chip.querySelector('.t-composer-chip__remove') as HTMLButtonElement;
    expect(x.type).toBe('button');
    expect(x.getAttribute('aria-label')).toBe(`${en.composer.removeAttachment}: Feedback #42`);
    x.click();
    expect(remove).toHaveBeenCalledTimes(1);
  });

  it('shows a thumbnail in place of the icon, and no button when not removable', async () => {
    const el = mount(TComposerChip, () => ({ name: 'shot.png', image: 'blob:x', removable: false }));
    await settle();
    const img = el.querySelector('.t-composer-chip__img') as HTMLImageElement;
    expect(img.getAttribute('src')).toBe('blob:x');
    expect(img.alt).toBe('shot.png');
    expect(el.querySelector('.t-composer-chip__icon')).toBeNull();
    expect(el.querySelector('.t-composer-chip__remove')).toBeNull();
    expect(el.querySelector('.t-composer-chip__detail')).toBeNull();
  });

  it('takes a remove label of its own and an #icon slot', async () => {
    const el = mount(TComposerChip, () => ({ name: 'Mail', removeLabel: 'Drop mail' }), {
      icon: () => h('span', { class: 'avatar' }),
    });
    await settle();
    expect(el.querySelector('.avatar')).not.toBeNull();
    expect(el.querySelector('.t-composer-chip__icon')).toBeNull();
    expect(el.querySelector('.t-composer-chip__remove')?.getAttribute('aria-label')).toBe('Drop mail');
  });
});

describe('TThreadComposer #attachments', () => {
  it('renders inside the box, in the strip, before the file chips', async () => {
    const composer = ref<{ addAttachments: (f: File[]) => unknown } | null>(null);
    const el = mount(
      TThreadComposer,
      () => ({ ref: composer, modelValue: '', enableAttachments: true }),
      { attachments: report },
    );
    await settle();
    composer.value!.addAttachments([new File(['x'], 'brief.pdf', { type: 'application/pdf' })]);
    await settle();

    const strip = el.querySelector('.t-thread-composer > .t-thread-composer__files') as HTMLElement;
    expect(strip.getAttribute('role')).toBe('group');
    expect(strip.getAttribute('aria-label')).toBe(en.composer.attachments);
    const chips = Array.from(strip.children);
    expect(chips.map((c) => c.querySelector('.t-composer-chip__name')?.textContent)).toEqual(['Feedback #42', 'brief.pdf']);
    // The file chip is the same component as the host's.
    expect(chips.every((c) => c.classList.contains('t-composer-chip'))).toBe(true);
    expect(chips[1]?.querySelector('.t-composer-chip__detail')?.textContent).toBeTruthy();
    // The strip comes before the text.
    expect(strip.nextElementSibling?.classList.contains('t-thread-composer__input')).toBe(true);
  });

  it('shows the strip with only host chips, and with neither slot nor files has none', async () => {
    const withSlot = mount(TThreadComposer, () => ({ modelValue: '' }), { attachments: report });
    await settle();
    expect(withSlot.querySelectorAll('.t-thread-composer__files .host-chip')).toHaveLength(1);
    app!.unmount();
    host!.remove();

    const without = mount(TThreadComposer, () => ({ modelValue: '' }));
    await settle();
    expect(without.querySelector('.t-thread-composer__files')).toBeNull();
  });

  it('draws no strip when the slot renders nothing (the style hides an empty strip)', async () => {
    const el = mount(TThreadComposer, () => ({ modelValue: '' }), { attachments: () => null });
    await settle();
    const strip = el.querySelector('.t-thread-composer__files');
    expect(strip?.children).toHaveLength(0);
    const source = readFileSync(resolve(__dirname, '../../src/components/chat/TThreadComposer.vue'), 'utf8');
    expect(source).toContain('.t-thread-composer__files:not(:has(> *)) { display: none; }');
  });

  it('puts the focus in the text box when a chip is removed from the keyboard', async () => {
    const items = ref(['a', 'b']);
    const el = mount(TThreadComposer, () => ({ modelValue: 'hello' }), {
      attachments: () =>
        items.value.map((id) =>
          h(TComposerChip, { key: id, name: id, onRemove: () => (items.value = items.value.filter((x) => x !== id)) }),
        ),
    });
    await settle();
    const x = el.querySelector('.t-composer-chip__remove') as HTMLButtonElement;
    x.focus();
    x.click();
    await settle();
    expect(el.querySelectorAll('.t-composer-chip')).toHaveLength(1);
    const input = el.querySelector('.t-thread-composer__input') as HTMLTextAreaElement;
    expect(document.activeElement).toBe(input);
    expect(input.selectionStart).toBe('hello'.length);
  });
  it('leaves focus alone when the button was tapped without taking focus (no phone keyboard)', async () => {
    const items = ref(['a']);
    const el = mount(TThreadComposer, () => ({ modelValue: '' }), {
      attachments: () => items.value.map((id) => h(TComposerChip, { key: id, name: id, onRemove: () => (items.value = []) })),
    });
    await settle();
    (el.querySelector('.t-composer-chip__remove') as HTMLButtonElement).click();
    await settle();
    expect(el.querySelectorAll('.t-composer-chip')).toHaveLength(0);
    expect(document.activeElement).not.toBe(el.querySelector('.t-thread-composer__input'));
  });
});

describe('TThreadComposer extraAttachmentCount', () => {
  it('lets the host items alone be sent, by the button and by Enter', async () => {
    const send = vi.fn();
    const el = mount(TThreadComposer, () => ({ modelValue: '', enableVoice: false, extraAttachmentCount: 1, onSend: send }), {
      attachments: report,
    });
    await settle();
    expect(primary(el).dataset.action).toBe('send');
    expect(primary(el).disabled).toBe(false);
    expect(primary(el).classList.contains('is-ready')).toBe(true);
    primary(el).click();
    expect(send).toHaveBeenLastCalledWith('', []);
    (el.querySelector('.t-thread-composer__input') as HTMLTextAreaElement).dispatchEvent(enter());
    expect(send).toHaveBeenCalledTimes(2);
  });

  it('does not make a message by the slot alone, without the count', async () => {
    const send = vi.fn();
    const el = mount(TThreadComposer, () => ({ modelValue: '', enableVoice: false, onSend: send }), { attachments: report });
    await settle();
    expect(primary(el).disabled).toBe(true);
    (el.querySelector('.t-thread-composer__input') as HTMLTextAreaElement).dispatchEvent(enter());
    expect(send).not.toHaveBeenCalled();
  });

  it('queues the host items while running, and holds them like files when queued messages take words only', async () => {
    const queue = vi.fn();
    const el = mount(TThreadComposer, () => ({
      modelValue: '',
      running: true,
      queueWhileRunning: true,
      extraAttachmentCount: 2,
      onQueue: queue,
    }));
    await settle();
    expect(primary(el).dataset.action).toBe('queue');
    primary(el).click();
    expect(queue).toHaveBeenCalledWith('', []);
    app!.unmount();
    host!.remove();

    const held = mount(TThreadComposer, () => ({
      modelValue: 'and this',
      running: true,
      queueWhileRunning: true,
      queueAttachments: false,
      extraAttachmentCount: 1,
    }));
    await settle();
    expect(primary(held).dataset.action).toBe('stop');
  });
});

describe('TChatApp #composer-attachments', () => {
  const messages: ChatMessage[] = [{ id: 'u1', role: 'user', content: 'hi', createdAt: '' }];

  function chat(extra: Record<string, unknown>, onSend = vi.fn()): HTMLElement {
    return mount(
      TChatApp,
      () => ({ sidebarStorageKey: null, autoApplyTheme: false, enableVoice: false, inputText: '', onSend, ...extra }),
      {
        'composer-attachments': (p: { place: string; narrow: boolean }) =>
          h(TComposerChip, { class: 'host-chip', 'data-place': p.place, 'data-narrow': String(p.narrow), name: 'Feedback #42' }),
      },
    );
  }

  it('reaches the landing composer, inside its box, with place "landing"', async () => {
    const el = chat({});
    await settle();
    const chip = el.querySelector('.t-landing .t-thread-composer > .t-thread-composer__files > .host-chip') as HTMLElement;
    expect(chip.dataset.place).toBe('landing');
    expect(chip.dataset.narrow).toBe('false');
  });

  it('reaches the conversation composer, inside its box, with place "thread"', async () => {
    const el = chat({ activeThreadId: 'A', messages });
    await settle();
    expect(el.querySelector('.t-landing')).toBeNull();
    const chip = el.querySelector('.t-thread-composer > .t-thread-composer__files > .host-chip') as HTMLElement;
    expect(chip.dataset.place).toBe('thread');
  });

  it('sends a message with only the host items when composerExtraAttachmentCount says there are some', async () => {
    const send = vi.fn();
    const el = chat({ composerExtraAttachmentCount: 1 }, send);
    await settle();
    primary(el).click();
    await settle();
    expect(send).toHaveBeenCalledWith('', []);
    app!.unmount();
    host!.remove();

    const thread = vi.fn();
    const inThread = chat({ activeThreadId: 'A', messages, composerExtraAttachmentCount: 1 }, thread);
    await settle();
    primary(inThread).click();
    await settle();
    expect(thread).toHaveBeenCalledWith('', []);
  });

  it('sends nothing with an empty box and no count', async () => {
    const send = vi.fn();
    const el = chat({}, send);
    await settle();
    expect(primary(el).disabled).toBe(true);
    (el.querySelector('.t-thread-composer__input') as HTMLTextAreaElement).dispatchEvent(enter());
    await settle();
    expect(send).not.toHaveBeenCalled();
  });
});
