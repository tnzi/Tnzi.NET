<template>
  <template v-if="client">
    <TChatLauncher
      :unread-count="store.unmutedUnread"
      :muted-unread="store.mutedUnread"
      :effect="store.config.newMessageEffect"
      :attention="attentionSeq"
      @open="openChat"
    />
    <!-- Desktop mode hosts chat inside a window instead; mounting this one too
         would run every watcher twice (two "mark read", two notification
         sounds) for one visible surface. -->
    <TChatWindow v-if="!isDesktopLayout" v-model:show="show" />
  </template>
</template>

<script setup lang="ts">
import { computed, ref, watch, onMounted, onUnmounted } from 'vue'
import { createChatImBridge } from '../../services/bridges/chat-im-bridge'
import { useChatRealtime } from '../../headless/useChatRealtime'
import { useRealtimeHub } from '../../headless/useRealtimeHub'
import { useChatSound } from '../../headless/useChatSound'
import { useTitleFlash } from '../../headless/useTitleFlash'
import { translatePageKey } from '../../i18n/translate'
import { useAdminClient } from '../../plugin/client'
import { useAdminChatConfig } from '../../plugin/chat-config'
import { registerDesktopPanel } from '../../headless/desktop-panels'
import { useAdminAppStore } from '../../stores/useAdminAppStore'
import { useAdminAuthStore } from '../../stores/useAdminAuthStore'
import { useAdminDesktopStore } from '../../stores/useAdminDesktopStore'
import { useAdminThemeStore } from '../../stores/useAdminThemeStore'
import { useChatStore } from '../../stores/useChatStore'
import TChatLauncher from './TChatLauncher.vue'
import TChatWindow from './TChatWindow.vue'

// Inert gate: no client = no orchestration, no render
const client = useAdminClient(false)

const store = useChatStore()
const auth = useAdminAuthStore()
const show = ref(false)

/**
 * On the desktop, chat is an ordinary window rather than a floating modal:
 * taskbar button, z-order, focus and minimise all come from the window manager.
 * As a modal it was permanently above every window and absent from the taskbar,
 * which is what made it read as exclusive.
 *
 * Registered here, next to the launcher that opens it, so the panel and its
 * entry point cannot drift apart.
 */
registerDesktopPanel('chat', TChatWindow, {
  // WeChat green. Published values disagree (#07C160 in the current
  // mini-program spec, #1AAD19 in Tencent's 2017 guidelines, older logo greens
  // on the aggregator sites); this is the one picked against the real app.
  // Declared here rather than passed when the window opens: window records are
  // persisted, so a colour written into one would freeze today's brand value
  // into localStorage.
  color: '#06c863',
})

const themeStore = useAdminThemeStore()
const appStore = useAdminAppStore()
const desktopStore = useAdminDesktopStore()

// Mirrors AdminShellRoot's rule: below `md` the desktop metaphor is dropped, so
// chat goes back to being its own floating window.
const isDesktopLayout = computed(
  () => themeStore.layoutMode === 'desktop' && !appStore.isMobile,
)

/**
 * Whether a chat surface is on screen. The floating window reports it through
 * `show`; on the desktop it is the chat window, which this component never
 * opens or closes itself - the window manager does (close, minimise, restore).
 * A minimised window is off screen; one behind another window still counts,
 * as an ordinary window that is open but not focused does on any desktop.
 * Without the desktop half, the thread on screen collected unread counts and
 * attention tones and was never marked read.
 */
const chatOnScreen = computed(() =>
  isDesktopLayout.value
    ? desktopStore.windows.some((w) => w.stack[w.stackIndex]?.panel === 'chat' && !w.minimized)
    : show.value,
)

function openChat(): void {
  if (!isDesktopLayout.value) {
    show.value = true
    return
  }
  desktopStore.openOrFocusRoute({
    // Not a route - `panel` is what tells the window host to render a shell
    // surface, and what keys this window apart from the Chat admin MODULE (two
    // different things that happen to share a word).
    panel: 'chat',
    name: 'chat-panel',
    path: '',
    title: translatePageKey('chat', 'launcher.title'),
    icon: 'nimbus:chat-dots',
    size: { preset: 'medium' },
  })
}
// Bumped on each new message that arrives while the window is closed; drives the
// launcher icon's attention animation. Top-level so the template can bind it.
const attentionSeq = ref(0)

