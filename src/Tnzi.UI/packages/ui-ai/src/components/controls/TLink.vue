<script setup lang="ts">
/**
 * TLink - a link in running text or a row that goes somewhere: another page,
 * a file, an outside address. An `<a>`: it opens in a new tab, can be copied,
 * and reads as a link. An action that does something in place ("Retry",
 * "Show all") is `TButton variant="link"`, which looks the same.
 *
 * The one link look of the package: the accent as text, no underline at rest,
 * underlined on hover and keyboard focus (`tone="danger"` for a destructive
 * one, `tone="neutral"` for a quiet one in the text colour). `href` is the
 * address; `to` navigates with vue-router's `RouterLink` when the app installed
 * the router. `external` opens a new tab (`rel="noopener noreferrer"`) and
 * shows a small arrow after the words.
 *
 * It takes the size of the text around it. `size` (a tier) sets its type to a
 * tier's, for a link standing on its own beside controls of that tier.
 */
import { computed, getCurrentInstance, type Component } from 'vue'
import { Icon } from '@iconify/vue'
import type { ControlSize } from '../../headless/control-config'

const props = withDefaults(
  defineProps<{
    href?: string
    /** A vue-router location, used when the app installed the router. */
    to?: string | Record<string, unknown>
    external?: boolean
    tone?: 'accent' | 'neutral' | 'danger'
    icon?: string
    size?: ControlSize
  }>(),
  { href: undefined, to: undefined, external: false, tone: 'accent', icon: '', size: undefined },
)

const routerLink = getCurrentInstance()?.appContext.components.RouterLink as Component | undefined
const useRouter = computed(() => props.to !== undefined && Boolean(routerLink))
</script>

<template>
  <component
    :is="useRouter ? routerLink : 'a'"
    v-bind="useRouter ? { to } : { href: href ?? (typeof to === 'string' ? to : undefined) }"
    class="t-link"
    :class="[`t-link--${tone}`, { 't-sized': size }]"
    :data-size="size"
    :target="external ? '_blank' : undefined"
    :rel="external ? 'noopener noreferrer' : undefined"
    data-link
  >
    <Icon v-if="icon" :icon="icon" class="t-link__icon" aria-hidden="true" />
    <slot />
    <Icon v-if="external" icon="lucide:arrow-up-right" class="t-link__external" aria-hidden="true" />
  </component>
</template>

<style scoped>
.t-link {
  display: inline-flex;
  align-items: baseline;
  gap: var(--tnzi-ai-space-3xs);
  border-radius: var(--tnzi-ai-radius-inner);
  color: var(--tnzi-ai-accent-text);
  text-decoration: none;
  cursor: pointer;
}
.t-link.t-sized {
  font-size: var(--_fs);
}
.t-link--neutral { color: inherit; }
.t-link--danger { color: var(--tnzi-ai-danger-text); }
.t-link:hover,
.t-link:focus-visible {
  text-decoration: underline;
  text-underline-offset: 3px;
}
.t-link:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
}
.t-link__icon,
.t-link__external {
  flex: none;
  align-self: center;
  font-size: 0.9em;
}
.t-link__external {
  opacity: 0.7;
}
</style>
