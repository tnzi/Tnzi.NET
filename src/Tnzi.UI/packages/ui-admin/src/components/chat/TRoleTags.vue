<template>
  <span v-if="shown.length" class="t-role-tags" :title="title">
    <span v-for="r in shown" :key="r" class="t-role-tags__tag">{{ r }}</span>
    <span v-if="rest > 0" class="t-role-tags__tag t-role-tags__tag--more">+{{ rest }}</span>
  </span>
</template>

<script setup lang="ts">
/**
 * A user's role names beside their name in chat (ChatOptions.ShowUserRoles),
 * e.g. the department. The server only sends roles when the feature is on, so
 * an empty or missing list renders nothing. Long lists collapse to `+N`; the
 * full list is in the tooltip.
 */
import { computed } from 'vue'

const props = withDefaults(
  defineProps<{
    roles?: readonly string[] | null
    /** How many tags to show before collapsing the rest into `+N`. */
    max?: number
  }>(),
  { roles: null, max: 2 },
)

const all = computed(() => props.roles ?? [])
const shown = computed(() => all.value.slice(0, Math.max(1, props.max)))
const rest = computed(() => all.value.length - shown.value.length)
const title = computed(() => all.value.join(', '))
</script>

<style scoped>
.t-role-tags {
  display: inline-flex;
  flex-shrink: 1;
  align-items: center;
  gap: 4px;
  min-width: 0;
  overflow: hidden;
  vertical-align: middle;
}

.t-role-tags__tag {
  flex-shrink: 1;
  min-width: 0;
  max-width: 96px;
  padding: 0 5px;
  border-radius: 4px;
  background: rgb(var(--tnzi-primary-rgb, 13 148 136) / 0.1);
  color: var(--tnzi-primary-text, #0a776e);
  font-size: 11px;
  font-weight: 500;
  line-height: 16px;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.t-role-tags__tag--more {
  flex-shrink: 0;
  background: rgb(var(--tnzi-base-text-rgb, 51 54 57) / 0.08);
  color: var(--chat-text-2, #6f6f6f);
}
</style>
