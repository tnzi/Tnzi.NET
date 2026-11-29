/**
 * The locale of the shell's built-in labels (Back, Menu, Cancel, ...).
 *
 * The labels come from `@tnzi/core`'s `t()`, whose context is not reactive:
 * a component that rendered "Back" keeps it after the app switches language.
 * The plugin keeps the locale here as well, and the built-in components
 * translate through `useMobileI18n()`, which reads it, so they re-render when
 * it changes. `setMobileLocale` switches both.
 */
import { provideI18n, useI18n } from '@tnzi/core/adapters/i18n';
import { readonly, shallowRef, type Ref } from 'vue';

export type TnziMobileLocale = 'zh-CN' | 'en-US';

const current = shallowRef<TnziMobileLocale>('en-US');

/** The locale of the built-in labels. */
export const mobileLocale: Readonly<Ref<TnziMobileLocale>> = readonly(current);

/** Switch the built-in labels (and `@tnzi/core`'s `t()`) to `locale`. */
export function setMobileLocale(locale: TnziMobileLocale, app?: unknown): void {
  provideI18n(app, locale);
  current.value = locale;
}

/** `t()` for the built-in components: re-renders the caller when the locale changes. */
export function useMobileI18n(): { t: (key: string, params?: Record<string, string | number>) => string } {
  return {
    t(key, params) {
      // Reading the ref makes the calling render depend on the locale.
      void current.value;
      return useI18n().t(key, params);
    },
  };
}
