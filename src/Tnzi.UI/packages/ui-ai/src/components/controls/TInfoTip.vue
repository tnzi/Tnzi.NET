<script setup lang="ts">
/**
 * TInfoTip - a small "i" button with a line of supplementary information
 * beside it (a toggletip).
 *
 * With a mouse, pointing at the button opens the text (a moment's rest, so a
 * pointer passing over it does not flash it); it stays while the pointer is
 * on the button or moves onto the panel, and closes shortly after it has left
 * both. A hover leaves focus where it was. A click pins it open (a second
 * click closes it). A touch screen has no hover: a tap opens it, a tap
 * outside closes it. With the keyboard, Enter / Space on the focused button
 * opens it and moves focus into it; Escape closes it and focus goes back to
 * the button. A press outside or Tab out closes it too.
 *
 * A tooltip (`vTooltip`) is for the label of a control, which the control's
 * accessible name already carries; on a touch screen it shows only on a long
 * press, which nobody finds unless they know. Information a person on a phone
 * must be able to reach ("Sorting orders only the rows shown on this page")
 * goes behind this button instead.
 *
 * The text is `text` or the default slot. The button is named by `label`
 * ("More information" by default, from the app's catalogue) for screen
 * readers only: no tooltip shows it, since the "i" already says there is
 * more. The panel is a `TPopover` (`openOnHover`; a non-modal dialog named by
 * the same words).
 */
import TIconButton from './TIconButton.vue'
import TPopover from '../overlay/TPopover.vue'
import { useControlsText } from './controls-text'
import type { FloatingAlign, FloatingSide } from '../../headless/place-beside'
import type { ControlSize } from '../../headless/control-config'

withDefaults(
  defineProps<{
    text?: string
    /** Accessible name of the button and the panel; "More information" by default. */
    label?: string
    icon?: string
    side?: FloatingSide
    align?: FloatingAlign
    /** Width of the panel: `sm` / `md` / `lg` (the popover widths), px, or a CSS length; by default it fits the text, up to `sm`. */
    width?: 'sm' | 'md' | 'lg' | number | string
    /** The button's tier; `tiny` (22px) by default, to sit beside a label. */
    size?: ControlSize
  }>(),
  { text: '', label: '', icon: 'lucide:info', side: 'top', align: 'center', width: undefined, size: 'tiny' },
)

defineSlots<{ default?: () => unknown }>()

const words = useControlsText()
</script>

<template>
  <TPopover
    class="t-info-tip"
    :label="label || words.moreInfo"
    :side="side"
    :align="align"
    :width="width"
    open-on-hover
    data-info-tip
  >
    <template #trigger="{ toggle, attrs }">
      <TIconButton
        v-bind="attrs"
        class="t-info-tip__button"
        :icon="icon"
        :label="label || words.moreInfo"
        :size="size"
        :tooltip="false"
        data-info-tip-button
        @click="toggle"
      />
    </template>
    <slot>{{ text }}</slot>
  </TPopover>
</template>

<!-- The panel is TPopover's, not this component's root: its rules are global, under the component's own class, specific enough to win over the popover's own padding. -->
<style>
.t-popover-root > .t-popover.t-info-tip {
  max-width: min(var(--tnzi-ai-popover-width-sm), calc(100vw - 16px));
  padding: 8px 10px;
  font-size: var(--tnzi-ai-font-size-xs);
  line-height: 1.45;
  color: var(--tnzi-ai-text-secondary);
}
</style>

<style scoped>
.t-info-tip__button {
  color: var(--tnzi-ai-text-tertiary);
}
</style>
