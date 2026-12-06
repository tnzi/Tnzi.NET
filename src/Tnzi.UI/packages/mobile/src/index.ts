/**
 * @tnzi/mobile
 *
 * Phone app shell and components. The shell is drawn by Framework7 today;
 * apps use only what this package exports (components, composables,
 * adapters, theme tokens), never the engine, so it can be replaced without
 * the apps changing.
 *
 * The Pinia stores are not here: they live at `@tnzi/mobile/stores`, so an
 * app that uses only the shell needs no Pinia.
 */

export { createTnziMobile } from './plugin';
export type { TnziMobileOptions, TnziMobileLocale } from './plugin';

export * from './components/index';
export * from './headless/index';
export * from './adapters/index';
export * from './theme/index';
export { mobileLocale, setMobileLocale, useMobileI18n } from './i18n';
export {
  provideMobileComponents,
  provideMobileComponentsToApp,
  useMobileComponent,
  MOBILE_COMPONENTS_KEY,
  type MobileComponentKey,
  type MobileComponentOverrides,
} from './registry/mobile-components';
