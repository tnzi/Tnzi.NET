<script setup lang="ts">
/**
 * @experimental
 * TSettingRow - one label/description/control line inside a settings pane.
 *
 * The single most repeated shape in any settings surface: a name, an optional
 * explanatory line under it, and a control pinned to the right edge. Without
 * it every consumer re-derives the same flex row, and they drift.
 *
 * The control is the default slot, so it can be anything: a switch, a select,
 * a button, a read-only value, a cluster of buttons (8px apart). The label is
 * a flex line that wraps (6px between lines, 8px between items): the `#label`
 * slot can put an icon, a `TTag` or a `TInfoTip` beside the name, and `tip`
 * puts a `TInfoTip` after it without the slot.
 *
 * A label reads as a sentence: when the name wraps, a tip, tag or icon written
 * after it stays beside its last word and never drops onto a line of its own.
 * Elements written before the name (a link button with tags after it) are
 * items of the flex line, as they always were.
 *
 * @example
 * ```vue
 * <TSettingRow label="Browser notifications" description="Get notified when a task completes.">
 *   <TSwitch v-model="notify" label="Browser notifications" />
 * </TSettingRow>
 *
 * <TSettingRow label="Hosted apps changed by an administrator" tip="Changes made on the admin page.">
 *   <TSwitch v-model="hostingAdmin" label="Hosted apps changed by an administrator" />
 * </TSettingRow>
 *
 * <TSettingRow>
 *   <template #label>{{ t('kind.hostingAdmin') }}<TInfoTip :text="t('kind.hostingAdminTip')" /></template>
 *   <TSwitch v-model="hostingAdmin" :label="t('kind.hostingAdmin')" />
 * </TSettingRow>
 * ```
 */
import { computed, h, useSlots, type FunctionalComponent, type VNode } from 'vue'
import { useContentPageVariant } from '../../headless/content-page'
import TInfoTip from '../controls/TInfoTip.vue'
import { arrangeSettingRowLabel } from './setting-row-label'

const props = withDefaults(
  defineProps<{
    /** Row name. Ignored when the `label` slot is used. */
    label?: string
    /** Supplementary information behind a `TInfoTip` after the name (also
     *  after a `label` slot's content). */
    tip?: string
    /** Width of the tip's panel: `sm` / `md` / `lg` (the popover widths), px, or a CSS length; by default it fits the text, up to `sm`. */
    tipWidth?: 'sm' | 'md' | 'lg' | number | string
    /** Secondary line under the label. Ignored when the `description` slot is used. */
    description?: string
    /** Stack the control under the text instead of pinning it right. Use for
     *  wide controls (a full-width input, a row of theme tiles). */
    stacked?: boolean
    /** Its anchor for a settings search (`SettingsIndexEntry.anchor`): `TSettingsDialog.reveal` scrolls to it and marks it. */
    anchor?: string
  }>(),
  {
    label: '',
    tip: '',
    tipWidth: undefined,
    description: '',
    stacked: false,
    anchor: undefined,
  },
)

/* In a dialog's content area the row packs tighter: label and control stay on
   one line unless the pane is too narrow for both, the words a step smaller. */
const variant = useContentPageVariant()
const compact = computed(() => variant.value === 'dialog')

/* The label's content, arranged so a trailing tip or tag keeps to the last
   word (`setting-row-label.ts`). A plain `label` with no tip is just text.
   Built while the row itself renders, as `<slot>` would be: the slot's reactive
   reads belong to the row's render effect, and every re-render of the row
   (a new slot from the parent, a forced slot update) builds it again. The
   result is handed to `LabelNodes` as a prop that is new each time, so it is
   patched whenever the row renders; a component without props would be
   skipped and keep stale content. */
const slots = useSlots()
function labelContent(): VNode[] {
  return arrangeSettingRowLabel(slots.label ? slots.label() : [props.label], props.tip ? h(TInfoTip, { text: props.tip, width: props.tipWidth }) : null)
}
const LabelNodes: FunctionalComponent<{ nodes: VNode[] }> = (p) => p.nodes
LabelNodes.props = ['nodes']
</script>

<template>
  <div class="t-setting-row" :data-setting-anchor="anchor" :class="{ 't-setting-row--stacked': stacked, 't-setting-row--compact': compact && !props.stacked }">
    <div class="t-setting-row__text">
      <div v-if="label || $slots.label" class="t-setting-row__label">
        <LabelNodes v-if="$slots.label || tip" :nodes="labelContent()" />
        <template v-else>{{ label }}</template>
      </div>
      <div v-if="description || $slots.description" class="t-setting-row__desc">
        <slot name="description">{{ description }}</slot>
      </div>
    </div>
    <div v-if="$slots.default" class="t-setting-row__control">
      <slot />
    </div>
  </div>
