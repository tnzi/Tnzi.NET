<script setup lang="ts">
/**
 * A list of setting rows as a consumer writes one: keyed rows in a `v-for`,
 * each `#label` a link button with a tag that shows only while the item has a
 * problem. The compiled template is what reaches `TSettingRow` in an app (a
 * new slot for a reused row, `v-if` branches in it), unlike a hand-written
 * render function.
 */
import TSettingRow from '../../../src/components/layout/TSettingRow.vue';
import TTag from '../../../src/components/controls/TTag.vue';

defineProps<{ items: readonly { name: string; title: string; problem: boolean }[] }>();
</script>

<template>
  <div>
    <TSettingRow v-for="item in items" :key="item.name">
      <template #label>
        <button class="skill">{{ item.title }}</button>
        <TTag v-if="item.problem" class="problem">may not load</TTag>
      </template>
    </TSettingRow>
  </div>
</template>
