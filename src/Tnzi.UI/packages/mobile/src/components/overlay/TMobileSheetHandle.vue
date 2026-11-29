<script setup lang="ts">
/** TMobileSheetHandle - the grabber on top of a draggable sheet (the `SheetHandle` part). */
defineOptions({ name: 'TMobileSheetHandle' });
</script>

<template>
  <div class="tnzi-mobile-sheet-handle" aria-hidden="true" />
</template>

<style>
.tnzi-mobile-sheet-handle {
  width: 36px;
  height: 5px;
  margin: 6px auto 4px;
  border-radius: 3px;
  background: var(--tnzi-mobile-sheet-handle, rgba(127, 127, 127, 0.45));
}
</style>