</template>

<style scoped>
/* Wraps when the label and the control do not fit side by side (a narrow
   settings sheet): the control moves under the label instead of squeezing the
   label to nothing or pushing past the pane. On a wide pane nothing wraps. */
.t-setting-row {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 10px 24px;
  padding: 14px 0;
}
.t-setting-row__text {
  flex: 1 1 12rem;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 2px;
}
/* A flex line, so an icon or a badge can sit beside the name (`#label` slot);
   it wraps when they do not fit, and may shrink below its content's width. */
.t-setting-row__label {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 6px 8px;
  min-width: 0;
  font-size: var(--tnzi-ai-font-size-md);
  font-weight: 500;
  color: var(--tnzi-ai-text);
}
/* From the first text on, the label is one item in inline flow: the words wrap
   one by one and an element after them flows with them, in an item span that
   gives it the line's gap and centres it on the text. The last character and
   the items ending the label do not wrap apart (`__label-keep`); inside an
   item, an element's own text wraps as before. */
.t-setting-row__label :deep(.t-setting-row__label-text) {
  min-width: 0;
  overflow-wrap: anywhere;
}
.t-setting-row__label :deep(.t-setting-row__label-keep) {
  white-space: nowrap;
}
.t-setting-row__label :deep(.t-setting-row__label-item) {
  margin-inline-start: 8px;
  white-space: normal;
}
.t-setting-row__label :deep(.t-setting-row__label-item > *) {
  vertical-align: middle;
}
.t-setting-row__desc {
  font-size: var(--tnzi-ai-font-size-sm);
  line-height: 1.5;
  color: var(--tnzi-ai-text-secondary);
}
/* The control must never be the thing that shrinks: a switch squeezed to 20px
   is unusable, while the description beside it reflows harmlessly. */
.t-setting-row__control {
  flex-shrink: 0;
  display: flex;
  align-items: center;
  gap: 8px;
}
/* A field in the control column takes the column's width
   (`--tnzi-ai-setting-control-width`), so the fields of a settings page line
   up; a switch or a button keeps its own. A field with a width of its own
   keeps that: the `width` prop (`data-width`), a width in its style, or a
   `w-*` class (`w-tz-sm`). */
.t-setting-row:not(.t-setting-row--stacked) .t-setting-row__control > :slotted(:is(.t-select-field, .t-search-select, .t-multi-select, input.t-input, select.t-select):not([data-width], [style*='width'], [class^='w-'], [class*=' w-'])) {
  /* A plain width, not min(..., 100%): the column sizes to its content, so a
     percentage of it would resolve to the field's own width. */
  width: var(--tnzi-ai-setting-control-width);
  max-width: 100%;
}

.t-setting-row--compact {
  container-type: inline-size;
  gap: var(--tnzi-ai-gap-xs) var(--tnzi-ai-gap-lg);
  padding: 10px 0;
}
/* A field in a compact row takes at most half the row, so a narrow pane (a
   phone's sheet) still has the label and the field side by side. As specific
   as the column-width rule above, and after it, so it wins. */
.t-setting-row.t-setting-row--compact:not(.t-setting-row--stacked) .t-setting-row__control > :slotted(:is(.t-select-field, .t-search-select, .t-multi-select, input.t-input, select.t-select):not([data-width], [style*='width'], [class^='w-'], [class*=' w-'])) {
  width: min(var(--tnzi-ai-setting-control-width), 50cqw);
}
/* A small basis: the text gives way to the control before the row wraps. */
.t-setting-row--compact .t-setting-row__text {
  flex: 1 1 8rem;
}
.t-setting-row--compact .t-setting-row__label {
  font-size: var(--tnzi-ai-font-size-sm);
}
.t-setting-row--compact .t-setting-row__desc {
  font-size: var(--tnzi-ai-font-size-xs);
}
.t-setting-row--stacked {
  flex-direction: column;
  align-items: stretch;
  gap: 10px;
}
/* The text's `flex: 1 1 12rem` is a WIDTH basis for the side-by-side row. In a
   column the basis is the main axis, so it becomes a 12rem HEIGHT and opens an
   empty band between the description and the control. Size to content here. */
.t-setting-row--stacked .t-setting-row__text {
  flex: none;
}
.t-setting-row--stacked .t-setting-row__control {
  justify-content: flex-start;
}
</style>
