import type { ComputedRef, InjectionKey } from 'vue';

/**
 * The least height of a `TList`'s rows: the row-height tier of that name
 * (`--tnzi-ai-row-height-sm` / `-md` / `-lg`, 32 / 40 / 52 by default). A row
 * with a line of description is taller than `sm` and `md` (52).
 */
export type ListSize = 'sm' | 'md' | 'lg';

export const LIST_SIZE_KEY: InjectionKey<ComputedRef<ListSize>> = Symbol('tnzi-ai-list-size');
