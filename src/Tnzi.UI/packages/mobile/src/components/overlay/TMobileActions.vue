<script setup lang="ts">
/**
 * TMobileActions - an action sheet sliding up from the bottom.
 *
 * Give `groups` (each a list of actions; the last group is usually a lone
 * "Cancel") and listen to `select`, or fill the default slot with your own
 * markup. Buttons render through the `ActionsButton` part. A tap closes the
 * sheet.
 */
import { EngineActions, EngineActionsGroup, EngineActionsLabel } from '../../engine/components';
import { useMobileComponent } from '../../registry/mobile-components';
import TMobileActionsButton from './TMobileActionsButton.vue';


import type { MobileAction } from '../types';

defineOptions({ name: 'TMobileActions' });

const props = withDefaults(defineProps<{ groups?: MobileAction[][] }>(), { groups: () => [] });
const opened = defineModel<boolean>('opened', { default: false });
const emit = defineEmits<{ (e: 'select', action: MobileAction): void }>();
defineSlots<{ default?: () => unknown }>();

const Button = useMobileComponent('ActionsButton', TMobileActionsButton);
</script>

<template>
  <EngineActions
    class="tnzi-mobile-actions"
    :opened="opened"
    @actions:closed="opened = false"
    @actions:opened="opened = true"
  >
    <slot>
      <EngineActionsGroup v-for="(group, gi) in props.groups" :key="gi">
        <template v-for="(action, ai) in group" :key="ai">
          <EngineActionsLabel v-if="action.label">{{ action.text }}</EngineActionsLabel>
          <component
            :is="Button"
            v-else
            :text="action.text"
            :color="action.color"
            :bold="action.bold"
            :disabled="action.disabled"
            @click="emit('select', action)"
          />
        </template>
      </EngineActionsGroup>
    </slot>
  </EngineActions>
</template>
