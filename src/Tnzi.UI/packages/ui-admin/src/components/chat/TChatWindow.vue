<template>
  <!-- A window, not a dialog. `trap-focus` and `block-scroll` are off so the
       rest of the admin stays keyboard-reachable and scrollable while chat is
       open; the mask and the click-swallowing container are neutralised in
       styles/polish.css (they live outside this component's Teleport). -->
  <component
    :is="embedded ? FrameFree : NModal"
    v-bind="embedded ? {} : modalProps"
    @update:show="emit('update:show', $event)"
  >
    <div
      class="t-chat-window"
      :class="{
        't-chat-window--max': maximized,
        't-chat-window--dragging': dragging,
        't-chat-window--embedded': embedded,
      }"
      :style="embedded ? undefined : windowStyle"
    >
      <!-- No separate title strip anywhere: each column's 52px header hosts the
           window controls - the pane via #winctl (desktop: maximize+close,
           phone: close), the list via #actions (phone-only close, since the
           pane is hidden there while browsing the list). Both views therefore
           share one constant 52px top line with zero jump when switching. -->

      <!-- On phones the list and pane share one column and swap; the Transitions
           give an iOS-style push (pane slides in from the right over the list,
           the list parallax-shifts left). On desktop both are always shown
           (conditions stable) so the transitions never fire. -->
      <Transition name="t-chat-list">
        <TConversationList
          v-if="!isSm || !showPane"
          class="t-chat-window__left"
          :conversations="store.sortedConversations"
          :active-id="store.activeId"
          :my-status="store.myStatus"
          :my-name="auth.userInfo?.shortName || auth.userInfo?.displayName || auth.userInfo?.username"
          :my-avatar-file-id="auth.userInfo?.avatarId ?? undefined"
          :presence="store.config.enablePresence"
          :allow-invisible="store.config.allowInvisible"
          @select="onSelect"
          @new-chat="newChatShow = true"
          @set-status="(s) => store.setMyStatus(s)"
          @set-sticky="(id, v) => store.setMemberSettings(id, { isSticky: v })"
          @set-muted="(id, v) => store.setMemberSettings(id, { isMuted: v })"
          @mark-read="(id) => store.markRead(id)"
          @hide="(id) => store.hideConversation(id)"
          @delete="(id) => store.deleteConversation(id)"
        >
          <template v-if="isSm && !embedded" #actions>
            <button
              class="t-chat-window__winbtn t-chat-window__winbtn--close"
              :title="t('close')"
              @click="emit('update:show', false)"
            >
              <Icon icon="mdi:close" :width="16" />
            </button>
          </template>
        </TConversationList>
      </Transition>
      <Transition name="t-chat-pane">
        <TConversationPane
          v-if="!isSm || showPane"
          class="t-chat-window__right"
          :conversation="store.activeConversation"
          :messages="store.activeId ? (store.messagesByConv[store.activeId] ?? []) : []"
          :my-id="auth.userInfo?.id"
          :my-name="auth.userInfo?.shortName || auth.userInfo?.displayName || auth.userInfo?.username"
          :my-avatar-file-id="auth.userInfo?.avatarId ?? undefined"
          :uploading="uploading"
          :upload-progress="uploadProgress"
          :upload-kind="uploadKind"
          :upload-name="uploadName"
          :info-show="infoShow"
          :attachments="store.config.enableFileMessages"
          :member-roles="store.config.showUserRoles && store.activeId ? store.memberRolesByConv[store.activeId] : null"
          @send="onSendText"
          @pick-file="onPickFile"
          @drop-file="onDroppedFile"
          @toggle-info="infoShow = !infoShow"
          @update:info-show="infoShow = $event"
          @panel-changed="() => store.fetchConversations()"
          @open-conversation="onOpenConversation"
          @back="onBack"
          @drag-start="onDragStart"
          @retry="onRetry"
        >
          <!-- Window controls, rendered at the far right of the pane header on
               desktop (hidden on phones - the title strip has the close). -->
          <!-- The desktop window frame draws these when embedded; a second set
               inside the pane header would be two closes for one window. -->
          <template v-if="!embedded" #winctl>
            <div class="t-chat-window__winctl">
              <button
                v-if="!isSm"
                class="t-chat-window__winbtn"
                :title="maximized ? t('window.restore') : t('window.maximize')"
                @click="onToggleMaximize"
              >
                <Icon :icon="maximized ? 'mdi:window-restore' : 'mdi:window-maximize'" :width="15" />
              </button>
              <button
                class="t-chat-window__winbtn t-chat-window__winbtn--close"
                :title="t('close')"
                @click="emit('update:show', false)"
              >
                <Icon icon="mdi:close" :width="16" />
              </button>
            </div>
          </template>
        </TConversationPane>
      </Transition>
    </div>
  </component>

  <!-- New chat dialog -->
  <TNewChatDialog
    :show="newChatShow"
    @update:show="newChatShow = $event"
    @created="onChatCreated"
  />

  <!-- Hidden file input for media uploads (one picker - the message kind is
       derived from the chosen file's MIME type). -->
  <input
    ref="fileInputRef"
    type="file"
    accept="*/*"
    style="display: none"
    @change="onFileSelected"
  />
</template>

<script setup lang="ts">
import { ref, computed, defineComponent, watch, onMounted, onUnmounted } from 'vue'
import { NModal, useMessage } from 'naive-ui'
import { Icon } from '@iconify/vue'
import { MessageContentType } from '@tnzi/core/services/chat'
import { useStorageApi } from '@tnzi/core/services/storage'
import { formatFileSize } from '@tnzi/core'
import { useChatStore, type ChatMessageView } from '../../stores/useChatStore'
import { useAdminClient } from '../../plugin/client'
import { useAdminAuthStore } from '../../stores/useAdminAuthStore'
import { useBreakpoint } from '../../headless/useBreakpoint'
import { useChatSound } from '../../headless/useChatSound'
import { unwrapResult } from '../../services/_mappers'
import { translatePageKey, interpolate } from '../../i18n/translate'
import TConversationList from './TConversationList.vue'
import TConversationPane from './TConversationPane.vue'
import TNewChatDialog from './TNewChatDialog.vue'

const props = withDefaults(
  defineProps<{
    show?: boolean
    /**
     * Rendered inside a desktop window instead of floating in its own modal.
     *
     * The frame then owns the chrome - title bar, close, maximise, dragging,
     * z-order and the taskbar button - so this component must not draw a second
     * set of window controls or size itself. Chat used to be a modal even on
     * the desktop, which is why it sat permanently above every window and never
     * appeared in the taskbar.
     */
    embedded?: boolean
  }>(),
  { show: true, embedded: false },
)
const emit = defineEmits<{ 'update:show': [v: boolean] }>()

/**
 * Renders the content and nothing else. Standing in for `NModal` is how the
 * embedded mode drops the whole dialog apparatus (teleport, mask, container,
 * transition) without a second copy of the template.
 */
const FrameFree = defineComponent({
  setup: (_props, { slots }) => () => slots.default?.(),
})

const modalProps = computed(() => ({
  show: props.show,
  maskClosable: false,
  closeOnEsc: false,
  autoFocus: false,
  // Chat is a companion surface, not a dialog: it must not trap focus or lock
  // the page scroll. The mask and click-swallowing container are neutralised in
  // styles/polish.css - they live outside this component's Teleport.
  trapFocus: false,
  blockScroll: false,
  transformOrigin: 'center' as const,
}))

const store = useChatStore()
const auth = useAdminAuthStore()
const client = useAdminClient(false)
const { isSm } = useBreakpoint()
const sound = useChatSound()

// Send a text message, then play the gentle in-conversation tone as feedback for
// my own action (the server never echoes my message back, so this is the only
// place the sender hears it).
function onSendText(text: string): void {
  if (!store.activeId) return
  store.sendText(store.activeId, text)
    .then(() => sound.playMessage())
    .catch(() => {
      // A rejected send (the sender lost chat.use mid-session → 403, or a network
      // error) is now shown INLINE in the thread: the store keeps the attempted
      // message flagged failed and TMessageBubble renders a WeChat-style red retry
      // marker + reason. No toast - the in-window bubble is the feedback.
    })
}

function onRetry(message: ChatMessageView): void {
  if (!store.activeId || message.clientId == null) return
  void store.resendMessage(store.activeId, message.clientId).then(() => sound.playMessage()).catch(() => { /* re-failed: a fresh inline marker is shown */ })
}

const t = (k: string) => translatePageKey('chat', k)

// Naive message API for upload feedback. Resolved defensively so the component
// still mounts in unit tests (which don't wrap it in an <n-message-provider>);
// the admin shell (TAdminAppRoot) always provides one in the real app.
let message: ReturnType<typeof useMessage> | null = null
try {
  message = useMessage()
} catch {
  message = null
}

// Client-side guard mirroring the Storage module default (`StorageOptions.
// MaxFileSize` = 100 MB). The server is authoritative - a smaller deployment
// limit is still caught by the upload-result error below - but this gives
// instant feedback for an obviously-oversized file instead of streaming it all
// the way up only to be rejected.
const MAX_FILE_SIZE = 100 * 1024 * 1024

const showPane = ref(false)
const newChatShow = ref(false)
const infoShow = ref(false)
// Maximize the whole window to near-full-viewport and back to the 840×670 base.
const maximized = ref(false)

// ── Window dragging (by the conversation-pane header, via drag-start) ───────
// The window is centered by NModal; a translate offset moves it from there.
// Disabled while maximized (it already fills the viewport) and on phones (the
// window is near-fullscreen there - dragging only pushes it off-screen).
const dragOffset = ref({ x: 0, y: 0 })
// While true the transform transition is suppressed so the window tracks the
// cursor 1:1; when false (e.g. the resize recenter) transform changes animate.
const dragging = ref(false)
const windowStyle = computed(() =>
  maximized.value || isSm.value ? {} : { transform: `translate(${dragOffset.value.x}px, ${dragOffset.value.y}px)` },
)

let dragStart = { x: 0, y: 0, offX: 0, offY: 0 }
function onDragMove(e: MouseEvent) {
  dragOffset.value = { x: dragStart.offX + (e.clientX - dragStart.x), y: dragStart.offY + (e.clientY - dragStart.y) }
}
function onDragEnd() {
  dragging.value = false
  window.removeEventListener('mousemove', onDragMove)
  window.removeEventListener('mouseup', onDragEnd)
  document.body.style.userSelect = ''
}
function onDragStart(e: MouseEvent) {
  if (maximized.value || isSm.value) return
  dragStart = { x: e.clientX, y: e.clientY, offX: dragOffset.value.x, offY: dragOffset.value.y }
  dragging.value = true
  document.body.style.userSelect = 'none'
  window.addEventListener('mousemove', onDragMove)
  window.addEventListener('mouseup', onDragEnd)
}

// A viewport resize recenters the window: a stale drag offset that was fine at
// the old size can leave the window half (or fully) off-screen at the new one,
// with no way to grab it back - especially when crossing into the phone layout.
function onViewportResize() {
  if (dragOffset.value.x !== 0 || dragOffset.value.y !== 0) dragOffset.value = { x: 0, y: 0 }
}
onMounted(() => window.addEventListener('resize', onViewportResize))

function onToggleMaximize() {
  maximized.value = !maximized.value
  // Recenter when toggling so the offset from a previous drag doesn't linger.
  dragOffset.value = { x: 0, y: 0 }
}

// Closing the window resets transient view state so reopening is always a clean
// centered, base-size window - and, crucially, the info panel never reopens in a
// stale blank state (its content only loads on a show→true / id-change watch).
watch(
  () => props.show,
  (open) => {
    if (!open) {
      infoShow.value = false
      maximized.value = false
      dragOffset.value = { x: 0, y: 0 }
    }
  },
)

onUnmounted(() => {
  onDragEnd()
  window.removeEventListener('resize', onViewportResize)
})

function onSelect(id: string) {
  // Switching conversations closes the info panel so it never shows stale detail.
  infoShow.value = false
  void store.openConversation(id)
  if (isSm.value) showPane.value = true
}

// The panel asks to open a conversation (member → message, or a search hit).
function onOpenConversation(id: string) {
  infoShow.value = false
  void store.openConversation(id)
  if (isSm.value) showPane.value = true
}

function onBack() {
  // Nav-stack feel on phones: the back arrow first closes an open info panel,
  // then (on a second press) returns to the conversation list.
  if (infoShow.value) {
    infoShow.value = false
    return
  }
  showPane.value = false
}

// After TNewChatDialog creates a conversation (startDirect/createGroup already call
// openConversation internally), only flip the mobile pane into view - do NOT call
// openConversation again (that would be a redundant double-open).
function onChatCreated() {
  if (isSm.value) showPane.value = true
}

// File upload handling
const fileInputRef = ref<HTMLInputElement | null>(null)

// Upload progress state (threaded down to the composer so the user sees a live
// bar while a file/image uploads, instead of an unexplained pause before the
// bubble appears).
const uploading = ref(false)
const uploadProgress = ref(0)
const uploadKind = ref<'image' | 'file'>('file')
const uploadName = ref('')

function onPickFile() {
  fileInputRef.value?.click()
}

// Upload a file and send it as a message - shared by the attachment picker and
// drag-and-drop. The message kind is derived from the file's MIME type (images
// render as an inline preview bubble, everything else as a download chip).
async function uploadAndSend(file: File) {
  // The conversation the file was dropped into, captured now: the upload can
  // take a while and the list stays usable, so re-reading `activeId` after it
  // sent the file to whichever thread the user had moved on to.
  const conversationId = store.activeId
  if (!file || !conversationId || !client) return
  // Deployment gate - the entry points are hidden, but a stray drop can still
  // land here; the server rejects media messages regardless.
  if (!store.config.enableFileMessages) return

  // Reject an over-limit file up front with a clear message (previously the
  // upload just failed silently - no progress, no error).
  if (file.size > MAX_FILE_SIZE) {
    message?.error(interpolate(t('window.fileTooLarge'), { max: formatFileSize(MAX_FILE_SIZE) }))
    return
  }

  const isImage = !!file.type && file.type.startsWith('image/')

  uploading.value = true
  uploadProgress.value = 0
  uploadKind.value = isImage ? 'image' : 'file'
  uploadName.value = file.name
  try {
    const storageApi = useStorageApi(client)
    const result = await storageApi.upload(file, (p) => { uploadProgress.value = p })
    const uploaded = unwrapResult(result)
    if (!uploaded?.id) {
      // Surface the backend reason (e.g. size limit, 413) instead of swallowing it.
      const reason = (result as { message?: string } | null)?.message
      message?.error(reason || t('window.uploadFailed'))
      return
    }

    const contentType = isImage ? MessageContentType.Image : MessageContentType.File

    // The upload succeeded; the SEND can still be rejected (sender lost chat.use
    // → 403). That failure is shown INLINE as a failed media bubble with a retry
    // marker (the store keeps it), so swallow it here - only a genuine UPLOAD
    // failure (outer catch) still surfaces as a toast.
    try {
      await store.sendMedia(conversationId, {
        contentType,
        fileId: uploaded.id,
        fileName: uploaded.originalName || uploaded.fileName,
        fileSize: uploaded.size,
      })
      sound.playMessage()
    } catch { /* send rejected - inline failed bubble + retry, no toast */ }
  } catch (err: unknown) {
    // Upload itself failed (network / storage error) - a toast is right here
    // because no message was ever attempted.
    const reason = err instanceof Error ? err.message : ''
    message?.error(reason || t('window.uploadFailed'))
  } finally {
    uploading.value = false
    uploadProgress.value = 0
    uploadName.value = ''
  }
}

async function onFileSelected(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  if (file) await uploadAndSend(file)
  if (input) input.value = ''
}

function onDroppedFile(file: File) {
  void uploadAndSend(file)
}
</script>

<style scoped>
/* Embedded in a desktop window: the frame owns the size, the position and the
   chrome, so drop everything this component uses to be a floating window of its
   own. Without this it would keep its fixed 840x670 and its own shadow inside a
   frame that already has both. */
.t-chat-window--embedded {
  width: 100%;
  height: 100%;
  max-width: none;
  max-height: none;
  border-radius: 0;
  border: none;
  box-shadow: none;
}

.t-chat-window {
  /* Chat-scoped palette - derived from the admin theme tokens so the window
     follows the active primary colour AND light/dark mode. Accents (Send button,
     active conversation) use the theme primary; surfaces/text/borders use the
     functional tokens. The self-bubble keeps the SIGNATURE WeChat green - a
     deliberate brand identity that does NOT follow the theme accent (a consumer
     that wants a different bubble color overrides `--chat-green` via style).
     Every value carries a light-mode fallback so the components still render
     standalone (e.g. in unit tests without the theme stylesheet). */
  --chat-green: #95ec69;
  --chat-green-text: #0d0d0d;
  --chat-send: var(--tnzi-primary-600, #158278);
  --chat-send-hover: var(--tnzi-primary-700, #19665e);
  --chat-send-disabled: rgb(var(--tnzi-primary-rgb, 13 148 136) / 0.4);
  /* Destructive actions (delete / retry / close-hover) - a fixed red (this was
     previously an undefined token that every reference fell back to). Defining
     it removes the latent undefined-var; a consumer can still override it. */
  --chat-danger: #e64340;
  --chat-bg: var(--tnzi-bg-deep, #f5f6f8);
  --chat-list-bg: var(--tnzi-container-bg, #ffffff);
  --chat-surface: var(--tnzi-container-bg, #ffffff);
  --chat-search-bg: rgb(var(--tnzi-base-text-rgb, 51 54 57) / 0.08);
  --chat-border: var(--tnzi-border, #e6e6e6);
  --chat-hover: rgb(var(--tnzi-base-text-rgb, 51 54 57) / 0.05);
  --chat-active: rgb(var(--tnzi-base-text-rgb, 51 54 57) / 0.10);
  --chat-system-bg: rgb(var(--tnzi-base-text-rgb, 51 54 57) / 0.05);
  --chat-text: var(--tnzi-base-text, #1f1f1f);
  --chat-text-2: var(--tnzi-base-text-muted, #6f6f6f);
  --chat-text-3: rgb(var(--tnzi-base-text-rgb, 51 54 57) / 0.45);

  display: grid;
  /* 250px conversation list + 590px conversation pane = 840px base width.
     The pane is the flexible column so the list keeps its fixed footprint. */
  grid-template-columns: 250px minmax(0, 1fr);
  /* Single row on desktop: each column owns the full window height. The
     pane's 52px header doubles as the drag strip and hosts the window
     controls, aligning with the list's avatar/search row. Bounding the row
     to the window height keeps the pane's flex layout (header / scrolling
     messages / composer) constrained instead of the content height pushing
     the composer out of the clipped box. */
  grid-template-rows: minmax(0, 1fr);
  /* Responsive: shrink with the viewport instead of overflowing it. */
  width: min(840px, 94vw);
  height: min(670px, 90vh);
  background: var(--chat-bg);
  /* Follow the theme's radius (the Theme Drawer writes --tnzi-admin-radius-lg
     onto :root, which cascades to this teleported modal). */
  border-radius: var(--tnzi-admin-radius-lg, 12px);
  overflow: hidden;
  /* A 1px ring, then the lift. The ring is not decoration: this window floats
     over an UNDIMMED page (chat is a companion surface, not a dialog - see the
     mask removal in styles/polish.css), and `--chat-bg` resolves to
     `--tnzi-bg-deep`, which is within a few RGB steps of the admin canvas.
     While the mask was still there the page behind was dimmed 45%, which is
     what used to draw that edge.

     This used to be a hand-rolled 1px ring at 16% of the TEXT colour, which
     drew the edge but drew it in a colour nothing else in the shell uses -
     `--tnzi-border` is rgb(239 239 245); the text token is rgb(51 54 57), so
     the window read as outlined in near-black while every other surface was
     outlined in near-white. The overlay tier does the same job with the same
     values as every other floating surface, and its ambient layer is what
     marks the top edge that a purely downward shadow leaves bare. */
  border: var(--tnzi-surface-overlay-border);
  box-shadow: var(--tnzi-surface-overlay-shadow);
  /* transform animates the recenter snap (viewport resize / restore); while
     actively dragging the --dragging class suppresses it so the window stays
     glued to the cursor. */
  transition: width 0.18s ease, height 0.18s ease, transform 0.3s cubic-bezier(0.22, 1, 0.36, 1);
}

.t-chat-window--dragging {
  transition: none;
}

/* Maximized: near-full-viewport (desktop only - phones are already full-screen). */
.t-chat-window--max {
  width: 96vw;
  height: 92vh;
}

.t-chat-window__left,
.t-chat-window__right {
  min-width: 0;
  min-height: 0;
  height: 100%;
}

.t-chat-window__left {
  grid-column: 1;
  grid-row: 1;
}

.t-chat-window__right {
  grid-column: 2;
  grid-row: 1;
}

/* ── Window controls ─────────────────────────────────────────────────────── */
.t-chat-window__winctl {
  display: flex;
  align-items: center;
  gap: 2px;
  cursor: default;
}

.t-chat-window__winbtn {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 30px;
  height: 24px;
  border: none;
  border-radius: 6px;
  background: transparent;
  cursor: pointer;
  color: var(--chat-text-2, #6f6f6f);
  transition: background 0.12s, color 0.12s;
}

.t-chat-window__winbtn:hover {
  background: var(--chat-hover, #e8e8e8);
  color: var(--chat-text, #1f1f1f);
}

.t-chat-window__winbtn--close:hover {
  background: var(--chat-danger, #e64340);
  color: #fff;
}

@media (max-width: 768px) {
  .t-chat-window,
  .t-chat-window--max {
    grid-template-columns: 1fr;
    /* True full-screen on phones (was a 96vw/92vh centered card): reclaims the
       wasted margins, and `dvh` shrinks with the URL bar / keyboard so the
       composer at the bottom is never pushed off-screen. No radius/shadow - it
       reads as a native chat page, not a floating card. */
    width: 100vw;
    height: 100dvh;
    border-radius: 0;
    border: none;
    box-shadow: none;
    /* Positioning context for the push-transition (children go absolute while
       sliding). */
    position: relative;
  }
  /* No `dvh` (Safari before 15.4): the same bound in `vh`. A `vh` line before
     the `dvh` one would not do: CSS minifiers drop it as overridden. */
  @supports not (height: 1dvh) {
    .t-chat-window,
    .t-chat-window--max {
      height: 100vh;
    }
  }

  /* Larger window controls on touch (30×24 → 40×40 hit area, glyph unchanged). */
  .t-chat-window__winbtn {
    width: 40px;
    height: 40px;
  }

  .t-chat-window__left,
  .t-chat-window__right {
    grid-column: 1;
    grid-row: 1;
  }

  /* ── iOS-style push between list ↔ conversation pane ────────────────────── */
  .t-chat-list-enter-active,
  .t-chat-list-leave-active,
  .t-chat-pane-enter-active,
  .t-chat-pane-leave-active {
    position: absolute;
    inset: 0;
    transition: transform 0.3s cubic-bezier(0.32, 0.72, 0, 1);
    will-change: transform;
  }

  /* Pane rides on top (with a soft leading shadow); list sits underneath. */
  .t-chat-pane-enter-active,
  .t-chat-pane-leave-active {
    z-index: 2;
    box-shadow: -8px 0 24px rgb(0 0 0 / 0.12);
  }

  .t-chat-list-enter-active,
  .t-chat-list-leave-active {
    z-index: 1;
  }

  /* Pane enters from / leaves to the right edge. */
  .t-chat-pane-enter-from,
  .t-chat-pane-leave-to {
    transform: translateX(100%);
  }

  /* List parallax-shifts left as the pane covers it (and back on return). */
  .t-chat-list-enter-from,
  .t-chat-list-leave-to {
    transform: translateX(-28%);
  }
}
</style>
