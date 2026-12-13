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
 * `loading` follows the waiting tiers (`useDeferredBusy`): the button refuses
 * clicks at once but looks the same, and only once the wait has lasted 200 ms
 * does it dim and show a spinner, which then stays at least 500 ms, so a quick
 * save shows nothing and a spinner never flashes by. The spinner takes the
 * place of `icon`; without one it is drawn over the content, which is hidden,
 * not removed, so the button keeps its width either way. `iconEnd` is an icon
 * after the label (the chevron of a button that opens a menu: "Today 13:45 ▾"),
 * beside or instead of `icon`. `inverse` is for a `ghost` or `link` button on a dark bar: it
 * takes the bar's text colour and its hover is a tint of that colour.
 *
 * With `href` it is a link that looks like this button (`<a>`): "Download",
 * "Open in a new tab", "Back to sign in". `download` saves the file (a name
 * for it, or `true` for the server's), `target` opens it elsewhere
 * (`_blank` adds `rel="noopener noreferrer"` unless `rel` is given). A
 * disabled or busy link drops its `href` and is announced as disabled. `type`
 * does not apply to a link.
 */
import { computed } from 'vue'
import { Icon } from '@iconify/vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { useDeferredBusy } from '../../headless/useDeferredBusy'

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
    /** Renders a link (`<a>`) to this address, drawn as this button. */
    href?: string
    /** With `href`: save the file instead of opening it; a string names it. */
    download?: boolean | string
    /** With `href`: where to open it (`_blank` for a new tab). */
    target?: string
    /** With `href`: the link's `rel`; `noopener noreferrer` for `target="_blank"` when unset. */
    rel?: string
  }>(),
  {
    variant: 'secondary', tone: 'default', size: undefined, type: 'button', icon: '', iconEnd: '', loading: false, disabled: false,
    block: false, inverse: false, href: undefined, download: undefined, target: undefined, rel: undefined,
  },
)

const resolvedSize = useControlSize(() => props.size)
const isLink = computed(() => props.href !== undefined)
const { showSpinner } = useDeferredBusy(() => props.loading)
/* Refuses clicks while busy and while a shown spinner is still held. */
const inactive = computed(() => props.disabled || props.loading || showSpinner.value)
/* Busy, with nothing drawn for it yet: looks like an enabled button. */
const pending = computed(() => !props.disabled && !showSpinner.value && props.loading)
/* No icon to stand in for: the spinner is drawn over the hidden content. */
const spinOver = computed(() => showSpinner.value && !props.icon)
/* The element's own attributes: a button's type and disabled, or a link's
   address (none while it cannot be followed). */
const elementAttrs = computed(() => {
  if (!isLink.value) return { type: props.type, disabled: inactive.value }
  if (inactive.value) return { role: 'link', 'aria-disabled': 'true' }
  const download = props.download === true ? '' : props.download === false ? undefined : props.download
  const rel = props.rel ?? (props.target === '_blank' ? 'noopener noreferrer' : undefined)
  return { href: props.href, download, target: props.target, rel }
})
</script>

<template>
  <component
    :is="isLink ? 'a' : 'button'"
    v-bind="elementAttrs"
    class="t-button t-sized"
    :data-size="resolvedSize"
    :class="[`t-button--${variant}`, { 't-button--danger': tone === 'danger', 't-button--block': block, 't-button--inverse': inverse, 'is-loading': showSpinner, 'is-pending': pending, 't-button--spin-over': spinOver, 'is-disabled': isLink && inactive }]"
    :aria-busy="loading || showSpinner || undefined"
  >
    <Icon v-if="showSpinner && icon" icon="lucide:loader-circle" class="t-button__icon t-button__spin" aria-hidden="true" data-button-spinner />
    <Icon v-else-if="icon" :icon="icon" class="t-button__icon" aria-hidden="true" />
    <span v-if="$slots.default" class="t-button__label"><slot /></span>
    <Icon v-if="iconEnd" :icon="iconEnd" class="t-button__icon" aria-hidden="true" data-button-icon-end />
    <Icon v-if="spinOver" icon="lucide:loader-circle" class="t-button__icon t-button__spin t-button__spin-over" aria-hidden="true" data-button-spinner />
  </component>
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
/* Without an icon the spinner sits over the content, which keeps its room. */
.t-button--spin-over > :not(.t-button__spin-over) {
  visibility: hidden;
}
.t-button__spin-over {
  position: absolute;
  inset: 0;
  margin: auto;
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
.t-button--primary:hover:not(:disabled:not(.is-pending)) {
  background: var(--tnzi-ai-fill-primary-hover);
}
.t-button--secondary {
  background: var(--tnzi-ai-fill-secondary);
  color: var(--tnzi-ai-text);
}
.t-button--secondary:hover:not(:disabled:not(.is-pending)) {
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
.t-button--ghost:hover:not(:disabled:not(.is-pending)) {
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
.t-button--soft:hover:not(:disabled:not(.is-pending)) {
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
.t-button--link:hover:not(:disabled:not(.is-pending)),
.t-button--link:focus-visible {
  text-decoration: underline;
  text-underline-offset: 3px;
}

/* Danger: a red fill on primary, red text elsewhere. */
.t-button--danger.t-button--primary {
  background: var(--tnzi-ai-danger);
  color: var(--tnzi-ai-on-status);
}
.t-button--danger.t-button--primary:hover:not(:disabled:not(.is-pending)) {
  background: color-mix(in srgb, var(--tnzi-ai-danger) 88%, black);
}
.t-button--danger.t-button--secondary,
.t-button--danger.t-button--soft {
  background: var(--tnzi-ai-danger-soft);
  color: var(--tnzi-ai-danger-text);
}
.t-button--danger.t-button--secondary:hover:not(:disabled:not(.is-pending)),
.t-button--danger.t-button--soft:hover:not(:disabled:not(.is-pending)) {
  background: color-mix(in srgb, var(--tnzi-ai-danger) 18%, transparent);
}
.t-button--danger.t-button--ghost,
.t-button--danger.t-button--link {
  color: var(--tnzi-ai-danger-text);
}
.t-button--danger.t-button--ghost:hover:not(:disabled:not(.is-pending)) {
  background: var(--tnzi-ai-danger-soft);
  color: var(--tnzi-ai-danger-text);
}

/* On a dark bar: the bar's own text colour, and a tint of it on hover. */
.t-button--inverse.t-button--ghost,
.t-button--inverse.t-button--link,
.t-button--inverse.t-button--ghost:hover:not(:disabled:not(.is-pending)),
.t-button--inverse.t-button--link:hover:not(:disabled:not(.is-pending)) {
  color: inherit;
}
.t-button--inverse.t-button--ghost:hover:not(:disabled:not(.is-pending)) {
  background: color-mix(in srgb, currentColor 14%, transparent);
}
.t-button:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
}
/* Busy with nothing drawn yet (`is-pending`) looks enabled; a spinning one has its own dimming below. */
.t-button:disabled:not(.is-pending, .is-loading),
.t-button.is-disabled:not(.is-pending, .is-loading) {
  opacity: var(--tnzi-ai-disabled-opacity);
  cursor: default;
}
/* A link drawn as a button: no underline (but `link`'s on hover), and one that
   cannot be followed takes no pointer, so no hover either. */
a.t-button {
  text-decoration: none;
}
a.t-button.is-disabled:not(.is-pending) {
  pointer-events: none;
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
