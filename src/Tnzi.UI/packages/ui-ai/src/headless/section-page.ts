/**
 * A page made of sections (`TSectionPage`): an object's home with a dozen
 * areas (a project's activity, environments, database, settings ...), or an app
 * whose areas are its own navigation (a ledger's invoices, receipts, reports).
 *
 * - The section list and its groups (`SectionPageSection`, `groupSections`).
 * - The context the page gives the content pages inside it (`provideSectionPage`
 *   / `useSectionPage`): on a narrow page the section list folds into a menu at
 *   the start of the open section's toolbar, which `TContentPage` draws.
 * - The open section in the address (`useSectionAddress`): a query parameter
 *   (`?section=database`) or the last segment of a path (`/projects/42/database`).
 *
 * Imports only `vue`.
 */
import { computed, inject, provide, type ComputedRef, type InjectionKey, type WritableComputedRef } from 'vue';

export interface SectionPageSection {
  readonly id: string;
  readonly label: string;
  readonly icon?: string;
  /** The group the section is listed in; `groupLabels` gives a group its heading. Sections with no group come first. */
  readonly group?: string;
  /** A count (or a short word) at the end of the entry: what waits in the section. 0, '' or unset shows nothing. */
  readonly badge?: number | string;
  /** How loudly the badge asks: unset is a quiet grey count, `warning` an amber pill, `danger` a red one. */
  readonly badgeTone?: 'warning' | 'danger';
  /** What the badge says to a screen reader ("3 waiting for review"). */
  readonly badgeLabel?: string;
}

export interface SectionPageGroup {
  /** `''` for the leading run of sections without a group. */
  readonly key: string;
  readonly label: string;
  readonly sections: readonly SectionPageSection[];
}

/**
 * The sections in their groups: sections sharing a group key make one group
 * (even when not adjacent), groups in the order they first appear, the
 * sections without a group first.
 */
export function groupSections(
  sections: readonly SectionPageSection[],
  labels: Readonly<Record<string, string>> = {},
): readonly SectionPageGroup[] {
  const buckets = new Map<string, SectionPageSection[]>([['', []]]);
  for (const section of sections) {
    const key = section.group ?? '';
    const bucket = buckets.get(key);
    if (bucket) bucket.push(section);
    else buckets.set(key, [section]);
  }
  return Array.from(buckets, ([key, list]) => ({ key, label: key ? labels[key] ?? '' : '', sections: list })).filter(
    (group) => group.sections.length > 0,
  );
}

/** Whether a section's badge shows anything. */
export function hasSectionBadge(section: SectionPageSection): boolean {
  return section.badge != null && section.badge !== '' && section.badge !== 0;
}

/** What a section page gives the content pages inside it. */
export interface SectionPageContext {
  /** The page is narrow: the section list is a menu in the open section's toolbar. */
  readonly narrow: ComputedRef<boolean>;
  readonly sections: ComputedRef<readonly SectionPageSection[]>;
  readonly groups: ComputedRef<readonly SectionPageGroup[]>;
  readonly active: ComputedRef<SectionPageSection | null>;
  /** The accessible name of the section list. */
  readonly label: ComputedRef<string>;
  select(id: string): void;
}

export const SECTION_PAGE_KEY: InjectionKey<SectionPageContext> = Symbol('tnzi-ai-section-page');

export function provideSectionPage(context: SectionPageContext): void {
  provide(SECTION_PAGE_KEY, context);
}

/** The section page this component sits in, or null outside one. */
export function useSectionPage(): SectionPageContext | null {
  return inject(SECTION_PAGE_KEY, null);
}

/** The part of a vue-router `Router` `useSectionAddress` needs. */
export interface SectionAddressRouter {
  readonly currentRoute: { readonly value: { readonly path: string; readonly query: Record<string, unknown> } };
  push(to: { path?: string; query: Record<string, never> }): Promise<unknown>;
  replace(to: { path?: string; query: Record<string, never> }): Promise<unknown>;
}

export interface UseSectionAddressOptions {
  router: SectionAddressRouter;
  /** The section ids, in order; the first is open when the address names none (or one not in the list). */
  sections: () => readonly string[];
  /** Keep the section in this query parameter. Default `section`. Ignored with `basePath`. */
  param?: string;
  /**
   * Keep the section as the path segment after this path instead
   * (`/projects/42` gives `/projects/42/database`); the route must match
   * `<basePath>/:section?`. The first section is the base path itself.
   */
  basePath?: () => string;
  /** A section change adds a history entry (`push`, the default: back returns to the previous section) or replaces it. */
  history?: 'push' | 'replace';
  /**
   * Query parameters that belong to a section and are dropped on moving to another
   * (a detail's `?item=`, a section's view). Default `['item']`. The rest are kept.
   */
  sectionParams?: readonly string[];
}

function firstString(value: unknown): string | null {
  const one = Array.isArray(value) ? value[0] : value;
  return typeof one === 'string' && one !== '' ? one : null;
}

function trimSlash(path: string): string {
  return path.length > 1 ? path.replace(/\/+$/, '') : path;
}

/**
 * The open section, read from and written to the address. Bind it to
 * `TSectionPage`'s `v-model`.
 */
export function useSectionAddress(options: UseSectionAddressOptions): WritableComputedRef<string> {
  const router = options.router;
  const param = options.param ?? 'section';
  const sectionParams = options.sectionParams ?? ['item'];
  const mode = options.history ?? 'push';

  const named = computed<string | null>(() => {
    const route = router.currentRoute.value;
    if (options.basePath) {
      const base = trimSlash(options.basePath());
      const path = trimSlash(route.path);
      if (!path.startsWith(`${base}/`)) return null;
      const rest = path.slice(base.length + 1);
      return rest && !rest.includes('/') ? decodeURIComponent(rest) : null;
    }
    return firstString(route.query[param]);
  });

  return computed<string>({
    get: () => {
      const ids = options.sections();
      const id = named.value;
      return id && ids.includes(id) ? id : ids[0] ?? '';
    },
    set: (id) => {
      const ids = options.sections();
      if (!ids.includes(id)) return;
      const route = router.currentRoute.value;
      const query: Record<string, unknown> = { ...route.query };
      const current = named.value && ids.includes(named.value) ? named.value : ids[0];
      if (id === current) return;
      for (const key of sectionParams) delete query[key];
      let path: string | undefined;
      if (options.basePath) {
        const base = trimSlash(options.basePath());
        path = id === ids[0] ? base : `${base === '/' ? '' : base}/${encodeURIComponent(id)}`;
      } else if (id === ids[0]) delete query[param];
      else query[param] = id;
      const to = { ...(path !== undefined ? { path } : {}), query: query as Record<string, never> };
      void (mode === 'replace' ? router.replace(to) : router.push(to));
    },
  });
}
