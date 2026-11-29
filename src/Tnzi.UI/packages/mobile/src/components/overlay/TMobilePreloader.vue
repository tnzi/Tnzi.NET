<script setup lang="ts">
/** TMobilePreloader - the loading indicator (the `Preloader` part). */
import { EnginePreloader } from '../../engine/components';

defineOptions({ name: 'TMobilePreloader' });

const props = withDefaults(defineProps<{ size?: number }>(), { size: undefined });
</script>

<template>
  <EnginePreloader class="tnzi-mobile-preloader" :size="props.size" />
</template>
