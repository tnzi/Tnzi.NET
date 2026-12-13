<script setup lang="ts">
/**
 * @experimental
 * TSettingGroup - a titled block of settings inside a pane.
 *
 * Pairs with `TSettingRow`. Together they cover the shape that every settings
 * pane repeats: a small section heading, a stack of label/description/control
 * rows, and a rule separating one section from the next.
 *
 * The separator is drawn on the group's *top* edge and suppressed for the
 * first group, so a pane can render N groups without the consumer tracking
 * which one is last.
 *
 * The heading line: `tip` puts a `TInfoTip` right after the title (what the
 * whole group is about), `tipWidth` sizes its panel; `#end` puts a control at
 * the line's right end (a period switch over a usage chart, a "Reset" link),
 * centred on the title's line; it wraps under the title when the pane is narrow.
 */
import TInfoTip from '../controls/TInfoTip.vue'

withDefaults(
  defineProps<{
    /** Section heading. Ignored when the `title` slot is used. */
    title?: string
    /** Supplementary information behind a `TInfoTip` after the title. */
    tip?: string
    /** Width of the tip's panel: `sm` / `md` / `lg`, px, or a CSS length. */
    tipWidth?: 'sm' | 'md' | 'lg' | number | string
    /** Draw the top separator. Set false to butt a group against the previous
     *  one (e.g. two groups that read as a single block). */
    separator?: boolean
    /** Its anchor for a settings search: a result can lead to the whole group. */
    anchor?: string
  }>(),
  {
    title: '',
    tip: '',
    tipWidth: undefined,
    separator: true,
    anchor: undefined,
  },
)

defineSlots<{ title?: () => unknown; end?: () => unknown; default?: () => unknown }>()
</script>

<template>
  <section class="t-setting-group" :data-setting-anchor="anchor" :class="{ 't-setting-group--no-separator': !separator }">
    <div v-if="title || $slots.title || $slots.end" class="t-setting-group__head">
      <!-- The tip sits beside the heading, not in it: its panel is not part of the heading's name. -->
      <div v-if="title || $slots.title" class="t-setting-group__title-line">
        <h3 class="t-setting-group__title">
          <slot name="title">{{ title }}</slot>
        </h3>
        <span v-if="tip" class="t-setting-group__tip" data-setting-group-tip>
          <TInfoTip :text="tip" :width="tipWidth" />
        </span>
      </div>
      <div v-if="$slots.end" class="t-setting-group__end" data-setting-group-end>
        <slot name="end" />
      </div>
    </div>
    <div class="t-setting-group__body">
      <slot />
    </div>
  </section>
</template>

<style scoped>
.t-setting-group {
  padding-top: 0;
  margin-top: 0;
  border-top: none;
}
/* Sibling selector, not `:first-child`: a pane almost always renders its own
   heading element before the first group, so the first group is the parent's
   SECOND child and `:first-child` never matched it. Measured result was two
   parallel rules 24px apart - the pane heading's border-bottom and the
   group's border-top. Keying off "follows another group" makes the rule
   independent of whatever else the pane puts above. */
.t-setting-group + .t-setting-group {
  padding-top: 24px;
  margin-top: 24px;
  border-top: 1px solid var(--tnzi-ai-divider);
}
.t-setting-group--no-separator {
  padding-top: 0;
  margin-top: 0;
  border-top: none;
}
.t-setting-group__head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px 12px;
  margin: 0 0 4px;
}
.t-setting-group__end {
  display: flex;
  flex: none;
  align-items: center;
  gap: var(--tnzi-ai-gap-xs, 6px);
  margin-left: auto;
}
.t-setting-group__title-line {
  display: flex;
  align-items: center;
  gap: 2px;
  min-width: 0;
}
.t-setting-group__tip {
  display: inline-flex;
  flex: none;
}
.t-setting-group__title {
  min-width: 0;
  margin: 0;
  font-size: var(--tnzi-ai-font-size-md);
  font-weight: 600;
  letter-spacing: -0.01em;
  color: var(--tnzi-ai-text);
}
.t-setting-group__body {
  display: flex;
  flex-direction: column;
}
</style>
