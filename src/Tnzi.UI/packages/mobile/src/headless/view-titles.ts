/**
 * The titles of the pages on a view's stack, for the back link: a page's
 * back link shows the title of the page under it (as iOS does), whichever
 * way the user came, so a page reached from two places never names the
 * wrong one.
 *
 * Each page on screen reports its title (`set`); a page that was never
 * rendered (the pages a deep link puts under the one opened) falls back to
 * its route's `title`. The view reports its history whenever it changes
 * (`setHistory`), and `backTitleFor(url)` reads both, reactively.
 */
import { shallowReactive, shallowRef } from 'vue';
import { canonicalMobileUrl, sameMobileUrl } from './router-sync';

export interface MobileViewTitles {
  /** A page at `url` shows `title` (`undefined`: it has none). */
  set(url: string, title: string | undefined): void;
  /** The view's history changed (bottom first). */
  setHistory(history: readonly string[]): void;
  /** The title of the page under the one at `url`, if it is known. */
  backTitleFor(url: string): string | undefined;
  /** The page at `from` now has the address `to` (its title goes with it). */
  rename(from: string, to: string): void;
}

export function createViewTitles(routeTitle: (url: string) => string | undefined = () => undefined): MobileViewTitles {
  const titles = shallowReactive(new Map<string, string>());
  const history = shallowRef<readonly string[]>([]);

  return {
    set(url, title) {
      const key = canonicalMobileUrl(url);
      if (title) titles.set(key, title);
      else titles.delete(key);
    },
    rename(from, to) {
      const title = titles.get(canonicalMobileUrl(from));
      if (title) titles.set(canonicalMobileUrl(to), title);
    },
    setHistory(next) {
      const same = next.length === history.value.length && next.every((u, i) => u === history.value[i]);
      if (!same) history.value = [...next];
    },
    backTitleFor(url) {
      const stack = history.value;
      let at = -1;
      for (let i = stack.length - 1; i >= 0; i--) {
        if (sameMobileUrl(stack[i], url)) {
          at = i;
          break;
        }
      }
      if (at <= 0) return undefined;
      const under = stack[at - 1]!;
      return titles.get(canonicalMobileUrl(under)) ?? routeTitle(under);
    },
  };
}
