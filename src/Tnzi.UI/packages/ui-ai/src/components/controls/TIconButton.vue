<script setup lang="ts">
/**
 * TIconButton - a square button that is only an icon.
 *
 * `label` names it for screen readers and is its tooltip (`vTooltip`, under
 * the button by default, or the side an ancestor's `data-tooltip-side` names;
 * `tooltipSide` moves it). `tooltip: false` keeps the name for screen readers
 * without showing it, for a button whose hover opens something of its own.
 * `size` is a tier, the square's side (`tiny` 22, `sm` 28, `md` 34, `lg` 40),
 * so it lines up with the buttons and fields of the same tier; without one it
 * takes its scope's. `active` shows that what it switches is on (and sets
 * `aria-pressed`); `tone="danger"` turns its hover red, for a delete;
 * `inverse` is for a dark bar (it takes the bar's text colour, see `TButton`).
 */
import { Icon } from '@iconify/vue'
import { vTooltip } from '../../headless/tooltip'
import type { FloatingSide } from '../../headless/place-beside'
import { useControlSize, type ControlSize } from '../../headless/control-config'

const props = withDefaults(
  defineProps<{
    icon: string
    label: string
    size?: ControlSize
    disabled?: boolean
    tone?: 'default' | 'danger'
    /** What it switches is on: drawn pressed, `aria-pressed="true"`. Leave unset for a plain action. */
    active?: boolean
    /** Side of the tooltip; unset follows the nearest `data-tooltip-side`, else below. */
    tooltipSide?: FloatingSide
    /** Show `label` as a tooltip; `false` keeps it only as the accessible name. */
    tooltip?: boolean
    /** On a dark bar: takes the bar's text colour. */
    inverse?: boolean
  }>(),
  { size: undefined, disabled: false, tone: 'default', active: undefined, tooltipSide: undefined, tooltip: true, inverse: false },
)

const resolvedSize = useControlSize(() => props.size)
</script>

<template>
  <button
    v-tooltip="{ text: label, side: tooltipSide, disabled: !tooltip }"
    type="button"
    class="t-icon-button t-sized"
    :data-size="resolvedSize"
    :class="{ 't-icon-button--danger': tone === 'danger', 't-icon-button--active': active, 't-icon-button--inverse': inverse }"
    :aria-label="label"
    :aria-pressed="active === undefined ? undefined : active"
    :disabled="disabled"
  >
    <Icon :icon="icon" aria-hidden="true" />
  </button>
</template>

<style scoped>
.t-icon-button {
  position: relative;
  /* Its own text metrics, not the page reset's (which differ: 1.15 and the
     system font in most resets, `inherit` under a utility preflight). */
  font-family: inherit;
  font-size: var(--_icon);
  line-height: 1.5;
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: var(--_h);
  height: var(--_h);
  padding: 0;
  border: none;
  border-radius: var(--tnzi-ai-icon-button-radius, var(--_radius));
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
  cursor: pointer;
  transition: background var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
/* On a touch screen the target reaches 40px whatever the drawn size. */
@media (pointer: coarse) {
  .t-icon-button::before {
    content: '';
    position: absolute;
    inset: min(0px, calc((var(--_h) - 40px) / 2));
  }
}
.t-icon-button:hover:not(:disabled) {
  background: var(--tnzi-ai-fill-ghost-hover);
  color: var(--tnzi-ai-text);
}
.t-icon-button--active {
  background: var(--tnzi-ai-fill-ghost-selected);
  color: var(--tnzi-ai-text);
}
.t-icon-button--inverse,
.t-icon-button--inverse:hover:not(:disabled) {
  color: inherit;
}
.t-icon-button--inverse:hover:not(:disabled),
.t-icon-button--inverse.t-icon-button--active {
  background: color-mix(in srgb, currentColor 14%, transparent);
}
.t-icon-button--danger:hover:not(:disabled) {
  background: var(--tnzi-ai-danger-soft);
  color: var(--tnzi-ai-danger-text);
}
.t-icon-button:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
}
.t-icon-button:disabled {
  opacity: var(--tnzi-ai-disabled-opacity);
  cursor: default;
}
</style>
