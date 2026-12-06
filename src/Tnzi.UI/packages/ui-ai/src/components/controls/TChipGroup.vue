<script setup lang="ts">
/**
 * TChipGroup - a row of `TChip`s that make one choice (`v-model` is the chosen
 * chip's `value`, or null) or several (`multiple`; `v-model` is the array of
 * values). A single-choice group is a radio group: one tab stop (the checked
 * chip, or the first that can be pressed), the arrow keys and Home / End move
 * the choice, and pressing the chosen chip again clears it unless `required`.
 * A multiple-choice group is a row of toggles, each its own tab stop. `size`
 * sets the chips' tier; they wrap
 * onto more lines when the row is too narrow (`nowrap` keeps one line that
 * scrolls sideways, for a toolbar).
 */
import { computed, provide, shallowRef } from 'vue'
import type { ControlSize } from '../../headless/control-config'
import { CHIP_GROUP_KEY, type ChipGroupMember } from './chip-group'

const props = withDefaults(
  defineProps<{
    multiple?: boolean
    /** A single-choice group always has a choice: pressing the chosen chip keeps it. */
    required?: boolean
    /** The group's accessible name. */
    label: string
    size?: ControlSize
    disabled?: boolean
    nowrap?: boolean
  }>(),
  { multiple: false, required: false, size: undefined, disabled: false, nowrap: false },
)

const model = defineModel<string | null | readonly string[]>({ default: null })

const chosen = computed<readonly string[]>(() => {
  const value = model.value
  if (Array.isArray(value)) return value
  return typeof value === 'string' ? [value] : []
})

const members = shallowRef<readonly ChipGroupMember[]>([])

/* In the page's order, which is the order the chips were added in until a
   list re-orders them. */
function inOrder(list: readonly ChipGroupMember[]): ChipGroupMember[] {
  return [...list].sort((a, b) => {
    const ea = a.element()
    const eb = b.element()
    if (!ea || !eb) return 0
    return ea.compareDocumentPosition(eb) & Node.DOCUMENT_POSITION_FOLLOWING ? -1 : 1
  })
}

const tabStop = computed<string | null>(() => {
  if (props.multiple || props.disabled) return null
  const enabled = inOrder(members.value).filter((m) => !m.disabled())
  const checked = enabled.find((m) => chosen.value.includes(m.value()))
  return (checked ?? enabled[0])?.value() ?? null
})

function choose(value: string): void {
  if (props.multiple) {
    model.value = chosen.value.includes(value) ? chosen.value.filter((v) => v !== value) : [...chosen.value, value]
  } else if (chosen.value.includes(value)) {
    if (!props.required) model.value = null
  } else {
    model.value = value
  }
}

provide(CHIP_GROUP_KEY, {
  multiple: computed(() => props.multiple),
  size: computed(() => props.size),
  disabled: computed(() => props.disabled),
  tabStop,
  isChecked: (value) => chosen.value.includes(value),
  toggle: choose,
  register(member) {
    members.value = [...members.value, member]
    return () => {
      members.value = members.value.filter((m) => m !== member)
    }
  },
})

const STEPS: Record<string, number | 'first' | 'last'> = {
  ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1, Home: 'first', End: 'last',
}

/* The radio group pattern: the arrow keys move the choice and the focus
   together, wrapping at the ends, past chips that cannot be pressed. */
function onKeydown(event: KeyboardEvent): void {
  const step = STEPS[event.key]
  if (props.multiple || step === undefined) return
  const from = (event.target as HTMLElement).closest<HTMLElement>('.t-chip__main[role="radio"]')
  if (!from) return
  const radios = Array.from(
    (event.currentTarget as HTMLElement).querySelectorAll<HTMLButtonElement>('.t-chip__main[role="radio"]:not(:disabled)'),
  )
  if (radios.length === 0) return
  event.preventDefault()
  const index = radios.indexOf(from as HTMLButtonElement)
  const next = step === 'first' ? radios[0]! : step === 'last' ? radios[radios.length - 1]! : radios[(index + step + radios.length) % radios.length]!
  next.focus()
  const value = next.dataset.value
  if (value !== undefined && !chosen.value.includes(value)) model.value = value
}
</script>

<template>
  <div
    class="t-chip-group t-ai-scroll"
    :class="{ 't-chip-group--nowrap': nowrap }"
    :role="multiple ? 'group' : 'radiogroup'"
    :aria-label="label"
    data-chip-group
    @keydown="onKeydown"
  >
    <slot />
  </div>
</template>

<style scoped>
.t-chip-group {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs);
  min-width: 0;
}
.t-chip-group--nowrap {
  position: relative;
  flex-wrap: nowrap;
  overflow-x: auto;
  scrollbar-width: none;
}
</style>
