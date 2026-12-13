<script setup lang="ts">
/**
 * TMobileSheetBar - the bar on top of a bottom sheet: a title in the middle,
 * a text button on each side. `TMobileSheet` renders one under its handle
 * when given `title`, `cancelText`, `confirmText` or `closeText`; it is also
 * exported for a sheet that draws its header itself.
 *
 * The three shapes iOS uses:
 * - an editor: `cancel-text` on the left, `title`, `confirm-text` on the
 *   right (bold; `confirm-disabled`, `confirm-loading`). Cancel closes the
 *   sheet; confirm only emits `confirm`, so a save that fails leaves the
 *   sheet open, and the app closes it when the save went through.
 *   `cancel-disabled` greys the cancel button out while a save is in
 *   flight (`TMobileSheet` then also keeps the sheet from closing by a
 *   swipe or a tap on the backdrop);
 * - a picker or a read-only panel: `close-text` alone, on the right (bold);
 * - a viewer: `close-text` with `close-side="left"` and the actions in
 *   `#right` (share, more).
 *
 * `true` for a text uses the localised word (Cancel, Done, Done). Slots
 * `left`, `title`, `right` replace a side or the title. The side buttons are
 * the `NavbarButton` part, as in a page's navbar.
 */
import { computed, useSlots } from 'vue';
import { useMobileComponent } from '../../registry/mobile-components';
import { useMobileI18n } from '../../i18n';
import TMobileNavbarButton from '../shell/TMobileNavbarButton.vue';
import TMobilePreloader from './TMobilePreloader.vue';
import { useMobileSheet } from './sheet-context';
import { slotContentCount } from '../slot-content';

defineOptions({ name: 'TMobileSheetBar' });

const props = withDefaults(defineProps<{
  title?: string;
  /** Left button that closes the sheet (emits `cancel` first). `true`: "Cancel". */
  cancelText?: boolean | string;
  /** The cancel button cannot be tapped (a save in flight). */
  cancelDisabled?: boolean;
  /** Bold right button that emits `confirm` (the sheet stays open). `true`: "Done". */
  confirmText?: boolean | string;
  confirmDisabled?: boolean;
  /** A spinner in place of the confirm button; it cannot be tapped meanwhile. */
  confirmLoading?: boolean;
  /** Bold button that closes the sheet (emits `close` first). `true`: "Done". */
  closeText?: boolean | string;
  /** Which side the close button is on. */
  closeSide?: 'left' | 'right';
}>(), {
  title: undefined,
  cancelText: undefined,
  cancelDisabled: false,
  confirmText: undefined,
  confirmDisabled: false,
  confirmLoading: false,
  closeText: undefined,
  closeSide: 'right',
});

const emit = defineEmits<{
  (e: 'cancel'): void;
  (e: 'confirm'): void;
  (e: 'close'): void;
}>();

defineSlots<{ left?: () => unknown; title?: () => unknown; right?: () => unknown }>();
const slots = useSlots();

const { t } = useMobileI18n();
const sheet = useMobileSheet();
const NavbarButton = useMobileComponent('NavbarButton', TMobileNavbarButton);
const Preloader = useMobileComponent('Preloader', TMobilePreloader);

function label(value: boolean | string | undefined, fallbackKey: string): string | null {
  if (value === undefined || value === false) return null;
  return value === true ? t(fallbackKey) : value;
}

const cancelLabel = computed(() => label(props.cancelText, 'common.cancel'));
const confirmLabel = computed(() => label(props.confirmText, 'common.done'));
const closeLabel = computed(() => label(props.closeText, 'common.done'));

function onCancel(): void {
  if (props.cancelDisabled) return;
  emit('cancel');
  sheet?.close();
}

function onClose(): void {
  emit('close');
  sheet?.close();
}

function onConfirm(): void {
  if (props.confirmDisabled || props.confirmLoading) return;
  emit('confirm');
}

const closeOn = (side: 'left' | 'right') => closeLabel.value !== null && props.closeSide === side;
// Read in the render: slots are not reactive.
const hasLeft = () => slotContentCount(slots.left) > 0 || cancelLabel.value !== null || closeOn('left');
const hasRight = () => slotContentCount(slots.right) > 0 || confirmLabel.value !== null || closeOn('right');
</script>

<template>
  <div class="tnzi-mobile-sheet-bar">
    <div class="tnzi-mobile-sheet-bar__side tnzi-mobile-sheet-bar__side--left">
      <template v-if="hasLeft()">
        <slot name="left">
          <component :is="NavbarButton" v-if="cancelLabel !== null" class="tnzi-mobile-sheet-bar__cancel" :text="cancelLabel" :disabled="props.cancelDisabled" @click="onCancel" />
          <component :is="NavbarButton" v-if="closeOn('left')" class="tnzi-mobile-sheet-bar__close" :text="closeLabel!" strong @click="onClose" />
        </slot>
      </template>
    </div>
    <div class="tnzi-mobile-sheet-bar__title" role="heading" aria-level="2">
      <slot name="title">{{ props.title }}</slot>
    </div>
    <div class="tnzi-mobile-sheet-bar__side tnzi-mobile-sheet-bar__side--right">
      <template v-if="hasRight()">
        <slot name="right">
          <span v-if="confirmLabel !== null && props.confirmLoading" class="tnzi-mobile-sheet-bar__loading" role="status" :aria-label="confirmLabel">
            <component :is="Preloader" :size="20" />
          </span>
          <component
            :is="NavbarButton"
            v-else-if="confirmLabel !== null"
            class="tnzi-mobile-sheet-bar__confirm"
            :text="confirmLabel"
            strong
            :disabled="props.confirmDisabled"
            @click="onConfirm"
          />
          <component :is="NavbarButton" v-if="closeOn('right')" class="tnzi-mobile-sheet-bar__close" :text="closeLabel!" strong @click="onClose" />
        </slot>
      </template>
    </div>
  </div>
</template>

<style>
.tnzi-mobile-sheet-bar {
  display: grid;
  grid-template-columns: minmax(0, 1fr) auto minmax(0, 1fr);
  align-items: center;
  gap: 8px;
  min-height: var(--tnzi-mobile-sheet-bar-height, 52px);
  padding: 0 var(--tnzi-mobile-sheet-bar-padding-x, 16px);
  box-sizing: border-box;
}
.tnzi-mobile-sheet-bar__side {
  display: flex;
  align-items: center;
  gap: 16px;
  min-width: 0;
}
.tnzi-mobile-sheet-bar__side--right {
  justify-content: flex-end;
}
.tnzi-mobile-sheet-bar__title {
  max-width: 60vw;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  text-align: center;
  font-size: var(--tnzi-mobile-font-headline, 17px);
  font-weight: 600;
}
.tnzi-mobile-sheet-bar__loading {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: 44px;
  min-height: 44px;
}
</style>
