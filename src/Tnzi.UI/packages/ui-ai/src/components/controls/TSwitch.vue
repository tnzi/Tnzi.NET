<script setup lang="ts">
/**
 * TSwitch - an on/off switch (`role="switch"`).
 *
 * It is a native button, so Space and Enter toggle it as they press any
 * button, and a `<label>` wrapping it or pointing at it toggles it too. While
 * `loading` the change is in flight: it shows the state being saved and takes
 * no clicks. Off, the track is the strong border colour with a white knob
 * (`--tnzi-ai-switch-knob`); on, the accent with what reads on the accent.
 *
 * `size` names the row it sits in: `tiny` 28x16, `sm` 34x20 (default), `md`
 * 38x22, `lg` 44x26; without one it takes its scope's.
 */
import { useControlSize, type ControlSize } from '../../headless/control-config'

const props = withDefaults(
  defineProps<{
    modelValue: boolean
    /** Names the switch for screen readers when no visible label is attached to it. */
    label?: string
    disabled?: boolean
    loading?: boolean
    size?: ControlSize
  }>(),
  { label: '', disabled: false, loading: false, size: undefined },
)

const resolvedSize = useControlSize(() => props.size)

const emit = defineEmits<{ 'update:modelValue': [value: boolean] }>()
</script>

<template>
  <button
    type="button"
    role="switch"
    class="t-switch"
    :data-size="resolvedSize"
    :class="{ 'is-on': modelValue, 'is-loading': loading }"
    :aria-checked="modelValue"
    :aria-label="label || undefined"
    :aria-busy="loading || undefined"
    :disabled="disabled || loading"
    @click="emit('update:modelValue', !modelValue)"
  >
    <span class="t-switch__knob" />
  </button>
</template>

<style scoped>
.t-switch {
  /* Its own text metrics, not the page reset's (which differ: 1.15 and the
     system font in most resets, `inherit` under a utility preflight). */
  font-family: inherit;
  font-size: 100%;
  line-height: 1.5;
  position: relative;
  flex-shrink: 0;
  --_sw-w: 34px;
  --_sw-h: 20px;
  width: var(--_sw-w);
  height: var(--_sw-h);
  padding: 0;
  border: none;
  border-radius: var(--tnzi-ai-radius-pill);
  background: var(--tnzi-ai-border-strong);
  cursor: pointer;
  transition: background var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-switch[data-size='tiny'] {
  --_sw-w: 28px;
  --_sw-h: 16px;
}
.t-switch[data-size='md'] {
  --_sw-w: 38px;
  --_sw-h: 22px;
}
.t-switch[data-size='lg'] {
  --_sw-w: 44px;
  --_sw-h: 26px;
}
.t-switch.is-on {
  background: var(--tnzi-ai-accent);
}
.t-switch__knob {
  position: absolute;
  top: 2px;
  left: 2px;
  width: calc(var(--_sw-h) - 4px);
  height: calc(var(--_sw-h) - 4px);
  border-radius: 50%;
  background: var(--tnzi-ai-switch-knob);
  box-shadow: var(--tnzi-ai-shadow-sm);
  transition:
    transform var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing),
    background var(--tnzi-ai-duration-fast) var(--tnzi-ai-easing);
}
.t-switch.is-on .t-switch__knob {
  transform: translateX(calc(var(--_sw-w) - var(--_sw-h)));
  /* What goes on the accent: ink on a light one, white on a dark one. */
  background: var(--tnzi-ai-on-accent);
}
.t-switch:focus-visible {
  outline: var(--tnzi-ai-focus-outline);
  outline-offset: var(--tnzi-ai-focus-outline-offset);
}
.t-switch:disabled {
  opacity: var(--tnzi-ai-disabled-opacity);
  cursor: default;
}
.t-switch.is-loading {
  opacity: 0.7;
  cursor: progress;
}
@media (prefers-reduced-motion: reduce) {
  .t-switch,
  .t-switch__knob {
    transition: none;
  }
}
</style>
