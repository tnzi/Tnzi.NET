<script setup lang="ts">
/**
 * TButton - the package's button.
 *
 * Variants, from loudest to quietest:
 *   `primary`   the primary fill (`--tnzi-ai-fill-primary`, ink by default), for
 *               the one action a surface is for
 *   `soft`      a light accent tint with accent text, for the main action of
 *               each of several cards on one page
 *   `secondary` (default) a grey wash, no border: the everyday button, and
 *               "Cancel" in a dialog
 *   `ghost`     no fill until hovered, for toolbars and rows
 *   `link`      looks like a link in running text and behaves as a button
 * `tone="danger"` recolours any of them for what cannot be undone: a red fill
 * on `primary`, red text (and a red wash) on the others.
 *
 * `size` is a tier (`tiny` 22, `sm` 28, `md` 34, `lg` 40); without one it
 * takes its scope's (`TConfigProvider`, the app config, `sm`; `md` on touch).
 * While `loading` it keeps its width, shows a spinner in place of its icon and
 * refuses clicks. `iconEnd` is an icon after the label (the chevron of a button
 * that opens a menu: "Today 13:45 ▾"), beside or instead of `icon`; a busy
 * button's spinner takes the place of `icon` only. `inverse` is for a `ghost` or `link` button on a dark bar: it
 * takes the bar's text colour and its hover is a tint of that colour.
 */
import { Icon } from '@iconify/vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'

const props = withDefaults(
  defineProps<{
    variant?: 'primary' | 'soft' | 'secondary' | 'ghost' | 'link'
    tone?: 'default' | 'danger'
    size?: ControlSize
    type?: 'button' | 'submit' | 'reset'
    /** Iconify name shown before the label. */
    icon?: string
    /** Iconify name shown after the label (a menu's chevron). */
    iconEnd?: string
    loading?: boolean
    disabled?: boolean
    /** Take the full width of the container. */
    block?: boolean
    /** On a dark bar: takes the bar's text colour (`ghost` and `link`). */
    inverse?: boolean
  }>(),
  { variant: 'secondary', tone: 'default', size: undefined, type: 'button', icon: '', iconEnd: '', loading: false, disabled: false, block: false, inverse: false },
)

const resolvedSize = useControlSize(() => props.size)
</script>

<template>
  <button
    :type="type"
    class="t-button t-sized"
    :data-size="resolvedSize"
    :class="[`t-button--${variant}`, { 't-button--danger': tone === 'danger', 't-button--block': block, 't-button--inverse': inverse, 'is-loading': loading }]"
    :disabled="disabled || loading"
    :aria-busy="loading || undefined"
  >
    <Icon v-if="loading" icon="lucide:loader-circle" class="t-button__icon t-button__spin" aria-hidden="true" />
    <Icon v-else-if="icon" :icon="icon" class="t-button__icon" aria-hidden="true" />
    <span v-if="$slots.default" class="t-button__label"><slot /></span>
    <Icon v-if="iconEnd" :icon="iconEnd" class="t-button__icon" aria-hidden="true" data-button-icon-end />
  </button>
</template>

<style scoped>
.t-button {
  position: relative;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: var(--_gap);
  min-width: 0;
  height: var(--_h);
  padding: 0 var(--_px);
  box-sizing: border-box;
  border: none;
  border-radius: var(--tnzi-ai-button-radius, var(--_radius));
  font-family: inherit;
  font-size: var(--_fs);
  font-weight: var(--tnzi-ai-button-font-weight, var(--tnzi-ai-font-weight-control));
  line-height: 1;
  white-space: nowrap;
  cursor: pointer;
  transition:
    background var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing),
    color var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
/* On a touch screen the target reaches 40px whatever the drawn size. */
@media (pointer: coarse) {
  .t-button:not(.t-button--link)::before {
    content: '';
    position: absolute;
    inset: min(0px, calc((var(--_h) - 40px) / 2));
  }
}
.t-button--block {
  width: 100%;
}
.t-button__label {
  overflow: hidden;
  text-overflow: ellipsis;
  /* The button's line-height of 1 would clip descenders at the label's
     clipped edge: the label gets a full line box, centred in the fixed height. */
  line-height: 1.35;
}
.t-button__icon {
  flex-shrink: 0;
  font-size: var(--_icon);
}
.t-button__spin {
  animation: t-button-spin 0.9s linear infinite;
}
@keyframes t-button-spin {
  to {
    transform: rotate(360deg);
  }
}
@media (prefers-reduced-motion: reduce) {
  .t-button__spin {
    animation-duration: 2.4s;
  }
}

