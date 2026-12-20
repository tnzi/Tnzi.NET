export { useChat, handoffLine } from './useChat';
// Exported under its own name. The alias `ChatMessageData` that used to live here
// was justified by a collision with the `TChatMessage` component re-exported from
// ./components/chat/index.ts - but the component carries the `T` prefix, so the two
// names never actually collided. The alias only forced every consumer to rename it
// back on import.
export type {
  ChatMessage,
  ChatCompaction,
  ChatHandoff,
  ChatNotice,
  ChatInterruption,
  ChatBackgroundTask,
  UseChatReturn,
  UseChatOptions,
  ToolCallInfo,
  TokenUsage,
  MessageAttachment,
  MessageRole,
  MessageDelivery,
} from './useChat';
export { useStreamMarkdown } from './useStreamMarkdown';
export type { StreamMarkdownLabels, UseStreamMarkdownOptions, UseStreamMarkdownReturn } from './useStreamMarkdown';
export { markdownSourceLines, sourceLinesOf, parseSourceLines, SOURCE_LINES_ATTR, SOURCE_LINES_ENV_KEY } from './markdownSourceLines';
export type { SourceLineRange, MarkdownSourceLinesOptions } from './markdownSourceLines';
export { useAutoScroll, followTop } from './useAutoScroll';
export type { ChatScrollMode, UseAutoScrollOptions, UseAutoScrollReturn, FollowTurnOptions, FollowMetrics } from './useAutoScroll';
export { loadUntilMessage, revealTop, REVEAL_MAX_PAGES } from './message-reveal';
export type { LoadUntilMessageOptions } from './message-reveal';
export { useTurnAnchor, reserveForAnchor } from './useTurnAnchor';
export type { UseTurnAnchorOptions, UseTurnAnchorReturn, TurnAnchorMetrics } from './useTurnAnchor';
export { useReasoningActivity } from './useReasoningActivity';
export type { ReasoningActivitySource, UseReasoningActivityReturn } from './useReasoningActivity';
export { useLatestInView, hiddenDistance } from './useLatestInView';
export type { UseLatestInViewOptions, UseLatestInViewReturn } from './useLatestInView';
export { usePinnedViewport, VIEWPORT_HEIGHT_VAR, VIEWPORT_TOP_VAR } from './usePinnedViewport';
export { useVisualViewportInsets, visualViewportInsets, VIEWPORT_INSET_TOP_VAR, VIEWPORT_INSET_BOTTOM_VAR } from './useVisualViewportInsets';
export type { ViewportInsets, UseVisualViewportInsetsOptions } from './useVisualViewportInsets';
export { groupMessages } from './use-message-group';
export type { MessageGroupType, MessageGroup } from './use-message-group';
export { useMessageBranch } from './useMessageBranch';
export { useTokenCounter } from './useTokenCounter';
export type { ModelPricing, UseTokenCounterOptions, UseTokenCounterReturn } from './useTokenCounter';
export { useAgentExecution } from './useAgentExecution';
export type { AgentToolCall, HandoffEntry, AgentExecutionEvent, UseAgentExecutionReturn } from './useAgentExecution';
export { useWorkflowVisualization } from './useWorkflowVisualization';
export type { WorkflowNodeDef, WorkflowEdgeDef, WorkflowDefinition, UseWorkflowVisualizationReturn } from './useWorkflowVisualization';
export { useLocalSearch } from './useLocalSearch';
export type { UseLocalSearchReturn } from './useLocalSearch';
export { useSkillBrowser } from './useSkillBrowser';
export type { BrowsableSkill, SkillBrowserApi, SkillCategory, UseSkillBrowserReturn } from './useSkillBrowser';
export { useRagChat } from './useRagChat';
export type { RagCitation, UseRagChatReturn } from './useRagChat';
export { useEmbedMode } from './useEmbedMode';
export type { EmbedMode, UseEmbedModeReturn } from './useEmbedMode';
export { useSidebarState } from './useSidebarState';
export type { SidebarMode, UseSidebarStateOptions, UseSidebarStateReturn } from './useSidebarState';
export {
  useSidebarAutoFit,
  conversationRoom,
  decideSidebarFit,
  SIDEBAR_AUTO_FIT_MIN_WIDTH,
  SIDEBAR_AUTO_FIT_MARGIN,
  ASIDE_MAX_SHARE,
} from './useSidebarAutoFit';
export type {
  ConversationRoomInput,
  SidebarFitAction,
  SidebarFitState,
  UseSidebarAutoFitOptions,
  UseSidebarAutoFitReturn,
} from './useSidebarAutoFit';
export { useCommandPalette, defaultCommandMatcher, defaultScopeMatcher, matchCommand, scoreCommand, commandHighlights, COMMAND_CREATE_ID, COMMAND_PINNED_MAX } from './useCommandPalette';
export type { CommandAction, CommandSource, CommandMatcher, CommandScope, CommandScopeChoice, CommandScopeMatcher, CommandSearchContext, CommandSection, CommandSectionItem, CommandMatch, CommandPinnedGroup, CommandCreateAction, CommandCreateFromQuery, UseCommandPaletteOptions, UseCommandPaletteReturn } from './useCommandPalette';
export { MatchTier, MATCH_TIER_COUNT, TYPO_MIN_LENGTH, matchTerm, matchRanges, highlightSegments, splitTerms, wordSpans, withinOneEdit, recencyBucket } from './text-match';
export type { TextMatch, TextRange, TextSegment, MatchTermOptions } from './text-match';
export { searchSettings, createSettingsCommandSource, SETTINGS_SEARCH_LIMIT } from './settings-search';
export type { SettingsIndexEntry, SettingsSearchResult, SettingsSearchField, SettingsSearchKind, SettingsSearchOptions, SettingsRevealTarget, SettingsCommandSourceOptions } from './settings-search';
export { revealSetting, findSettingAnchor, markRevealed, useSettingsReveal, useSettingsRevealOpen, SETTINGS_REVEAL_KEY, SETTINGS_REVEAL_EVENT, SETTINGS_ANCHOR_ATTR, SETTINGS_REVEALED_ATTR } from './settings-reveal';
export type { RevealSettingOptions, RevealOutcome, RevealHandle, SettingsRevealContext } from './settings-reveal';
export { matchesHotkey, parseHotkey, isMacPlatform } from './hotkey';
export type { Hotkey } from './hotkey';
export { useSettingsDialog } from './useSettingsDialog';
export type { SettingsSection, SettingsSectionGroup, UseSettingsDialogOptions, UseSettingsDialogReturn } from './useSettingsDialog';
export { useViewportBelow } from './useViewportBelow';
export { BREAKPOINTS, CONTENT_NARROW_KEY, provideContentNarrow, useContentNarrow } from './content-narrow';
export type { BreakpointName } from './content-narrow';
export { createBackLayer, useBackLayer, installBackLayers, whenBackLayersSettled, BACK_LAYER_STATE_KEY } from './back-layers';
export type { BackLayer, BackLayerHandler, UseBackLayerOptions } from './back-layers';
export { enableTouchPress } from './touch-press';
export { preventPageZoom, withViewportValues } from './preventPageZoom';
export {
  createTitleReveal,
  vTitleReveal,
  TITLE_REVEAL_DELAY_MS,
  TITLE_REVEAL_SPEED_PX_PER_MS,
  TITLE_REVEAL_MIN_RANGE_PX,
  TITLE_REVEAL_HOST_ATTR,
} from './title-reveal';
export type { TitleRevealOptions, TitleRevealController } from './title-reveal';
export {
  createIconMotion,
  vIconMotion,
  isIconMotion,
  ICON_MOTIONS,
  ICON_MOTION_MAX_MS,
  ICON_MOTION_HOST_ATTR,
} from './icon-motion';
export type { IconMotion, IconMotionOptions, IconMotionController } from './icon-motion';
export {
  createTooltip,
  vTooltip,
  normalizeTooltip,
  TOOLTIP_DELAY_MS,
  TOOLTIP_SKIP_DELAY_MS,
  TOOLTIP_CLASS,
  TOOLTIP_SIDE_ATTRIBUTE,
  TOOLTIP_LONG_PRESS_MS,
  TOOLTIP_TOUCH_SHOW_MS,
  tooltipSide,
  isTruncated,
} from './tooltip';
export type { TooltipOptions, TooltipValue, TooltipController } from './tooltip';
export { createFlyoutController, FLYOUT_OPEN_DELAY_MS, FLYOUT_CLOSE_DELAY_MS } from './flyout';
export type { FlyoutState, FlyoutOptions, FlyoutController } from './flyout';
export { markAiApp, AI_APP_ATTRIBUTE } from './app-root';
export { placeBeside } from './place-beside';
export { eventPath, closestOnPath, startedWithin, trackEventPaths } from './event-path';
export { useElementSize } from './useElementSize';
export type { ElementSize, UseElementSizeOptions } from './useElementSize';
export { useDeferredBusy, BUSY_SPINNER_DELAY_MS, BUSY_SPINNER_MIN_DURATION_MS } from './useDeferredBusy';
export type { DeferredBusy, DeferredBusyOptions } from './useDeferredBusy';
export type { FloatingSide, FloatingAlign, FloatingRect, FloatingPosition, PlaceBesideOptions } from './place-beside';
export { useCodeHighlight, detectLangFromFilename } from './useCodeHighlight';
export type { CodeLang, CodeTheme, UseCodeHighlightOptions, UseCodeHighlightReturn } from './useCodeHighlight';
export { useVoiceInput } from './useVoiceInput';
export type {
  RecordingAutoStopReason,
  TranscribeAudio,
  TranscribeContext,
  UseVoiceInputOptions,
  UseVoiceInputReturn,
  VoiceFinishOutcome,
  VoiceInputEngine,
  VoiceInputErrorCode,
} from './useVoiceInput';
export {
  DEFAULT_DICTATION_SHORTCUT,
  DICTATION_HOLD_THRESHOLD_MS,
  ariaKeyShortcut,
  useDictationShortcut,
} from './useDictationShortcut';
export type {
  DictationMode,
  UseDictationShortcutOptions,
  UseDictationShortcutReturn,
} from './useDictationShortcut';
export { DEFAULT_MAX_RECORDING_MS } from './voice-recording';
export { createSilenceDetector, rmsLevelDb } from './voice-silence';
export type { SilenceDetector, SilenceDetectorOptions } from './voice-silence';
export {
  FILE_DRAG_IDLE_MS,
  isFileDrag,
  registerFileDropZone,
  useFileDropZone,
} from './file-drop-owner';
export type { FileDropZoneOptions, UseFileDropZoneReturn } from './file-drop-owner';
export { useComposerAttachments, isAcceptedFile, clipboardFiles } from './useComposerAttachments';
export type {
  UseComposerAttachmentsOptions,
  UseComposerAttachmentsReturn,
  RejectedAttachment,
  AttachmentRejectionReason,
  AddAttachmentsResult,
} from './useComposerAttachments';
export { useAutoGrowTextarea } from './useAutoGrowTextarea';
export { useBodyScrollLock } from './useBodyScrollLock';
export { useGlobalAiTheme, AI_THEME_SCOPE } from './useGlobalAiTheme';
export type { UseGlobalAiThemeOptions, UseGlobalAiThemeReturn } from './useGlobalAiTheme';
export { useAuthPage } from './useAuthPage';
export type { UseAuthPageOptions, UseAuthPageReturn, AuthStep } from './useAuthPage';
export {
  collectTasks,
  countTasks,
  findToolCall,
  findToolCallOwner,
  formatTaskDuration,
  isBackgroundCommand,
  isListedTask,
  isSubAgentCall,
  mergeTaskCalls,
  mergeTaskDetail,
  mergeToolCall,
  replyToolCalls,
  subAgentSteps,
  taskActivity,
  taskCommand,
  taskElapsedMs,
  taskExitCode,
  taskKind,
  taskStatus,
  taskTimeline,
  taskTitle,
  taskToolCount,
  upsertToolCalls,
} from './cli-tasks';
export type { SubAgentStepView, TaskEntry, TaskStatus, TaskTimelineStep } from './cli-tasks';
export {
  countTaskChip,
  EXTERNAL_ATTENTION_TTL_MS,
  externalChangedMs,
  externalProgressMs,
  externalTaskDetail,
  externalTaskTone,
  formatTaskChip,
  isExternalDismissible,
  isExternalOpen,
  needsAttention,
  nextExternalExpiry,
  sortExternalTasks,
  useVisibleExternalTasks,
  visibleExternalTasks,
} from './external-tasks';
export type {
  ExternalTask,
  ExternalTaskKind,
  ExternalTaskOutcome,
  ExternalTaskOutcomeKind,
  ExternalTaskProgress,
  ExternalTaskStatus,
  ExternalTaskTone,
  TaskChipCounts,
  TaskChipWords,
} from './external-tasks';
export { useNow } from './useNow';
export { usePresence, PRESENCE_IDLE_MS } from './usePresence';
export type { UsePresenceOptions, UsePresenceReturn } from './usePresence';
export { useChatThreads } from './useChatThreads';
export { useThreadAttention, ATTENTION_RUNNING_POLL_MS, ATTENTION_IDLE_POLL_MS } from './useThreadAttention';
export type { ThreadAttention, ThreadAttentionApi, UseThreadAttentionOptions } from './useThreadAttention';
export type { UseChatThreadsOptions, UseChatThreadsReturn, ChatTurnOptions } from './useChatThreads';
export { useThreadReader, THREAD_FOLLOW_POLL_MS } from './useThreadReader';
export type { UseThreadReaderOptions, UseThreadReaderReturn } from './useThreadReader';
export { toChatThreadsError } from './chat-errors';
export type { ChatThreadsError, ChatThreadsOperation } from './chat-errors';
export { stashWelcomeMessage, takeWelcomeMessage } from './welcome-message';
export { useAttachmentUrl } from './useAttachmentUrl';
export type { UseAttachmentUrlReturn } from './useAttachmentUrl';
export { filesToContentParts, AttachmentRefusedError } from './attachment-parts';
export type {
  FilesToContentPartsOptions,
  ContentPartsResult,
  ChatContentPart,
  UploadedAttachment,
  AttachmentRefusalReason,
  AttachmentRefusedErrorOptions,
} from './attachment-parts';
export { useAiPersonalization } from './useAiPersonalization';
export type {
  UseAiPersonalizationOptions,
  UseAiPersonalizationReturn,
  AiPersonalizationDraft,
} from './useAiPersonalization';
export {
  useAccountSettings,
  validateAvatarFile,
  cropAvatarSquare,
  AVATAR_OUTPUT_SIZE,
} from './useAccountSettings';
export type {
  UseAccountSettingsOptions,
  UseAccountSettingsReturn,
  AccountDraft,
  AvatarFailure,
  AccountDeletionFailure,
} from './useAccountSettings';
export { useAiUsage, usageBarPercent } from './useAiUsage';
export type { UseAiUsageOptions, UseAiUsageReturn, UsageLimitWarning } from './useAiUsage';
export {
  USAGE_LIMIT_REACHED_ERROR_CODE,
  CLI_USAGE_LIMIT_ERROR_CODE,
  RELATIVE_RESET_HORIZON_MS,
  readUsageLimitDenial,
  formatCountdown,
  formatResetDay,
  describeReset,
  formatResetLabel,
  formatResetSentence,
  formatLimitReached,
  formatWindowDuration,
  wholePercent,
  isResetAhead,
} from './usage-limits';
export type { UsageLimitNotice } from './usage-limits';
export {
  USAGE_WARNING_SHARE,
  USAGE_DANGER_SHARE,
  USAGE_STATUS_PRESSURE,
  usageTone,
  rankUsageSource,
  rankUsageSources,
} from './usage-indicator';
export type { UsageSource, UsageSourceStatus, UsageTone, RankedUsageSource } from './usage-indicator';
export {
  resolveMeterNotice,
  platformMeterApplies,
  useUsageNoticeDismissals,
  OWN_KEY_WARNING_SHARE,
  USAGE_NOTICE_DISMISSALS_STORAGE_KEY,
} from './usage-meter';
export type {
  ChatUsageMeter,
  PlatformUsageMeter,
  SubscriptionUsageMeter,
  OwnKeyUsageMeter,
  MeterNotice,
  UsageNoticeDismissals,
} from './usage-meter';
export { useChatModels } from './useChatModels';
export type { UseChatModelsOptions, UseChatModelsReturn } from './useChatModels';
export {
  DEFAULT_RECENTS_PREFERENCES,
  RECENTS_ACTIVITY_WINDOWS,
  RECENTS_GROUP_BYS,
  RECENTS_SORTS,
  RECENTS_STATUSES,
  RECENTS_STORAGE_KEY,
  RECENTS_VIEW_ID,
  changesRecentsQuery,
  compareThreads,
  formatRecentActivity,
  formatRecentsMonth,
  groupThreadsByDate,
  isRecentsFiltered,
  matchesRecentsStatus,
  normalizeRecentsPreferences,
  readRecentsPreferences,
  recentsDateKey,
  recentsQuery,
  sortThreads,
  threadOrderTime,
  threadTier,
  writeRecentsPreferences,
} from './recents';
export type {
  RecentThreadsController,
  RecentThreadsPage,
  RecentsActivityWindow,
  RecentsDateGroup,
  RecentsGroupBy,
  RecentsPreferences,
  RecentsSort,
  RecentsStatus,
  ThreadTier,
} from './recents';
export { useAsidePanel, useChatAside, provideChatAside, CHAT_ASIDE_KEY } from './useAsidePanel';
export type { UseAsidePanelOptions, UseAsidePanelReturn, ChatAsideControl } from './useAsidePanel';
export { useChatViewFill, provideChatViewFill, CHAT_VIEW_FILL_KEY } from './useChatViewFill';
export type { ChatViewFillControl } from './useChatViewFill';
export {
  codeDigits,
  secondsLeft,
  formatApprovalCountdown,
  allowsKind,
  permissionChoices,
} from './approval-card';
export type {
  ApprovalTone,
  ApprovalChoice,
  ApprovalField,
  ApprovalCode,
  ApprovalCardModel,
  ApprovalFeedback,
  ApprovalCardSource,
  PermissionChoiceLabels,
} from './approval-card';
export {
  ANSWER_MAX_LENGTH,
  EMPTY_PICK,
  pickOption,
  pickOwn,
  answersOf,
  isAnswered,
  questionAnswers,
  planChoices,
  questionOptionIds,
} from './interaction-card';
export type { QuestionCardModel, PlanCardModel, QuestionPick, PlanChoiceLabels } from './interaction-card';
export { createApprovalQueue, APPROVAL_POLL_MS, toApprovalOutcome, answerThroughSource } from './approval-queue';
export type {
  PendingInteraction,
  ApprovalAnswer,
  ApprovalAnswerOutcome,
  ApprovalAnswerStatus,
  ApprovalResolution,
  ApprovalSourceAnswer,
  ApprovalSource,
  QueuedInteraction,
  ApprovalQueueOptions,
  ApprovalRefreshOptions,
  ApprovalQueue,
} from './approval-queue';
export {
  RUN_REQUEST_SOURCE,
  RUN_REQUEST_CLOSED_CODES,
  ApprovalAnswerError,
  runRequestKind,
  runRequestKey,
  runRequestItem,
  runRequestFromEvent,
  createRunRequestSource,
  runRequestResolution,
  permissionDetail,
  permissionCardModel,
  questionCardModel,
  planCardModel,
  defaultResolvedOn,
} from './run-requests';
export type { RunRequestKind, RunRequestItem, RunRequestApi, RunRequestCardLabels, RunRequestSourceOptions } from './run-requests';
export { planApprovalFromEvent, planApprovalFromAnswer, createPlanApprovalNotifier, PLAN_APPROVAL_MEMORY } from './plan-approval';
export type { PlanApproval, PlanApprovalNotifier } from './plan-approval';
export { approvalRowChoices, approvalRowDetail, approvalRowState, APPROVAL_ROW_PEER_MAX } from './approval-row';
export type { ApprovalRowChoices, ApprovalRowLabels, ApprovalRowTone } from './approval-row';
export { formatWaitLeft, isWaitOver, waitingCountdownText, waitingState } from './waiting-card';
export type { WaitingStatus, WaitingSubject, WaitingCardModel, WaitingCardLabels, WaitingTone } from './waiting-card';
export { receiptOf, isResolvedInteraction, resolvedOnText } from './resolution-receipt';
export type { ReceiptLabels, ReceiptTone, ResolutionReceiptModel } from './resolution-receipt';
export { QUESTION_ADVANCE_MS, QUESTION_ARM_MS, questionKeyAction, questionCardMemory, cycle as cycleQuestionStop, isEditableTarget } from './question-keys';
export type { QuestionKeyAction, QuestionKeyTarget, QuestionKeyContext, QuestionCardState } from './question-keys';
export { CHAT_THREADS_KEY, provideChatThreads, pickChatApprovals, pickChatMessageQueue, pickChatStopTask, pickChatDelivery, pickChatThreadActions } from './chat-approvals-key';
export type { ChatThreadsBinding, ChatThreadsRegistry, PickedApprovals, ChatDeliveryActions, ChatThreadActions } from './chat-approvals-key';
export {
  createMessageQueue,
  QUEUE_POLL_MS,
  QUEUE_HELD_POLL_MS,
  QUEUE_AFTER_TURN_MS,
  wentOut,
  waitsToGo,
  queuedLine,
  queuedText,
  isChangeable,
  deliveryOf,
  nextAfterTurn,
} from './message-queue';
export {
  newClientMessageId,
  DUPLICATE_CLIENT_MESSAGE_ERROR_CODE,
  CLIENT_MESSAGE_NOT_FOUND_ERROR_CODE,
} from './client-message-id';
export type {
  MessageQueue,
  MessageQueueApi,
  MessageQueueOperation,
  MessageQueueOptions,
  QueuedLine,
} from './message-queue';
export { vScrollHint, hasMoreBelow } from './scroll-hint';
export {
  useSlashMenu,
  slashQuery,
  filterSlashItems,
  textWithCommand,
  groupSlashItems,
  leadingCommand,
  textWithoutCommand,
  SLASH_ITEM_KINDS,
} from './slash-menu';
export type {
  SlashMenuItem,
  SlashMenuKey,
  SlashItemKind,
  SlashMenuGroup,
  SlashMenuSourceGroup,
  UseSlashMenuOptions,
  UseSlashMenuReturn,
} from './slash-menu';
export {
  REPLY_EXCERPT_MAX,
  REPLY_QUOTE_HEADERS,
  replyExcerpt,
  withReplyQuote,
  parseReplyQuote,
  isSlashCommandText,
} from './reply-quote';
export type { ReplyQuote, ParsedReplyQuote } from './reply-quote';
export { useNewRowsMarker, firstMissedRowId, isPageAway } from './new-rows-marker';
export type { NewRowsMarkerRow, UseNewRowsMarkerOptions, UseNewRowsMarkerReturn } from './new-rows-marker';
export {
  CONTEXT_WARN_SHARE,
  CONTEXT_FULL_SHARE,
  compactTokens,
  contextShare,
  contextLevel,
  sharePercent,
  contextUsageOf,
} from './context-usage';
export type { ContextLevel, ContextUsage } from './context-usage';
export {
  CONTROL_SIZES, DEFAULT_CONTROL_SIZE, DEFAULT_COARSE_CONTROL_SIZE, isControlSize, useControlSize, useControlScope,
  useConfigScopeAttrs, usePointerCoarse, controlVars, createAiConfig, effectiveScopeSize, CONTROL_SCOPE_KEY,
} from './control-config';
export type { ControlSize, ControlScope, ConfigScopeAttrs, AiConfigOptions } from './control-config';
export { createReadAloud, provideReadAloud, useReadAloud, createBrowserTts, readableText, READ_ALOUD_KEY } from './read-aloud';
export type { TtsAdapter, TtsSpeakOptions, ReadAloudController, BrowserTtsOptions } from './read-aloud';
export { formatRelativeTime, formatFullDateTime, formatActivityTime, ACTIVITY_RELATIVE_LIMIT_MS, useRelativeClock } from './relative-time';
export { lastActiveAt, threadActivityTooltip } from './thread-activity';
export { readSectionCollapsed, writeSectionCollapsed } from './section-fold';
export type { ActivityTimes } from './thread-activity';
export { CONTENT_PAGE_WIDTHS, CONTENT_PAGE_KEY, CONTENT_PAGE_SHELL_KEY, provideContentPageVariant, useContentPageVariant, provideContentPageShell, useContentPageShell, contentPageMaxWidth } from './content-page';
export type { ContentPageVariant, ContentPageWidth, ContentPageShell } from './content-page';
export { useInfiniteList } from './useInfiniteList';
export type { InfiniteList, InfiniteListPage, InfiniteListStatus } from './useInfiniteList';
export { useListDetail } from './useListDetail';
export type { ListDetail, ListDetailRouter, UseListDetailOptions } from './useListDetail';
export { useQueryDialog } from './useQueryDialog';
export type { QueryDialog, UseQueryDialogOptions } from './useQueryDialog';
export { SECTION_PAGE_KEY, groupSections, hasSectionBadge, provideSectionPage, useSectionPage, useSectionAddress } from './section-page';
export type { SectionPageSection, SectionPageGroup, SectionPageContext, SectionAddressRouter, UseSectionAddressOptions } from './section-page';
export { summarizeNavBadges, formatNavCount, readCollapsedGroups, writeCollapsedGroups } from './nav-group-summary';
export type { NavGroupSummary, NavBadgeLike, NavSummaryTone } from './nav-group-summary';
export { applyNavMove, canApplyNavMove, navMoveChoices, isNavItemMovable, isNavItemDraggable, dropIndexAt, navDragTarget, navDragShifts, navDragPitch, applyNavGroupMove, canApplyNavGroupMove, navGroupMoveChoices, navGroupDragIndex, navGroupDragShifts } from './nav-reorder';
export type { NavMove, NavMoveChoices, ReorderableGroup, ReorderableItem, NavDragBlock, NavDragLayout, NavDragTarget, NavDragShifts, NavGroupMove, NavGroupDragBlock } from './nav-reorder';
export { arrangeNavLayout, readNavLayout, deleteNavLayoutGroup, putNavLayoutGroup, unfoldNavLayout } from './nav-layout';
export { navAutoFoldCount, navAutoFoldGain } from './nav-auto-fold';
export type { NavAutoFoldInput } from './nav-auto-fold';
export type { ChatNavLayout, ChatNavGroup, ArrangedNav, NavLayoutGroupIds } from './nav-layout';
export { useScrollMemory } from './useScrollMemory';
export type { UseScrollMemoryOptions, UseScrollMemoryReturn } from './useScrollMemory';

