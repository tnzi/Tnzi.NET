<script setup lang="ts">
/**
 * TAvatar - a person, an agent or an account as a round picture: the `src`
 * image, or, when there is none or it fails to load, the `name`'s initials on
 * a colour picked from `seed` (or the name), or `icon` when there is no name
 * (or with `preferIcon`). `#fallback` replaces the initials and icon.
 *
 * `size` is a tier, so a row's avatar is as tall as its buttons (`tiny` 22,
 * `sm` 28, `md` 34, `lg` 40; by default its scope's), `xl` 56 or `2xl` 80 for a
 * profile's head, or a number of px. `shape` is `circle` (default), `rounded`
 * or `square`.
 *
 * `status` (`online`, `away`, `busy`, `offline`, `invisible`, any case) puts a
 * presence dot on the bottom-right corner; `#badge` puts anything else there
 * instead. The picture's `alt` is `alt` or the name; without a picture the
 * initials are hidden from screen readers and the box is named by the name.
 */
import { computed, ref, watch } from 'vue'
import { Icon } from '@iconify/vue'
import { useControlSize, type ControlSize } from '../../headless/control-config'
import { avatarColor, avatarDiameter, avatarInitials, type AvatarSize } from './avatar'

const props = withDefaults(
  defineProps<{
    src?: string | null
    name?: string | null
    /** What picks the colour (a stable id); the name when unset. */
    seed?: string | null
    size?: AvatarSize | number
    shape?: 'circle' | 'rounded' | 'square'
    /** Shown when there is no picture and no name, or always with `preferIcon`. */
    icon?: string
    preferIcon?: boolean
    maxInitials?: 1 | 2
    /** The box's colour instead of the one picked from the seed. */
    color?: string
    alt?: string
    /** A presence dot on the corner. */
    status?: string | null
  }>(),
  {
    src: null,
    name: null,
    seed: null,
    size: undefined,
    shape: 'circle',
    icon: 'lucide:user',
    preferIcon: false,
    maxInitials: 1,
    color: undefined,
    alt: undefined,
    status: null,
  },
)

const slots = defineSlots<{ badge?: () => unknown; fallback?: () => unknown }>()

const scoped = useControlSize(() => (typeof props.size === 'string' && props.size in { tiny: 1, sm: 1, md: 1, lg: 1 } ? (props.size as ControlSize) : undefined))
const diameter = computed(() => avatarDiameter(props.size === undefined ? scoped.value : props.size))

/* A broken or expired address falls back to the initials; a new one gets a fresh try. */
const failed = ref(false)
watch(() => props.src, () => (failed.value = false))

const showsImage = computed(() => !!props.src && !failed.value)
const hasName = computed(() => !!props.name?.trim())
const showsIcon = computed(() => !showsImage.value && !!props.icon && (props.preferIcon || !hasName.value))
const initials = computed(() => avatarInitials(props.name, props.maxInitials))

const PRESENCE = ['online', 'away', 'busy', 'invisible'] as const
const presence = computed(() => {
  if (props.status == null || slots.badge) return null
  const kind = props.status.toLowerCase()
  return (PRESENCE as readonly string[]).includes(kind) ? kind : 'offline'
})

const boxStyle = computed(() => {
  const d = diameter.value
  return {
    width: `${d}px`,
    height: `${d}px`,
    borderRadius: props.shape === 'circle' ? '50%' : props.shape === 'square' ? '0' : `${Math.max(4, Math.round(d * 0.22))}px`,
    background: showsImage.value ? props.color ?? 'var(--tnzi-ai-fill-secondary)' : props.color ?? avatarColor(props.seed ?? props.name),
    fontSize: `${Math.round(d * (initials.value.length > 1 ? 0.36 : 0.42))}px`,
    '--_dot': `${Math.max(8, Math.round(d * 0.28))}px`,
  }
})
</script>

<template>
  <span class="t-avatar" :style="boxStyle" :role="showsImage ? undefined : 'img'" :aria-label="showsImage ? undefined : alt ?? name ?? undefined" data-avatar>
    <img v-if="showsImage" :src="src ?? ''" :alt="alt ?? name ?? ''" class="t-avatar__image" @error="failed = true" />
    <slot v-else name="fallback">
      <Icon v-if="showsIcon" :icon="icon" class="t-avatar__icon" aria-hidden="true" />
      <span v-else class="t-avatar__initials" aria-hidden="true">{{ initials }}</span>
    </slot>
    <span v-if="$slots.badge" class="t-avatar__badge"><slot name="badge" /></span>
    <span v-else-if="presence" class="t-avatar__status" :class="`t-avatar__status--${presence}`" :data-status="presence" />
  </span>
</template>

<style scoped>
.t-avatar {
  position: relative;
  display: inline-flex;
  flex: none;
  align-items: center;
  justify-content: center;
  vertical-align: middle;
  color: #fff;
  user-select: none;
}
.t-avatar__image {
  width: 100%;
  height: 100%;
  border-radius: inherit;
  object-fit: cover;
}
.t-avatar__initials {
  font-weight: 600;
  line-height: 1;
}
.t-avatar__icon {
  width: 56%;
  height: 56%;
}
.t-avatar__badge {
  position: absolute;
  right: 0;
  bottom: 0;
  line-height: 0;
}
.t-avatar__status {
  position: absolute;
  right: -1px;
  bottom: -1px;
  width: var(--_dot);
  height: var(--_dot);
  box-sizing: border-box;
  border: 2px solid var(--tnzi-ai-bg);
  border-radius: 50%;
}
.t-avatar__status--online { background: var(--tnzi-ai-success); }
.t-avatar__status--away { background: var(--tnzi-ai-warning); }
.t-avatar__status--busy { background: var(--tnzi-ai-danger); }
.t-avatar__status--offline { background: var(--tnzi-ai-text-tertiary); }
.t-avatar__status--invisible { border-color: var(--tnzi-ai-text-tertiary); background: var(--tnzi-ai-bg); }
</style>
