<script setup lang="ts">
/**
 * TMobileMessages - the scrolling message area of a conversation page. Put
 * it in a `TMobilePage` with `messages` set; render the messages yourself in
 * the default slot (any components). New content keeps the list scrolled to
 * the newest message while the reader is at the bottom.
 */
import { EngineMessages } from '../../engine/components';

defineOptions({ name: 'TMobileMessages' });

const props = withDefaults(defineProps<{
  /** Newest message on top instead of at the bottom. */
  newestFirst?: boolean;
  /** Follow new messages only while scrolled to the newest edge. */
  scrollOnEdge?: boolean;
}>(), { newestFirst: false, scrollOnEdge: true });

defineSlots<{ default?: () => unknown }>();
</script>

<template>
  <EngineMessages
    class="tnzi-mobile-messages"
    :new-messages-first="props.newestFirst"
    :scroll-messages="true"
    :scroll-messages-on-edge="props.scrollOnEdge"
    :auto-layout="false"
  >
    <slot />
  </EngineMessages>
</template>
