import type { ComputedRef, InjectionKey } from 'vue';

/** The row height of a `TList`: `sm` 40, `md` 52, `lg` 64. */
export type ListSize = 'sm' | 'md' | 'lg';

export const LIST_SIZE_KEY: InjectionKey<ComputedRef<ListSize>> = Symbol('tnzi-ai-list-size');
