/**
 * `TSettingRow`'s label as a sentence (`setting-row-label.ts`): a tip, tag or icon written
 * after the name is joined to the name's last character in a span that does not wrap, so it
 * never drops onto a line of its own; elements written before the name stay items of the
 * flex line. How the lines actually break is the browser's (`settingRowLabel.browser.test.ts`);
 * this checks the structure the component renders.
 */
import { afterEach, describe, expect, it } from 'vitest';
import { createApp, defineComponent, h, nextTick, ref, type App } from 'vue';

const { default: TSettingRow } = await import('../../src/components/layout/TSettingRow.vue');
const { default: TInfoTip } = await import('../../src/components/controls/TInfoTip.vue');
const { default: TTag } = await import('../../src/components/controls/TTag.vue');
const { default: SettingRowLabelList } = await import('./fixtures/SettingRowLabelList.vue');

let app: App | null = null;
let host: HTMLElement | null = null;

async function mount(render: () => unknown): Promise<HTMLElement> {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp(defineComponent({ setup: () => render }));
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

const label = (root: HTMLElement) => root.querySelector<HTMLElement>('.t-setting-row__label')!;
const keep = (root: HTMLElement) => root.querySelector<HTMLElement>('.t-setting-row__label-keep');

describe('TSettingRow label', () => {
  it('joins a trailing info tip to the last character of the name', async () => {
    const root = await mount(() =>
      h(TSettingRow, null, { label: () => ['Hosted apps changed by an administrator', h(TInfoTip, { text: 'Why' })] }),
    );
    const text = label(root).querySelector<HTMLElement>(':scope > .t-setting-row__label-text')!;
    expect(text).not.toBeNull();
    expect(text.textContent).toBe('Hosted apps changed by an administrator');
    const kept = keep(root)!;
    expect(kept.parentElement).toBe(text);
    expect(kept.firstChild?.textContent).toBe('r');
    expect(kept.querySelector('[data-info-tip-button]')).not.toBeNull();
    // The rest of the name stays outside, free to wrap.
    expect(text.firstChild?.textContent).toBe('Hosted apps changed by an administrato');
    // The tip sits in an item span of the label's own (its gap and centring).
    expect(kept.querySelector(':scope > .t-setting-row__label-item > .t-popover-root')).not.toBeNull();
  });

  it('drops the whitespace written between the name and the tip', async () => {
    const root = await mount(() => h(TSettingRow, null, { label: () => ['Notifications  ', h(TInfoTip, { text: 'Why' })] }));
    expect(keep(root)!.firstChild?.textContent).toBe('s');
    expect(label(root).textContent).toBe('Notifications');
  });

  it('keeps a tag and a tip that both end the label together with the last character', async () => {
    const root = await mount(() =>
      h(TSettingRow, null, { label: () => ['Beta features', h(TTag, null, () => 'New'), h(TInfoTip, { text: 'Why' })] }),
    );
    const kept = keep(root)!;
    expect(kept.querySelector('.t-tag')).not.toBeNull();
    expect(kept.querySelector('[data-info-tip-button]')).not.toBeNull();
    expect(kept.textContent!.startsWith('sNew')).toBe(true);
  });

  it('takes a whole grapheme as the last character (an emoji, Chinese text)', async () => {
    const root = await mount(() => h(TSettingRow, null, { label: () => ['托管应用被管理员更改👩‍💻', h(TInfoTip, { text: '说明' })] }));
    expect(keep(root)!.firstChild?.textContent).toBe('👩‍💻');
  });

  it('puts the `tip` prop after a plain label, the same way', async () => {
    const root = await mount(() => h(TSettingRow, { label: 'Hosted apps', tip: 'Changed on the admin page.' }));
    const kept = keep(root)!;
    expect(kept.firstChild?.textContent).toBe('s');
    expect(kept.querySelector('[data-info-tip-button]')).not.toBeNull();
  });

  it('leaves a plain label as plain text', async () => {
    const root = await mount(() => h(TSettingRow, { label: 'Language' }));
    expect(label(root).innerHTML).toBe('Language');
  });

  it('keeps elements written before the name as items of the flex line', async () => {
    const root = await mount(() =>
      h(TSettingRow, null, {
        label: () => [h('button', { class: 'skill' }, 'pdf-tools'), h(TTag, null, () => 'Team'), h(TTag, null, () => 'On')],
      }),
    );
    const items = [...label(root).children];
    expect(items.map((el) => el.tagName.toLowerCase() === 'button' || el.classList.contains('t-tag'))).toEqual([true, true, true]);
    expect(keep(root)).toBeNull();
    expect(label(root).querySelector('.t-setting-row__label-text')).toBeNull();
    // Untouched: no item spans adding a margin on top of the flex gap.
    expect(label(root).querySelector('.t-setting-row__label-item')).toBeNull();
  });

  it('lets an element before the name stay in the flex line while the name and its tip flow together', async () => {
    const root = await mount(() =>
      h(TSettingRow, null, { label: () => [h('i', { class: 'lead-icon' }), 'Name', h(TInfoTip, { text: 'Why' })] }),
    );
    const [first, second] = [...label(root).children];
    expect(first!.classList.contains('lead-icon')).toBe(true);
    expect(second!.classList.contains('t-setting-row__label-text')).toBe(true);
    expect(keep(root)!.firstChild?.textContent).toBe('e');
  });

  it('opens fragments and skips v-if placeholders in the slot', async () => {
    const root = await mount(() =>
      h(TSettingRow, null, {
        label: () => [h('span', { class: 'x' }, 'X'), null, ['Name', false, h(TInfoTip, { text: 'Why' })]],
      }),
    );
    expect(keep(root)!.firstChild?.textContent).toBe('e');
    expect(label(root).querySelector(':scope > .x')).not.toBeNull();
  });
});

describe('TSettingRow label after a change', () => {
  const settle = async () => {
    for (let i = 0; i < 3; i += 1) await nextTick();
  };

  it('follows reactive state read in the label slot (a v-if tag, the text)', async () => {
    const problem = ref(true);
    const name = ref('pdf-tools');
    const root = await mount(() =>
      h(TSettingRow, null, {
        label: () => [name.value, problem.value ? h(TTag, { class: 'problem' }, () => 'may not load') : null],
      }),
    );
    expect(label(root).querySelector('.problem')).not.toBeNull();
    expect(keep(root)).not.toBeNull();

    problem.value = false;
    name.value = 'pdf-kit';
    await settle();
    expect(label(root).querySelector('.problem')).toBeNull();
    expect(keep(root)).toBeNull();
    expect(label(root).textContent).toBe('pdf-kit');
  });

  it('follows the label and tip props', async () => {
    const text = ref('Hosted apps');
    const tip = ref('Why');
    const root = await mount(() => h(TSettingRow, { label: text.value, tip: tip.value }));
    expect(keep(root)!.firstChild?.textContent).toBe('s');

    text.value = 'Hosted sites';
    await settle();
    expect(label(root).textContent).toBe('Hosted sites');
    expect(label(root).querySelector('[data-info-tip-button]')).not.toBeNull();

    tip.value = '';
    await settle();
    expect(label(root).querySelector('[data-info-tip-button]')).toBeNull();
    expect(label(root).innerHTML).toBe('Hosted sites');
  });

  it('renders a new slot passed to a reused keyed row in a v-for', async () => {
    const items = ref([
      { name: 'pdf-tools', title: 'PDF tools', problem: true },
      { name: 'web-search', title: 'Web search', problem: false },
    ]);
    const root = await mount(() => h(SettingRowLabelList, { items: items.value }));
    const rows = () => [...root.querySelectorAll<HTMLElement>('.t-setting-row')];
    const firstRow = rows()[0]!;
    expect(firstRow.querySelector('.problem')).not.toBeNull();

    // The list is read again: new objects, the same keys, the problem gone and a title changed.
    items.value = [
      { name: 'pdf-tools', title: 'PDF kit', problem: false },
      { name: 'web-search', title: 'Web search', problem: true },
    ];
    await settle();
    expect(rows()[0]).toBe(firstRow);
    expect(rows()[0]!.querySelector('.problem')).toBeNull();
    expect(rows()[1]!.querySelector('.problem')).not.toBeNull();
    expect(rows().map((row) => row.querySelector('.skill')!.textContent)).toEqual(['PDF kit', 'Web search']);
  });
});