.t-button--primary {
  background: var(--tnzi-ai-fill-primary);
  color: var(--tnzi-ai-on-fill-primary);
}
.t-button--primary:hover:not(:disabled) {
  background: var(--tnzi-ai-fill-primary-hover);
}
.t-button--secondary {
  background: var(--tnzi-ai-fill-secondary);
  color: var(--tnzi-ai-text);
}
.t-button--secondary:hover:not(:disabled) {
  background: var(--tnzi-ai-fill-secondary-hover);
}
.t-button--secondary:active:not(:disabled),
.t-button--secondary[aria-pressed='true'],
.t-button--secondary[aria-expanded='true'] {
  background: var(--tnzi-ai-fill-secondary-press);
}
.t-button--ghost {
  background: transparent;
  color: var(--tnzi-ai-text-secondary);
}
.t-button--ghost:hover:not(:disabled) {
  background: var(--tnzi-ai-fill-ghost-hover);
  color: var(--tnzi-ai-text);
}
.t-button--ghost[aria-pressed='true'],
.t-button--ghost[aria-expanded='true'] {
  background: var(--tnzi-ai-fill-ghost-selected);
  color: var(--tnzi-ai-text);
}
.t-button--soft {
  background: var(--tnzi-ai-accent-soft);
  color: var(--tnzi-ai-accent-text);
}
.t-button--soft:hover:not(:disabled) {
  background: color-mix(in srgb, var(--tnzi-ai-accent) 22%, transparent);
}
/* A link in looks, a button in behaviour: no box, the accent as text,
   underlined on hover and focus. As tall as its line, so it sits in running text. */
.t-button--link {
  height: auto;
  padding: 0;
  border-radius: var(--tnzi-ai-radius-inner);
  background: none;
  color: var(--tnzi-ai-accent-text);
}
.t-button--link:hover:not(:disabled),
.t-button--link:focus-visible {
  text-decoration: underline;
  text-underline-offset: 3px;
}

/* Danger: a red fill on primary, red text elsewhere. */
.t-button--danger.t-button--primary {
  background: var(--tnzi-ai-danger);
  color: var(--tnzi-ai-on-status);
}
.t-button--danger.t-button--primary:hover:not(:disabled) {
  background: color-mix(in srgb, var(--tnzi-ai-danger) 88%, black);
}
.t-button--danger.t-button--secondary,
.t-button--danger.t-button--soft {
  background: var(--tnzi-ai-danger-soft);
  color: var(--tnzi-ai-danger-text);
}
.t-button--danger.t-button--secondary:hover:not(:disabled),
.t-button--danger.t-button--soft:hover:not(:disabled) {
  background: color-mix(in srgb, var(--tnzi-ai-danger) 18%, transparent);
}
.t-button--danger.t-button--ghost,
.t-button--danger.t-button--link {
  color: var(--tnzi-ai-danger-text);
}
.t-button--danger.t-button--ghost:hover:not(:disabled) {
  background: var(--tnzi-ai-danger-soft);
  color: var(--tnzi-ai-danger-text);
}

/* On a dark bar: the bar's own text colour, and a tint of it on hover. */
.t-button--inverse.t-button--ghost,
.t-button--inverse.t-button--link,
.t-button--inverse.t-button--ghost:hover:not(:disabled),
.t-button--inverse.t-button--link:hover:not(:disabled) {
  color: inherit;
}
.t-button--inverse.t-button--ghost:hover:not(:disabled) {
  background: color-mix(in srgb, currentColor 14%, transparent);
}
.t-button:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
}
.t-button:disabled {
  opacity: var(--tnzi-ai-disabled-opacity);
  cursor: default;
}
.t-button.is-loading {
  opacity: 0.8;
  cursor: progress;
}
@media (prefers-contrast: more) {
  .t-button--ghost {
    box-shadow: inset 0 0 0 var(--tnzi-ai-border-width) var(--tnzi-ai-border);
  }
}
</style>
