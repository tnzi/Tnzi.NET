/**
 * The engine: the one module that knows the shell is drawn by Framework7.
 *
 * Everything else in this package (and every consuming app) talks to the
 * engine through the small, library-neutral surface below and through the
 * `TMobile*` components. Swapping the underlying library means rewriting this
 * folder, not the apps. That covers styling too: the engine's stylesheets,
 * the theme token mapping onto its variables (`theme-tokens.css`) and every
 * component rule that reaches into its markup or variables
 * (`components.css`) live here. A convention test keeps `framework7` /
 * `framework7-vue` imports and `--f7-*` variables inside `src/engine/`, and
 * component stylesheets on this package's own `tnzi-mobile-*` classes.
 *
 * Framework7 is installed lazily, the first time a shell or an adapter needs
 * it, and the Framework7 app is created once per page (Framework7 refuses a
 * second instance): `TMobileApp` keeps its root mounted for the life of the
 * page and starts its views afresh instead.
 */
import Framework7 from 'framework7/lite';
import Actions from 'framework7/components/actions';
import Dialog from 'framework7/components/dialog';
import Form from 'framework7/components/form';
import InfiniteScroll from 'framework7/components/infinite-scroll';
import Input from 'framework7/components/input';
import Messagebar from 'framework7/components/messagebar';
import Messages from 'framework7/components/messages';
import Panel from 'framework7/components/panel';
// framework7-vue's action sheet is created as a popup.
import Popover from 'framework7/components/popover';
import Popup from 'framework7/components/popup';
import Preloader from 'framework7/components/preloader';
import PullToRefresh from 'framework7/components/pull-to-refresh';
import Searchbar from 'framework7/components/searchbar';
import Sheet from 'framework7/components/sheet';
import Sortable from 'framework7/components/sortable';
import Swipeout from 'framework7/components/swipeout';
import Toast from 'framework7/components/toast';
import Toggle from 'framework7/components/toggle';
import Framework7Vue, { f7, f7ready } from 'framework7-vue';

/**
 * Framework7's own objects (app, view, router, page) cross this boundary only
 * as this opaque shape. Inside `src/engine/` they are used dynamically; the
 * public API never names them.
 */
export type EngineObject = any;

let installed = false;

/** Register the Framework7 modules this package wraps, and the Vue bridge. Idempotent. */
export function installEngine(): void {
  if (installed) return;
  installed = true;
  Framework7.use([
    Actions,
    Dialog,
    Form,
    InfiniteScroll,
    Input,
    Messagebar,
    Messages,
    Panel,
    Popover,
    Popup,
    Preloader,
    PullToRefresh,
    Searchbar,
    Sheet,
    Sortable,
    Swipeout,
    Toast,
    Toggle,
  ]);
  Framework7.use(Framework7Vue);
}

/** The Framework7 app, once a `TMobileApp` created it. */
export function engineApp(): EngineObject | undefined {
  return f7;
}

/** Run `callback` with the app as soon as it exists (immediately if it does). */
export function whenEngineReady(callback: (app: EngineObject) => void): void {
  installEngine();
  f7ready(callback);
}

/**
 * Links that Framework7's click router must leave alone.
 *
 * Framework7 listens to every click in the document and routes any `<a>` it
 * sees through the main view, calling `preventDefault()` first, so a
 * vue-router `RouterLink` outside the shell (a sign-in page shown while the
 * shell is inactive) would be swallowed. Links outside the Framework7 root
 * and links marked `external` keep their normal behaviour.
 */
export const EXTERNAL_LINKS_SELECTOR = '.external, a:not(.framework7-root a)';

/**
 * The app parameters with the ones every app needs merged in, whatever the
 * consumer passes (`TMobileApp`'s `engineOptions` included): the consumer's
 * `clicks` options are kept, and its `externalLinks` selector is joined to
 * the shell's instead of replacing it.
 *
 * Not here on purpose: the shell writes the visual viewport into its own
 * root (see usePinnedViewport), so Framework7 must not size `html` / `body`
 * itself; dark mode is the document's `dark` class, written by whoever owns
 * the theme (see `keepDocumentDarkClass` for why this is not `darkMode: false`).
 */
export function withBaseAppParams(params: Record<string, unknown>): Record<string, unknown> {
  const given = (params.clicks ?? {}) as Record<string, unknown>;
  const theirs = typeof given.externalLinks === 'string' && given.externalLinks.trim() ? given.externalLinks : undefined;
  return {
    ...params,
    clicks: {
      ...given,
      externalLinks: theirs ? `${EXTERNAL_LINKS_SELECTOR}, ${theirs}` : EXTERNAL_LINKS_SELECTOR,
    },
  };
}