// Only set up orchestration when a client is available
if (client) {
  const bridge = createChatImBridge({ client })
  const sound = useChatSound()
  const titleFlash = useTitleFlash()
  const chatConfig = useAdminChatConfig()
  const t = (k: string) => translatePageKey('chat', k)

  store.init(bridge)

  const realtimeHub = useRealtimeHub()
  const realtime = useChatRealtime({
    client,
    store,
    // Optional hub URL override (e.g. '/api/hubs/chat' under a sub-path).
    // Undefined when unset, so useChatRealtime falls back to '/hubs/chat'.
    hubUrl: () => chatConfig?.hubUrl ?? realtimeHub.path('chat'),
    // Read the freshest token from the HttpClient (it self-refreshes on 401),
    // falling back to the auth store. The store token is only written at login
    // and never re-synced, so reading it alone would go stale after the access
    // token expires (~1h) and SignalR reconnects would 401 → realtime dies.
    getToken: () => client.getAccessToken() ?? auth.token ?? '',
    // A reconnect after the page sat idle past the token lifetime would present
    // an expired token; refreshing through the client's own mutex brings it back.
    refreshToken: () => client.refreshAccessToken(),
    getUserId: () => auth.userInfo?.id,
    onNewMessage: (p) => {
      const conv = store.conversations.find(c => c.id === p.conversationId)
      if (!conv) {
        // Message for a conversation not yet in the list (new direct/group) -
        // refetch so it appears; no sound for the very first surfacing.
        void store.fetchConversations()
        return
      }
      if (store.windowVisible && p.conversationId === store.activeId) {
        // applyIncomingMessage already appended the body incrementally - just
        // clear the unread since the user is looking at this thread. Requires
        // the window to be VISIBLE: activeId survives closing the window, and
        // without this guard a closed window silently marked messages read
        // (no badge, no sound after the first open/close cycle).
        void store.markRead(p.conversationId)
        // Actively viewing this thread → the short, gentle in-conversation tone
        // (still silenced when the conversation is muted). Own sends never echo
        // back (server excludes the sender), so this is always a received message.
        if (!conv.isMuted) sound.playMessage()
      } else if (!conv.isMuted) {
        // Closed window or a different thread → the longer attention tone.
        sound.playNotification()
        // Visual attention cues (in addition to the unread badge):
        //  - launcher icon animation while the window is CLOSED (user is in the app)
        //  - tab-title flash while the browser tab is UNFOCUSED (user is away)
        if (!store.windowVisible) attentionSeq.value++
        const hidden = typeof document !== 'undefined' && document.hidden
        if (store.config.flashTitleOnMessage && hidden) {
          titleFlash.flash(`(${store.unmutedUnread}) ${t('launcher.newMessages')}`)
        }
      }
    },
    onConversationChanged: () => { void store.fetchConversations() },
  })

  // Mirror the window's open state into the store so incoming-message logic
  // can tell "conversation selected" apart from "conversation on screen".
  // Immediate: a desktop chat window restored with the rest of the desktop is
  // on screen from the first render, with no open/close transition to report it.
  watch(chatOnScreen, (open) => {
    store.setWindowVisible(open)
    if (open) {
      titleFlash.stop() // engaging with chat clears the tab-title flash
      if (store.activeId) {
        // Reopening lands on the previously active thread with any new messages
        // already rendered, so clear its unread right away.
        const conv = store.conversations.find(c => c.id === store.activeId)
        if (conv?.unreadCount) void store.markRead(store.activeId)
      }
    }
  }, { immediate: true })

  // Once everything is read (here or elsewhere), stop flashing the tab title.
  watch(() => store.unmutedUnread, (n) => { if (n === 0) titleFlash.stop() })

  // Keep the sound engine in sync with the deployment config. The initial
  // configure runs in onMounted after the first loadConfig; this watch also
  // covers a LIVE config change pushed over `/hubs/settings` (the shell calls
  // store.loadConfig() again, updating store.config) so the notification/message
  // sound presets and the master mute switch take effect without a page reload.
  watch(
    () => [store.config.enableMessageSound, store.config.notificationSound, store.config.messageSound],
    () => sound.configure({
      enabled: store.config.enableMessageSound,
      notification: store.config.notificationSound,
      message: store.config.messageSound,
    }),
  )

  onMounted(async () => {
    // Deployment feature config first: it decides whether presence is loaded at
    // all and seeds the notification-sound default (users can still mute
    // per-conversation on top of it).
    await store.loadConfig()
    // Deny-by-default guard: if the backend didn't confirm this user may use chat
    // (`chat.use`), make NO further chat calls. AdminShellRoot already gates
    // mounting on `config.enabled`, but re-checking here means TChatHost never
    // hits the 403-guarded /conversations + /presence endpoints for a disabled
    // user even if it is ever mounted in an unconfirmed state (login-transition
    // race). Without this, a denied user 403'd on every mount + crashed.
    if (!store.config.enabled) return
    sound.configure({
      enabled: store.config.enableMessageSound,
      notification: store.config.notificationSound,
      message: store.config.messageSound,
    })
    await store.fetchConversations().catch(() => undefined)
    if (store.config.enablePresence) {
      await store.loadMyStatus().catch(() => undefined)
      const peerIds = store.conversations.map(c => c.peerUserId).filter(Boolean) as string[]
      await store.loadPresence(peerIds).catch(() => undefined)
    }
    // Same realtime gate as the settings hub: /hubs/chat is mapped by Tnzi.Chat
    // only when Tnzi.SignalR is loaded, so a Chat-without-SignalR host must not
    // connect. Everything above (conversations, presence, config) is plain REST
    // and keeps working - chat degrades to non-live rather than disappearing.
    if (realtimeHub.canConnect('chat')) {
      await realtime.start().catch(() => undefined)
    }
  })

  onUnmounted(() => {
    store.setWindowVisible(false)
    titleFlash.stop()
    void realtime.stop()
  })
}
</script>
