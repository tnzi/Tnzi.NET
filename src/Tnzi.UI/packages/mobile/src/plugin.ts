/**
 * @tnzi/mobile/plugin
 *
 * Vue plugin for phone apps built on the `@tnzi/mobile` shell.
 */
import { effectScope, isRef, toValue, watch, type App, type MaybeRefOrGetter, type Plugin } from 'vue';
import { setActiveUiAdapter, setActiveRuntimeAdapter } from '@tnzi/core/adapters';
import { installAppUpdate, type AppUpdateOptions, type AppUpdateRouter } from '@tnzi/core/app-update';
import { installEngine } from './engine/framework7';
import { registerAllComponents } from './components/register';
import { provideMobileComponentsToApp, type MobileComponentOverrides } from './registry/mobile-components';
import { createMobileUiAdapter } from './adapters/create-ui-adapter';
import { createMobileRuntimeAdapter, type MobileRuntimeAdapterOptions } from './adapters/create-runtime-adapter';
import './engine/styles';

import { setMobileLocale, type TnziMobileLocale } from './i18n';
import { MOBILE_BACK_TEXT_KEY, type MobileBackText } from './headless/mobile-shell';

export type { TnziMobileLocale } from './i18n';

export interface TnziMobileOptions {
  /**
   * Locale for the built-in labels (default `en-US`). A ref or getter is
   * followed: switching it relabels the shell (Back, Menu, Cancel, ...)
   * and `@tnzi/core`'s `t()`.
   */
  locale?: MaybeRefOrGetter<TnziMobileLocale>;
  /**
   * Register the `TMobile*` components globally (default true). Switch it
   * off to import only what you use, or to register components of your own
   * under those names.
   */
  registerComponents?: boolean;
  /**
   * Replace parts the composite components render (the page's navbar, list
   * rows, action buttons, the sheet handle, the send button, the loading
   * indicator) for the whole app. See `MobileComponentKey`.
   */
  components?: MobileComponentOverrides;
  /** vue-router, for the core runtime adapter and app-update recovery. */
  router?: MobileRuntimeAdapterOptions['router'];
  /** Register the core UI and runtime adapters (default true). */
  registerAdapters?: boolean;
  /**
   * Recovery for pages left open across a deployment (default on): a lazy
   * route whose chunk the deployment removed loads the target in full, and
   * a new build is picked up on the next route navigation. Phone webviews
   * hold on to a page far longer than desktop tabs. Needs `router`. `false`
   * turns it off. See `@tnzi/core/app-update`.
   */
  appUpdate?: false | Omit<AppUpdateOptions, 'router'>;
  /**
   * What back links say (default `previous`): the title of the page under
   * the current one, as iOS does, or `none` for an arrow alone. A page can
   * choose for itself (`TMobilePage`'s `backText`).
   */
  backText?: MobileBackText;
}

/** The `router` option is typed loosely; only a real vue-router can drive navigation recovery. */
function asAppUpdateRouter(router: unknown): AppUpdateRouter | undefined {
  const candidate = router as Partial<AppUpdateRouter> | undefined;
  return candidate &&
    typeof candidate.beforeEach === 'function' &&
    typeof candidate.onError === 'function' &&
    typeof candidate.resolve === 'function'
    ? (candidate as AppUpdateRouter)
    : undefined;
}

/**
 * Create the @tnzi/mobile plugin: `app.use(createTnziMobile({ locale: 'zh-CN', router }))`.
 *
 * Always call the factory; there is no pre-built instance, because one made
 * at import time would freeze the locale before the app could choose it.
 */
export function createTnziMobile(options: TnziMobileOptions = {}): Plugin {
  const {
    locale = 'en-US',
    registerComponents = true,
    components,
    router,
    registerAdapters = true,
    appUpdate,
    backText = 'previous',
  } = options;

  return {
    install(app: App) {
      installEngine();
      if (registerComponents) registerAllComponents(app);
      if (components) provideMobileComponentsToApp(app, components);
      app.provide(MOBILE_BACK_TEXT_KEY, backText);

      if (registerAdapters) {
        setActiveUiAdapter(createMobileUiAdapter());
        setActiveRuntimeAdapter(createMobileRuntimeAdapter({ router }));
      }

      setMobileLocale(toValue(locale), app);
      if (isRef(locale) || typeof locale === 'function') {
        const scope = effectScope(true);
        scope.run(() => watch(() => toValue(locale), (next) => setMobileLocale(next, app)));
        app.onUnmount(() => scope.stop());
      }

      if (appUpdate !== false) {
        installAppUpdate({ ...appUpdate, router: asAppUpdateRouter(router) });
      }
    },
  };
}
