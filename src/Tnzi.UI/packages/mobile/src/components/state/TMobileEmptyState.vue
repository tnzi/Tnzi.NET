<script setup lang="ts">
/**
 * TMobileEmptyState - what a page or a list shows when there is nothing in
 * it: a picture, a title, a line of explanation and an action, centred.
 *
 * `#icon` takes an icon (any icon system; drawn 48 px in the secondary text
 * colour) or `#image` an illustration (drawn as it is). `title` / `#title`,
 * `description` / `#description`. The action: `actionText` and `@action`
 * (a `secondary` `TMobileButton`), or anything in `#actions`.
 *
 * Fills the page's height and centres itself by default; `compact` makes it
 * a block inside other content (an empty section of a longer page).
 * Class hooks: `tnzi-mobile-empty-state` (`--compact`), `__icon`, `__image`,
 * `__title`, `__description`, `__actions`.
 */
import TMobileButton from '../form/TMobileButton.vue';

defineOptions({ name: 'TMobileEmptyState' });

const props = withDefaults(defineProps<{
  title?: string;
  description?: string;
  /** Text of the action button (emits `action`). */
  actionText?: string;
  /** A block in other content instead of filling the page. */
  compact?: boolean;
}>(), {
  title: undefined,
  description: undefined,
  actionText: undefined,
  compact: false,
});

const emit = defineEmits<{ (e: 'action', event: MouseEvent): void }>();

defineSlots<{
  icon?: () => unknown;
  image?: () => unknown;
  title?: () => unknown;
  description?: () => unknown;
  actions?: () => unknown;
  /** Anything under the description, above the actions. */
  default?: () => unknown;
}>();
</script>

<template>
  <div class="tnzi-mobile-empty-state" :class="{ 'tnzi-mobile-empty-state--compact': props.compact }">
    <div v-if="$slots.image" class="tnzi-mobile-empty-state__image"><slot name="image" /></div>
    <div v-else-if="$slots.icon" class="tnzi-mobile-empty-state__icon" aria-hidden="true"><slot name="icon" /></div>
    <div v-if="props.title || $slots.title" class="tnzi-mobile-empty-state__title">
      <slot name="title">{{ props.title }}</slot>
    </div>
    <div v-if="props.description || $slots.description" class="tnzi-mobile-empty-state__description">
      <slot name="description">{{ props.description }}</slot>
    </div>
    <slot />
    <div v-if="props.actionText || $slots.actions" class="tnzi-mobile-empty-state__actions">
      <slot name="actions">
        <TMobileButton variant="secondary" :text="props.actionText" @click="(e: MouseEvent) => emit('action', e)" />
      </slot>
    </div>
  </div>
</template>

<style>
.tnzi-mobile-empty-state {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 8px;
  box-sizing: border-box;
  min-height: 60%;
  padding: 48px 32px;
  text-align: center;
}
.tnzi-mobile-empty-state--compact {
  min-height: 0;
  padding: 32px 24px;
}
.tnzi-mobile-empty-state__icon {
  display: inline-flex;
  margin-bottom: 8px;
  font-size: var(--tnzi-mobile-empty-icon-size, 48px);
  line-height: 0;
  color: var(--tnzi-mobile-text-secondary);
}
.tnzi-mobile-empty-state__icon svg {
  width: 1em;
  height: 1em;
}
.tnzi-mobile-empty-state__image {
  margin-bottom: 8px;
  line-height: 0;
}
.tnzi-mobile-empty-state__title {
  font-size: var(--tnzi-mobile-font-title3);
  font-weight: 600;
  line-height: 1.25;
}
.tnzi-mobile-empty-state__description {
  max-width: 320px;
  font-size: var(--tnzi-mobile-font-subheadline);
  line-height: 1.4;
  color: var(--tnzi-mobile-text-secondary);
}
.tnzi-mobile-empty-state__actions {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: 12px;
  margin-top: 16px;
}
</style>
