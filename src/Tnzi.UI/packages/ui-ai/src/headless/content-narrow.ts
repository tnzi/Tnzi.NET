/**
 * Named widths and whether the content a component sits in is narrow.
 *
 * `BREAKPOINTS` are the widths the package switches its layouts at: `phone`
 * (480, a single column of fields and cards), `narrow` (768, a content page's
 * phone layout, a dialog becoming a sheet, the sidebar a drawer) and `wide`
 * (1040, a page's default width tier).
 *
 * `useContentNarrow()` is what a component deep inside a `TContentPage` asks
 * to lay itself out for a phone: the page's own `narrow` (which follows its
 * `narrow` prop or its breakpoint), so the page and everything in it switch
 * together; outside a content page, whether the window is below `fallback`
 * (`BREAKPOINTS.narrow` by default).
 */
import { computed, inject, provide, type ComputedRef, type InjectionKey, type Ref } from 'vue'
import { useViewportBelow } from './useViewportBelow'

export const BREAKPOINTS = { phone: 480, narrow: 768, wide: 1040 } as const
export type BreakpointName = keyof typeof BREAKPOINTS

export const CONTENT_NARROW_KEY: InjectionKey<Readonly<Ref<boolean>>> = Symbol('tnzi-ai-content-narrow')

/** Called by `TContentPage`: its narrow state, for everything inside it. */
export function provideContentNarrow(narrow: Readonly<Ref<boolean>>): void {
  provide(CONTENT_NARROW_KEY, narrow)
}

export function useContentNarrow(fallback: number | BreakpointName = 'narrow'): ComputedRef<boolean> {
  const page = inject(CONTENT_NARROW_KEY, null)
  const below = typeof fallback === 'number' ? fallback : BREAKPOINTS[fallback]
  const viewport = page ? null : useViewportBelow(below)
  return computed(() => (page ? page.value : viewport!.value))
}
