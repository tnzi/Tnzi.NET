<script setup lang="ts">
/**
 * @experimental
 * TComposerChip - one item waiting in the composer's attachment strip.
 *
 * The composer draws its own file chips with it, so a chip a host places in the
 * strip (`TThreadComposer` `#attachments`, `TChatApp` `#composer-attachments`)
 * looks and behaves exactly like a file: a thumbnail (`image`) or an icon
 * (`icon`, or the `#icon` slot), the name cut with an ellipsis, a quieter
 * secondary text (`detail`: a file's size, an item's kind) and a remove button.
 *
 * Removing is the owner's: the chip emits `remove` and the owner drops the item.
 * Inside a composer, when the button had keyboard focus, focus then goes to the
 * text box (caret at the end), so a keyboard user who removed a chip is not left
 * on a button that has gone. A tap or a click leaves focus alone: on a phone,
 * focusing the text box would open the keyboard.
 */
import { computed, inject, nextTick } from 'vue'
import { Icon } from '@iconify/vue'
import { useAiI18n } from '../../i18n/index'
import { COMPOSER_FOCUS_KEY } from './composer-chip'

const props = withDefaults(
  defineProps<{
    /** What the item is called: a file name, a report's title. Cut with an ellipsis when long. */
    name: string
    /** A quieter text after the name (a file's size, the item's kind). */
    detail?: string
    /** Iconify name shown before the name. Ignored when `image` is set or the `#icon` slot is used. */
    icon?: string
    /** Thumbnail URL shown before the name, in place of the icon. */
    image?: string
    /** Alternative text of the thumbnail. Defaults to `name`. */
    imageAlt?: string
    /** Show the remove button. Default true. */
    removable?: boolean
    /** Accessible name of the remove button. Defaults to the locale's "Remove attachment". */
    removeLabel?: string
    /** Tooltip of the chip. Defaults to the name followed by the detail, so a cut name can be read in full. */
    title?: string
  }>(),
  {
    detail: undefined,
    icon: 'lucide:file',
    image: undefined,
    imageAlt: undefined,
    removable: true,
    removeLabel: undefined,
    title: undefined,
  },
)

const emit = defineEmits<{
  /** The remove button was pressed. */
  remove: []
}>()

const t = useAiI18n()
const focusComposer = inject(COMPOSER_FOCUS_KEY, null)

const tooltip = computed(() => props.title ?? (props.detail ? `${props.name} · ${props.detail}` : props.name))

/* `:focus-visible` is how the browser tells keyboard focus from a pointer's. */
function hadKeyboardFocus(button: HTMLElement): boolean {
  if (document.activeElement !== button) return false
  try {
    return button.matches(':focus-visible')
  } catch {
    return true
  }
}

function onRemove(event: MouseEvent): void {
  const refocus = focusComposer != null && hadKeyboardFocus(event.currentTarget as HTMLElement)
  emit('remove')
  if (refocus) void nextTick(focusComposer)
}
</script>

<template>
  <div class="t-composer-chip" :title="tooltip">
    <slot name="icon">
      <img v-if="image" :src="image" :alt="imageAlt ?? name" class="t-composer-chip__img" />
      <Icon v-else :icon="icon" class="t-composer-chip__icon" aria-hidden="true" />
    </slot>
    <span class="t-composer-chip__name">{{ name }}</span>
    <span v-if="detail" class="t-composer-chip__detail">{{ detail }}</span>
    <button
      v-if="removable"
      type="button"
      class="t-composer-chip__remove"
      :aria-label="removeLabel ?? `${t.composer.removeAttachment}: ${name}`"
      @click="onRemove"
    >
      <Icon icon="lucide:x" />
    </button>
  </div>
</template>

<style scoped>
.t-composer-chip {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  max-width: 220px;
  padding: 4px 6px 4px 8px;
  border: none;
  border-radius: var(--tnzi-ai-radius-control);
  background: var(--tnzi-ai-fill-secondary);
  font-size: var(--tnzi-ai-font-size-xs);
  color: var(--tnzi-ai-text, #34322d);
}
.t-composer-chip__img {
  flex: none;
  width: 28px;
  height: 28px;
  border-radius: var(--tnzi-ai-radius-inner);
  object-fit: cover;
}
.t-composer-chip__icon {
  flex: none;
  font-size: var(--tnzi-ai-control-icon-size-sm);
  color: var(--tnzi-ai-text-secondary, rgba(0, 0, 0, 0.55));
}
.t-composer-chip__name {
  min-width: 0;
  max-width: 110px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.t-composer-chip__detail {
  flex: none;
  color: var(--tnzi-ai-text-tertiary, rgba(0, 0, 0, 0.4));
  font-size: var(--tnzi-ai-font-size-2xs);
  white-space: nowrap;
}
.t-composer-chip__remove {
  flex: none;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 18px;
  height: 18px;
  padding: 0;
  border: none;
  background: transparent;
  color: var(--tnzi-ai-text-tertiary, rgba(0, 0, 0, 0.4));
  border-radius: var(--tnzi-ai-radius-inner);
  cursor: pointer;
}
.t-composer-chip__remove:hover {
  background: var(--tnzi-ai-press, rgba(0, 0, 0, 0.06));
  color: var(--tnzi-ai-text, #34322d);
}
</style>