/* Pictures behind the signed-in session, for `TImage`: one load per address, a few at a time, URLs counted. */
export { createImageCache, IMAGE_CACHE_CONCURRENCY, IMAGE_CACHE_KEEP_UNUSED } from './image-cache';
export type { ImageCache, ImageCacheOptions, ImageHandle, ImageLoader } from './image-cache';
export { provideImageCache, IMAGE_CACHE_KEY } from './image-cache-context';

/* What a turn changed in files, from its tool calls (no repository read). */
export {
  FILE_DIFF_MAX_CHARS,
  FILE_DIFF_MAX_LINES,
  callCompleted,
  diffLines,
  fileEditsInTurn,
  parseApplyPatch,
  toolCallFileEdits,
  turnFileChanges,
} from './turn-changes';
export type {
  DiffHunk,
  DiffLine,
  DiffLineKind,
  FileEdit,
  FileEditKind,
  PatchFile,
  TurnChanges,
  TurnFileChange,
} from './turn-changes';

/* The agent's task list: TodoWrite, ACP plans and Codex's update_plan as one. */
export {
  TASK_LIST_TOOLS,
  dockedTaskList,
  isTaskListCall,
  isNewTaskList,
  isTaskListReplacement,
  previousTaskList,
  provideTaskListHistory,
  readTaskList,
  taskListCardItems,
  taskListPresentation,
  taskItemLabel,
  taskListChanges,
  taskListHistory,
  taskProgress,
  useTaskListHistory,
} from './task-list';
export type { TaskItem, TaskItemStatus, TaskListChange, TaskListChangeKind, TaskListPresentation, TaskListSnapshot } from './task-list';
export {
  useThreadFind,
  findRanges,
  messageFindText,
  countOccurrences as countFindOccurrences,
  THREAD_FIND_HIGHLIGHT,
  THREAD_FIND_CURRENT_HIGHLIGHT,
} from './useThreadFind';
export type {
  ThreadFindHit,
  ThreadFindSearch,
  ThreadFindServerResult,
  UseThreadFindOptions,
  UseThreadFindReturn,
} from './useThreadFind';
