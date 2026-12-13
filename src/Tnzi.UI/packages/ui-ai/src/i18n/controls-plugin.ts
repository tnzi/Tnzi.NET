/**
 * The controls' words as an app-level install, without the package catalogue:
 * `app.use(createControlsI18nPlugin(...))` with the controls' catalogues
 * (`controlsEn` / `controlsZhCn` from `@tnzi/ui-ai/locales/controls-en` and `/controls-zh-cn`).
 *
 * For a page built from `@tnzi/ui-ai/controls` and `@tnzi/ui-ai/dialogs` alone (a custom app's
 * script bundle, a desktop window): `createAiI18nPlugin` serves the whole package catalogue and
 * falls back to the English one, so a page that installs it carries every package's words. This
 * one imports no catalogue: it serves only what it is given, and the controls say their own
 * English for anything it lacks. It provides the same keys (`AI_I18N_KEY`, `AI_LOCALE_KEY`), so
 * `TWidgetFrame` reads its language as it does from the full plugin; a full component mounted
 * under it (`useAiI18n`) reads English for the sections it is not given.
 *
 * @example
 * ```ts
 * import { createControlsI18nPlugin } from '@tnzi/ui-ai/controls'
 * import { controlsZhCn } from '@tnzi/ui-ai/locales/controls-zh-cn'
 *
 * const words = createControlsI18nPlugin({ messages: { 'zh-CN': controlsZhCn }, locale: navigator.language })
 * app.use(words)
 * ```
 */
import { computed, ref, type App, type ComputedRef, type Ref } from 'vue';
import type { AiControlsMessages } from '../locales/controls-en';
import type { AiLocaleMessages } from '../locales/en';
import { AI_I18N_KEY, AI_LOCALE_KEY } from './key';
import { matchAiLocale } from './match-locale';

export interface ControlsI18nPluginOptions {
  /** The controls' catalogues, by language tag. None: the controls say their own English. */
  readonly messages?: Readonly<Record<string, AiControlsMessages>>;
  /** The language to start in, a BCP 47 tag. `fallbackLocale` when left out. */
  readonly locale?: string;
  /** The catalogue used when none matches the language. `en` when left out; with no such catalogue, the controls' own English. */
  readonly fallbackLocale?: string;
}

export interface ControlsI18nPlugin {
  /** The language in use, as it was asked for. */
  readonly locale: Readonly<Ref<string>>;
  /** The catalogue that serves the language; null when none does (the controls' own English). */
  readonly messages: ComputedRef<AiControlsMessages | null>;
  /** Switches the language of every app the plugin is installed in. */
  setLocale(locale: string): void;
  /** Adds or replaces the catalogue of a language (one loaded later, on demand). */
  setMessages(locale: string, messages: AiControlsMessages): void;
  install(app: App): void;
}

export function createControlsI18nPlugin(options: ControlsI18nPluginOptions = {}): ControlsI18nPlugin {
  const catalogues = ref<Record<string, AiControlsMessages>>({ ...(options.messages ?? {}) });
  const fallbackLocale = options.fallbackLocale ?? 'en';
  const locale = ref(options.locale?.trim() || fallbackLocale);

  const messages = computed<AiControlsMessages | null>(() => {
    const keys = Object.keys(catalogues.value);
    const key = matchAiLocale(locale.value, keys) ?? matchAiLocale(fallbackLocale, keys);
    return key ? (catalogues.value[key] ?? null) : null;
  });
  /* What the controls read: a catalogue with only their sections, or none (their English). */
  const provided = computed(() => (messages.value ?? {}) as Partial<AiLocaleMessages>);

  return {
    locale,
    messages,
    setLocale(next) {
      const tag = next.trim();
      if (tag) locale.value = tag;
    },
    setMessages(tag, catalogue) {
      catalogues.value = { ...catalogues.value, [tag]: catalogue };
    },
    install(app) {
      app.provide(AI_I18N_KEY, provided as unknown as Ref<AiLocaleMessages>);
      app.provide(AI_LOCALE_KEY, locale);
    },
  };
}
