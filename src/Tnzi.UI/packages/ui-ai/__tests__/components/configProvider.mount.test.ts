/**
 * Size resolution (prop, nearest TConfigProvider, app config, default, coarse
 * pointer) and what TConfigProvider writes: control variables, a scoped theme,
 * a named theme, the unthemed opt-out, and the same carried to a teleported overlay.
 */
import { afterEach, beforeEach, describe, it, expect, vi } from 'vitest';
import { createApp, defineComponent, h, nextTick, Teleport, type App, type Plugin } from 'vue';
import TConfigProvider from '../../src/components/controls/TConfigProvider.vue';
import {
  createAiConfig,
  resetPointerCoarseForTests,
  useConfigScopeAttrs,
  useControlSize,
  type ControlSize,
} from '../../src/headless/control-config';
import { currentAiThemeCss } from '../../src/theme/apply';

/** A stand-in control: renders the size it resolves, as a sized control does. */
const Probe = defineComponent({
  props: { size: { type: String as () => ControlSize, default: undefined }, name: { type: String, default: '' } },
  setup(props) {
    const size = useControlSize(() => props.size);
    return () => h('span', { class: ['probe', 't-sized', props.name], 'data-size': size.value });
  },
});

/** An overlay that teleports out of its scope and restates it on its root. */
const Overlay = defineComponent({
  setup() {
    const attrs = useConfigScopeAttrs();
    const size = useControlSize(undefined);
    return () =>
      h(Teleport, { to: 'body' }, [
        h('div', { class: ['overlay', ...attrs.value.class], style: attrs.value.style, 'data-size': size.value }),
      ]);
  },
});

let app: App | null = null;
let host: HTMLElement | null = null;

async function mount(render: () => unknown, plugins: Plugin[] = []): Promise<HTMLElement> {
  host = document.createElement('div');
  document.body.appendChild(host);
  app = createApp({ render });
  for (const plugin of plugins) app.use(plugin);
  app.mount(host);
  await nextTick();
  return host;
}

function sizeOf(root: ParentNode, selector: string): string | undefined {
  return root.querySelector<HTMLElement>(selector)?.dataset.size;
}

function setPointer(coarse: boolean): void {
  resetPointerCoarseForTests();
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: coarse && query === '(pointer: coarse)',
    addEventListener: () => undefined,
  }));
}

beforeEach(() => setPointer(false));
afterEach(() => {
  app?.unmount();
  host?.remove();
  app = null;
  host = null;
  vi.unstubAllGlobals();
  resetPointerCoarseForTests();
  document.body.innerHTML = '';
});

describe('control size', () => {
  it('is sm with no scope at all', async () => {
    expect(sizeOf(await mount(() => h(Probe)), '.probe')).toBe('sm');
  });

  it('is md on a coarse pointer with no scope', async () => {
    setPointer(true);
    expect(sizeOf(await mount(() => h(Probe)), '.probe')).toBe('md');
  });

  it('takes its own prop over every scope', async () => {
    const root = await mount(() => h(TConfigProvider, { size: 'lg' }, () => h(Probe, { size: 'tiny' })));
    expect(sizeOf(root, '.probe')).toBe('tiny');
  });

  it('takes the nearest provider, and the app config outside any', async () => {
    const root = await mount(
      () => [
        h(Probe, { name: 'app' }),
        h(TConfigProvider, { size: 'md' }, () => [
          h(Probe, { name: 'outer' }),
          h(TConfigProvider, { size: 'tiny' }, () => h(Probe, { name: 'inner' })),
        ]),
      ],
      [createAiConfig({ size: 'lg' })],
    );
    expect(sizeOf(root, '.app')).toBe('lg');
    expect(sizeOf(root, '.outer')).toBe('md');
    expect(sizeOf(root, '.inner')).toBe('tiny');
  });

  it('keeps a scope that set a size at that size on touch, unless it says coarseSize', async () => {
    setPointer(true);
    const root = await mount(() => [
      h(TConfigProvider, { size: 'tiny' }, () => h(Probe, { name: 'pinned' })),
      h(TConfigProvider, { size: 'tiny', coarseSize: 'lg' }, () => h(Probe, { name: 'grows' })),
      h(TConfigProvider, {}, () => h(Probe, { name: 'inherits' })),
    ]);
    expect(sizeOf(root, '.pinned')).toBe('tiny');
    expect(sizeOf(root, '.grows')).toBe('lg');
    expect(sizeOf(root, '.inherits')).toBe('md');
  });

  it('refuses an app config size that is not a tier', () => {
    expect(() => createAiConfig({ size: 'xl' as ControlSize })).toThrow(TypeError);
  });
});

describe('TConfigProvider', () => {
  it('adds no box and writes the control variables of its size', async () => {
    const root = await mount(() => h(TConfigProvider, { size: 'md' }));
    const el = root.querySelector<HTMLElement>('.t-config-provider')!;
    expect(el.getAttribute('style')).toContain('--tnzi-ai-control-height: var(--tnzi-ai-height-md)');
    expect(el.classList.contains('t-config-provider--box')).toBe(false);
  });

  it('scopes a theme object under a class of its own and drops it on unmount', async () => {
    const root = await mount(() => h(TConfigProvider, { theme: { common: { bg: '#abcdef' } } }));
    const el = root.querySelector<HTMLElement>('.t-config-provider')!;
    const cls = [...el.classList].find((c) => c.startsWith('t-cfg-'));
    expect(cls).toBeTruthy();
    expect(currentAiThemeCss()).toContain(`.${cls} {\n  --tnzi-ai-bg: #abcdef;`);
    app!.unmount();
    app = null;
    expect(currentAiThemeCss()).not.toContain('#abcdef');
  });

  it('marks a named theme and the unthemed opt-out', async () => {
    const root = await mount(() => [h(TConfigProvider, { theme: 'compact', class: 'named' }), h(TConfigProvider, { theme: null, class: 'plain' })]);
    expect(root.querySelector('.named')!.getAttribute('data-tnzi-ai-theme')).toBe('compact');
    expect(root.querySelector('.plain')!.hasAttribute('data-tnzi-ai-unthemed')).toBe(true);
  });

  it('carries its theme and size to what teleports out of it', async () => {
    const root = await mount(() => h(TConfigProvider, { size: 'lg', theme: { common: { bg: '#fedcba' } } }, () => h(Overlay)));
    const provider = root.querySelector<HTMLElement>('.t-config-provider')!;
    const overlay = document.body.querySelector<HTMLElement>('body > .overlay');
    expect(overlay).not.toBeNull();
    expect(overlay!.dataset.size).toBe('lg');
    const cls = [...provider.classList].find((c) => c.startsWith('t-cfg-'))!;
    expect(overlay!.classList.contains(cls)).toBe(true);
    expect(overlay!.getAttribute('style')).toContain('--tnzi-ai-control-height: var(--tnzi-ai-height-lg)');
  });
});
