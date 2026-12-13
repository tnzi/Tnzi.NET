/**
 * What a `TField` tells the control inside it: the id its label points at, the
 * id of the line under it (hint or error) and whether it is in error. `TInput`,
 * `TTextarea` and `TSelect`-like controls read it, so a field needs no slot
 * props wired by hand:
 *
 *   <TField label="Name" :error="nameError"><TInput v-model="name" /></TField>
 *
 * A control's own `id`, `aria-describedby` or `invalid` win over the field's.
 *
 * Imports only `vue`.
 */
import { inject, provide, type ComputedRef, type InjectionKey } from 'vue'

export interface FieldContext {
  readonly id: string
  readonly describedBy: ComputedRef<string | undefined>
  readonly invalid: ComputedRef<boolean>
}

export const FIELD_CONTEXT_KEY: InjectionKey<FieldContext> = Symbol('tnzi-ai-field')

export function provideFieldContext(context: FieldContext): void {
  provide(FIELD_CONTEXT_KEY, context)
}

/** The field this control sits in, or null. A control claims it once: a field holds one control. */
export function useFieldContext(): FieldContext | null {
  const context = inject(FIELD_CONTEXT_KEY, null)
  /* What the control renders inside (a clear button) is not the field's control. */
  provide(FIELD_CONTEXT_KEY, null as unknown as FieldContext)
  return context
}
