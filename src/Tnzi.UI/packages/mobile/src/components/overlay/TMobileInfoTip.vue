<script setup lang="ts">
/**
 * TMobileInfoTip - an ⓘ that opens a popover with a supplementary note:
 * why a setting exists, what happens later, details most people skip.
 * Such notes stay out of the screen until asked for, instead of sitting
 * under a list as a paragraph.
 *
 * `text` is the note (or the default slot, for more than plain text);
 * `label` is the button's accessible name (default the localised "More
 * information"). The icon is 20 px with a 44 x 44 px touch target; a tap
 * does not reach the row or link around it. Put it beside a section title
 * (`TMobileList :tip`) or at a row's end (`TMobileListItem :tip`), or
 * anywhere in text.
 *
 * Colour `--tnzi-mobile-info-tip-color` (default the secondary text
 * colour); the popover is themed by `--tnzi-mobile-popover-bg` /
 * `--tnzi-mobile-popover-radius`. Class hooks `tnzi-mobile-info-tip`,
 * `tnzi-mobile-info-tip__popover`.
 */
import { nextTick, ref } from 'vue';
import { EnginePopover } from '../../engine/components';
import { overlayContainer } from '../../engine/shell';
import { useMobileI18n } from '../../i18n';

defineOptions({ name: 'TMobileInfoTip' });

const props = withDefaults(defineProps<{
  text?: string;
  /** Accessible name of the button. */
  label?: string;
}>(), {
  text: undefined,
  label: undefined,
});

defineSlots<{ default?: () => unknown; icon?: () => unknown }>();

const { t } = useMobileI18n();
const buttonEl = ref<HTMLButtonElement | null>(null);
// The engine reads the popover's anchor once, when the popover mounts, so it
// mounts on the first tap, when the button is there to point at.
const mounted = ref(false);
const opened = ref(false);
const container = ref<HTMLElement | undefined>(undefined);

async function toggle(event: MouseEvent): Promise<void> {
  // The ⓘ in a tappable row or a link must not tap the row too.
  event.preventDefault();
  event.stopPropagation();
  if (!mounted.value) {
    // Mounted closed, then opened: a popover that mounts already open is
    // drawn open where it stands (inside this span, clipped by the row)
    // without the engine moving it to the shell root and placing it.
    container.value = overlayContainer();
    mounted.value = true;
    await nextTick();
  }
  opened.value = !opened.value;
}
</script>

<template>
  <span class="tnzi-mobile-info-tip">
  <button
    ref="buttonEl"
    type="button"
    class="tnzi-mobile-info-tip__button"
    :aria-label="props.label ?? t('pageState.moreInfo')"
    :aria-expanded="opened ? 'true' : 'false'"
    @click="toggle"
  >
    <span class="tnzi-mobile-info-tip__icon" aria-hidden="true">
      <slot name="icon">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"><circle cx="12" cy="12" r="9.25" /><path d="M12 11v5.5" /><circle cx="12" cy="7.75" r=".6" fill="currentColor" /></svg>
      </slot>
    </span>
  </button>
  <EnginePopover
    v-if="mounted && buttonEl"
    v-model:opened="opened"
    class="tnzi-mobile-info-tip__popover"
    :target-el="buttonEl"
    :container-el="container"
  >
    <div class="tnzi-mobile-info-tip__content" role="note">
      <slot>{{ props.text }}</slot>
    </div>
  </EnginePopover>
  </span>
</template>

<style>
.tnzi-mobile-info-tip {
  display: inline-flex;
  vertical-align: middle;
}
.tnzi-mobile-info-tip__button {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  flex: none;
  width: 44px;
  height: 44px;
  margin: -12px -12px -12px -6px;
  padding: 0;
  border: 0;
  background: none;
  color: var(--tnzi-mobile-info-tip-color, var(--tnzi-mobile-text-secondary));
  cursor: pointer;
  vertical-align: middle;
  -webkit-tap-highlight-color: transparent;
}
.tnzi-mobile-info-tip__icon {
  display: inline-flex;
  line-height: 0;
  font-size: var(--tnzi-mobile-info-tip-size, 20px);
}
.tnzi-mobile-info-tip__icon svg {
  width: 1em;
  height: 1em;
}
.tnzi-mobile-info-tip__content {
  max-width: 280px;
  padding: 12px 16px;
  font-size: var(--tnzi-mobile-font-subheadline);
  line-height: 1.4;
}
</style>
