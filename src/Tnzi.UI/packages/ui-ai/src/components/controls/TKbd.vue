<script setup lang="ts">
/**
 * TKbd - a keyboard shortcut as key caps: `keys="Mod+K"` (or an array).
 * `Mod` is ⌘ on a Mac and Ctrl elsewhere; `Shift`, `Alt` / `Option`, `Enter`,
 * `Esc`, the arrows and the like are drawn as their usual symbols on a Mac and
 * words elsewhere. The whole shortcut is read once by a screen reader
 * ("Control K"), not cap by cap.
 *
 * `size` is the row it sits in: caps 18 / 20 / 22 / 24px tall for `tiny` /
 * `sm` / `md` / `lg` (its scope's when unset), so it fits beside a menu entry
 * or a tooltip's words.
 */
import { computed } from 'vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { formatShortcut } from './kbd'

const props = withDefaults(
  defineProps<{
    keys: string | readonly string[]
    /** Draw for a Mac (`true`) or not (`false`); unset asks the browser. */
    mac?: boolean
    size?: ControlSize
  }>(),
  { mac: undefined, size: undefined },
)

const resolvedSize = useControlSize(() => props.size)
const isMac = computed(() =>
  props.mac ?? (typeof navigator !== 'undefined' && /Mac|iPhone|iPad/.test(navigator.platform || navigator.userAgent)),
)
const shortcut = computed(() => formatShortcut(props.keys, isMac.value))
</script>

<template>
  <span class="t-kbd" :data-size="resolvedSize" :aria-label="shortcut.spoken" role="img" data-kbd>
    <kbd v-for="(cap, i) in shortcut.caps" :key="i" class="t-kbd__cap" aria-hidden="true">{{ cap }}</kbd>
  </span>
</template>

<style scoped>
.t-kbd {
  --_kbd-h: 20px;
  display: inline-flex;
  flex: none;
  align-items: center;
  gap: var(--tnzi-ai-space-3xs);
  vertical-align: middle;
}
.t-kbd[data-size='tiny'] { --_kbd-h: 18px; }
.t-kbd[data-size='md'] { --_kbd-h: 22px; }
.t-kbd[data-size='lg'] { --_kbd-h: 24px; }
.t-kbd__cap {
  box-sizing: border-box;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: var(--_kbd-h);
  height: var(--_kbd-h);
  padding: 0 var(--tnzi-ai-space-2xs);
  border-radius: var(--tnzi-ai-radius-inner);
  background: var(--tnzi-ai-surface-muted);
  box-shadow: inset 0 calc(-1 * var(--tnzi-ai-border-width)) 0 var(--tnzi-ai-neutral-border);
  color: var(--tnzi-ai-text-secondary);
  font-family: var(--tnzi-ai-font-body);
  font-size: var(--tnzi-ai-font-size-xs);
  font-weight: var(--tnzi-ai-font-weight-control);
  line-height: 1;
}
</style>
