/**
 * `@tnzi/ui-ai/i18n` - the translation engine.
 *
 * Separate from `locales/` (the dictionaries) so a component can reach the
 * translator without pulling a language pack in with it - the same split
 * `@tnzi/ui-admin` makes between `i18n/` and `locales/`.
 */
import { computed, inject, provide, ref, toValue, type MaybeRefOrGetter, type Ref } from 'vue';
import { en, type AiLocaleMessages } from '../locales/en';
import { AI_I18N_KEY, AI_LOCALE_KEY } from './key';

export type { AiLocaleMessages } from '../locales/en';
export { AI_I18N_KEY, AI_LOCALE_KEY } from './key';
export { formatAiMessage } from './format';
export { createAiI18nPlugin, matchAiLocale } from './plugin';
export type { AiI18nPlugin, AiI18nPluginOptions } from './plugin';
export { createControlsI18nPlugin } from './controls-plugin';
export type { ControlsI18nPlugin, ControlsI18nPluginOptions } from './controls-plugin';
export type { AiControlsMessages } from '../locales/controls-en';

/**
 * Provide AI i18n messages to descendant components.
 * Call in a root component's setup(). An app with no root component of its own to call it in
 * (custom elements) installs `createAiI18nPlugin` instead.
 *
 * `locale`, the language tag the messages are in, is provided beside them for what hands the
 * language on (a widget's host context); a ref or getter keeps it current.
 */
export function createAiI18n(
  messages: AiLocaleMessages = en,
  options: { readonly locale?: MaybeRefOrGetter<string | undefined> } = {},
): Ref<AiLocaleMessages> {
  const messagesRef = ref(messages) as Ref<AiLocaleMessages>;
  provide(AI_I18N_KEY, messagesRef);
  if (options.locale !== undefined) provide(AI_LOCALE_KEY, computed(() => toValue(options.locale)));
  return messagesRef;
}

/** The app's language tag as provided (`createAiI18nPlugin`, `createAiI18n`); undefined when none was. */
export function useAiLocale(): Readonly<Ref<string | undefined>> {
  return inject(AI_LOCALE_KEY, ref(undefined));
}

/**
 * Inject AI i18n messages. Falls back to English if not provided, and section by section when the
 * provided catalogue lacks some (the controls' catalogue of `createControlsI18nPlugin` has only
 * theirs): a component reads English rather than failing on a missing section.
 */
export function useAiI18n(): Ref<AiLocaleMessages> {
  const provided = inject(AI_I18N_KEY, null);
  if (!provided) return ref(en) as Ref<AiLocaleMessages>;
  return computed(() => completeCatalogue(provided.value)) as unknown as Ref<AiLocaleMessages>;
}

const completed = new WeakMap<object, AiLocaleMessages>();

/** The catalogue with any section it lacks taken from English; a complete one as it is. */
export function completeCatalogue(messages: Partial<AiLocaleMessages> | null | undefined): AiLocaleMessages {
  if (!messages) return en;
  const sections = Object.keys(en) as (keyof AiLocaleMessages)[];
  if (sections.every((key) => messages[key])) return messages as AiLocaleMessages;
  const known = completed.get(messages);
  if (known) return known;
  const whole = { ...en, ...Object.fromEntries(Object.entries(messages).filter(([, value]) => value)) } as AiLocaleMessages;
  completed.set(messages, whole);
  return whole;
}
