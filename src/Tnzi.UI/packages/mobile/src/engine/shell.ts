/**
 * Engine-side helpers for the shell components: the drawer's swipe, page events in neutral terms, and the
 * document's `dark` class.
 */
import type { MobilePagePhase, MobilePageTransition } from '../headless/page-lifecycle';
import { engineApp, type EngineObject } from './framework7';

/** Panel of one side, if the app has one. */
function panelOf(side: 'left' | 'right'): EngineObject | undefined {
  const app = engineApp();
  return app?.panel?.get(`.panel-${side}`) ?? undefined;
}

export function setPanelSwipe(side: 'left' | 'right', enabled: boolean): void {
  const panel = panelOf(side);
  if (!panel || !panel.params?.swipe) return;
  if (enabled) panel.enableSwipe();
  else panel.disableSwipe();
}

export function openPanel(side: 'left' | 'right'): void {
  engineApp()?.panel?.open(`.panel-${side}`);
}

export function closePanel(side: 'left' | 'right'): void {
  engineApp()?.panel?.close(`.panel-${side}`);
}

const PHASES: Record<string, MobilePagePhase> = {
  'page:init': 'init',
  'page:beforein': 'beforeIn',
  'page:afterin': 'afterIn',
  'page:beforeout': 'beforeOut',
  'page:afterout': 'afterOut',
  'page:beforeremove': 'beforeRemove',
};

export const ENGINE_PAGE_EVENTS = Object.keys(PHASES);

/** An engine page event in neutral terms. */
export function pageTransition(event: string, page: EngineObject): MobilePageTransition {
  const phase = PHASES[event] ?? 'init';
  const from: string | undefined = page?.from;
  const to: string | undefined = page?.to;
  const direction = phase === 'beforeIn' || phase === 'afterIn'
    ? from === 'next' ? 'forward' : from === 'previous' ? 'backward' : 'none'
    : to === 'next' ? 'backward' : to === 'previous' ? 'forward' : 'none';
  return { phase, direction, swipeBack: page?.swipeBack === true };
}

/** Facts about a page the shell decides on (root flag, history length). */
export function pageFacts(page: EngineObject): { url: string | undefined; historyLength: number } {
  return {
    url: page?.route?.url,
    historyLength: (page?.router?.history ?? []).length,
  };
}

/** Subscribe to a cancelled back swipe on the page's router; returns the unsubscribe. */
export function onSwipeBackCancelled(page: EngineObject, listener: (pageEl: Element | undefined) => void): () => void {
  const router = page?.router;
  if (!router?.on) return () => {};
  const handler = (data: EngineObject) => listener(data?.currentPageEl);
  router.on('swipebackAfterReset', handler);
  return () => router.off?.('swipebackAfterReset', handler);
}

/**
 * Keep the document's `dark` class as the theme owner set it.
 *
 * framework7-vue's app component defaults `darkMode` to `false`, and the
 * engine applies that by removing `dark` from `<html>` when it initialises,
 * so a dark app would turn light the moment the shell starts. Passing
 * nothing is not possible through the component (the default fills in), so
 * the class is put back right after initialisation, and the engine's own
 * `darkMode` flag follows the class from then on.
 */
export function keepDocumentDarkClass(wasDark: boolean): () => void {
  if (typeof document === 'undefined') return () => {};
  const html = document.documentElement;
  html.classList.toggle('dark', wasDark);
  const sync = () => {
    const app = engineApp();
    if (!app) return;
    const dark = html.classList.contains('dark');
    if (app.darkMode !== dark) {
      app.darkMode = dark;
      app.emit?.('darkModeChange', dark);
    }
  };
  sync();
  if (typeof MutationObserver === 'undefined') return () => {};
  const observer = new MutationObserver(sync);
  observer.observe(html, { attributes: true, attributeFilter: ['class'] });
  return () => observer.disconnect();
}

/** The scrolling element of a page element (its content area; the page itself without one). */
export function pageScrollElement(pageEl: Element | null | undefined): HTMLElement | null {
  if (!pageEl) return null;
  const content = Array.from(pageEl.children).find(c => c.classList.contains('page-content'));
  return (content as HTMLElement | undefined) ?? (pageEl as HTMLElement);
}

/** Lay the navbar out again (title centring after its title or side items changed). */
export function sizeNavbar(navbarEl: Element | null | undefined): void {
  if (!navbarEl) return;
  engineApp()?.navbar?.size?.(navbarEl);
}
