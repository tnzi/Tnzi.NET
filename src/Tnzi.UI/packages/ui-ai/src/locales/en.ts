import { controlsEn } from './controls-en';

export const en = {
  chat: {
    placeholder: 'Type a message...',
    send: 'Send',
    stop: 'Stop generating',
    scrollToLatest: 'Scroll to the latest message',
    asideLabel: 'Side panel',
    asideShow: 'Show side panel',
    asideHide: 'Hide side panel',
    /** The side panel toggle while the panel is closed and something in it waits for the user (`asideAttention`). */
    asideShowAttention: 'Show side panel: something needs your attention',
    asideBack: 'Back to the conversation',
    asideResize: 'Resize side panel',
    retry: 'Retry',
    copy: 'Copy',
    copied: 'Copied',
    newChat: 'New chat',
    deleteChat: 'Delete chat',
    clearHistory: 'Clear history',
    emptyState: 'Start a conversation',
    errorGeneric: 'Something went wrong. Please try again.',
    errorNetwork: 'Network error. Please check your connection.',
    errorRateLimit: 'Rate limit exceeded. Please wait a moment.',
    generationStopped: 'Generation stopped',
    /** A turn that only compacted the conversation's context (`/compact`). */
    /** A turn that moved to another CLI, when the server gave no line of its own. {from}, {to} = the CLIs' names. */
    handoffFallback: 'Switched from {from} to {to}',
    conversationCompacted: 'Conversation compacted',
    /** An answer cut off from outside: by a service restart, by the agent's process exiting, or neither said. */
    interruptedByRestart: 'The service restarted; the answer was cut off',
    interruptedByProcessExit: 'The agent process exited; the answer was cut off',
    interrupted: 'The answer was cut off',
    /** Continue an interrupted answer. */
    continueAnswer: 'Continue',
    /** The turn that continued an interrupted answer, in place of a user message. */
    continuationNotice: 'Continued the interrupted answer; your message was not sent again',
    continuationInfo: 'The agent first checks whether the last step already finished, does not redo finished steps, then carries on.',
    /** An answer is done and the agent waits for its background tasks before it goes on (the tasks follow). */
    waitingForBackgroundTasks: 'Still running in the background',
    /** Between two answers with no user message between them: the agent went on by itself once a background task finished. */
    continuedAfterBackgroundTask: 'Continued after a background task',
    regenerate: 'Regenerate',
    like: 'Like',
    dislike: 'Dislike',
    /** The speaker button under an answer, when the app gave the conversation a voice. */
    readAloud: 'Read aloud',
    stopReading: 'Stop reading',
    /** Arrows between the versions of a message (an edited question, a regenerated answer). */
    previousVersion: 'Previous version',
    nextVersion: 'Next version',
    deleteConversation: 'Delete conversation',
    streaming: 'Streaming',
    generating: 'Generating...',
    copyCode: 'Copy code',
    /** Default name on assistant turns that carry none of their own. */
    agentName: 'Assistant',
    /** Heading above the conversation history in the sidebar. */
    threadsLabel: 'All tasks',
    /** Inline confirmation on a thread row's delete action. */
    deleteConfirm: 'Delete?',
    /** A reply the agent could not give: the account it runs on reached its usage limit. */
    usageLimit: "This assistant's subscription has reached its usage limit.",
    /** {time} = when the limit resets, in the user's locale. */
    usageLimitResets: 'It should be available again at about {time}.',
    editMessage: 'Edit message',
    saveEdit: 'Send',
    cancelEdit: 'Cancel',
    /** On a user message: go back to before it, without sending; it returns to the composer. */
    rewindHere: 'Rewind to here',
    rewindTitle: 'Rewind to this message?',
    rewindConfirm: 'This message and everything after it leave the conversation. The message goes back into the composer.',
    rewindAction: 'Rewind',
    /** Why rewinding is unavailable right now. */
    rewindUnavailable: 'Not while a reply is running or messages are queued',
    /** On an answer: start a new conversation from it. */
    forkHere: 'Fork from here',
    /** On a message: quote it in the next message. */
    reply: 'Reply',
    /** The line that starts a reply, in the message the agent receives. {author} = whose message is quoted. Must stay in REPLY_QUOTE_HEADERS. */
    replyQuoteHeader: "Replying to {author}'s earlier message:",
    /** The quote bar above the composer. {author} = whose message is quoted. */
    replyingTo: 'Replying to {author}',
    cancelReply: 'Cancel reply',
    /** The line above the first row that came while the page was away. */
    newRows: 'New',
    /** The marker of a conversation forked from another. */
    forkedConversation: 'Forked conversation',
    /** The line at the top of a forked conversation. {title} = the source conversation's title. */
    forkedFrom: 'Forked from {title}',
    /** The same line when the source conversation is gone. */
    forkedFromDeleted: 'Forked from a deleted conversation',
    /** Under a user message whose attachments are still being read or uploaded. */
    deliveryUploading: 'Waiting for upload…',
    /** Under a user message the server has not acknowledged yet. */
    deliverySending: 'Sending…',
    /** Under a user message whose arrival the server could not be asked about. */
    deliveryUnconfirmed: "Couldn't confirm delivery",
    /** Behind the info button beside "Couldn't confirm delivery". */
    deliveryUnconfirmedInfo: 'The connection dropped before the server confirmed this message. Check asks whether it arrived; nothing is sent twice.',
    /** Asks the server again whether the message arrived. */
    deliveryCheck: 'Check',
    /** {reason} = why it was not sent. */
    deliveryRejected: 'Not sent: {reason}',
    deliveryRejectedNoReason: 'Not sent',
    /** The reason when the server proved not to have the message. */
    deliveryLost: 'it did not reach the server',
    deliveryResend: 'Resend',
    searchThreads: 'Search conversations',
    noThreadsFound: 'No conversations found',
    loadMoreThreads: 'Show more',
    loadingOlder: 'Loading earlier messages...',
    toolInput: 'Input',
    toolResult: 'Result',
    showToolDetails: 'Show details',
    hideToolDetails: 'Hide details',
    /** {name} = file name. */
    openFile: 'Open {name}',
    attachmentUnavailable: 'Not available',
    /** An image attachment's name when it has none of its own. */
    image: 'Image',
    /** Read out while a conversation picked in the sidebar loads. */
    openingThread: 'Opening conversation...',
  },
  /* The sidebar's recent conversations and the full Recents page. */
  recents: {
    /** BCP-47 tag for dates in this dictionary's language. */
    dateLocale: 'en-US',
    viewAll: 'View all',
    search: 'Search',
    filterAndGroup: 'Filter and group',
    /** Added to the filter button's name and tooltip while a filter applies (the list is narrowed or rearranged). */
    filterApplied: 'Filters applied',
    /** The "..." menu of a conversation. */
    moreActions: 'More actions',
    status: 'Status',
    statusActive: 'Active',
    statusArchived: 'Archived',
    statusAll: 'All',
    /** The time window filter: when the user last wrote in a conversation (or created it). */
    lastActivity: 'Last message',
    window1d: '1d',
    window3d: '3d',
    window7d: '7d',
    window30d: '30d',
    windowAll: 'All',
    groupBy: 'Group by',
    groupDate: 'Date',
    groupNone: 'None',
    sortBy: 'Sort by',
    sortName: 'Name',
    sortCreated: 'Date created',
    /** Sort by when the user last wrote in a conversation (the default). */
    sortLastMessage: 'Last message',
    /** Heading above the conversations waiting for the user, when the list is grouped by date. */
    groupAwaitingOwner: 'Needs you',
    /** Heading above the conversations with a turn going on, when the list is grouped by date. */
    groupRunning: 'Working',
    today: 'Today',
    yesterday: 'Yesterday',
    previous7: 'Previous 7 days',
    previous30: 'Previous 30 days',
    rename: 'Rename',
    archive: 'Archive',
    unarchive: 'Unarchive',
    /** Read after a conversation's title while a turn of it waits for the user (its row shows a raised hand). */
    threadAwaitingOwner: 'Needs you',
    /** Read after a conversation's title while a turn of it is going on (its row shows a running mark). */
    threadRunning: 'Working',
    /** Read after a conversation's title when it has a reply not seen yet (its row shows a dot). */
    threadUnread: 'Unread',
    /** A conversation row's tooltip: when it was last active ("5 minutes ago", "Dec 3"). */
    lastActive: 'Last active {time}',
    delete: 'Delete',
    /** The Active / Archived tabs of the Recents page. */
    tabs: 'Conversation status',
    searchPlaceholder: 'Search recents...',
    closeSearch: 'Close search',
    /** The top bar's inline confirmation before deleting the open conversation. */
    deleteThreadConfirm: 'Delete this conversation?',
    emptyActive: 'No conversations yet.',
    emptyArchived: 'No archived conversations.',
    /** The confirmation before deleting the checked conversations. {count} = how many. */
    deleteMany: 'Delete {count} conversations?',
    deleteManyText: 'They cannot be restored.',
  },
  /* Tool steps in an answer (TToolStep and the views built on it). */
  tools: {
    /** A step's state, read out before its words. */
    running: 'Running',
    completed: 'Done',
    failed: 'Failed',
    pending: 'Not finished',
    /** {count} = number of lines. */
    showAll: 'Show all {count} lines',
    showLess: 'Show less',
    /** Heading above the pages a search found. */
    results: 'Results',
    noResults: 'No results',
    /** The CLI's WebSearch: the query follows. */
    webSearchRunning: 'Searching the web',
    webSearchDone: 'Searched the web',
    webSearchFailed: "Couldn't search the web",
    /** The CLI's WebFetch: the site follows. */
    webFetchRunning: 'Reading',
    webFetchDone: 'Read',
    webFetchFailed: "Couldn't read",
    /** A run of steps summed up in one line: what joins its parts. */
    summaryJoin: ', ',
    /** {count} = steps the summary does not name. */
    moreSteps: '{count} more',
    /** {count} = failed steps (two or more). */
    stepsFailed: '{count} steps failed',
    /** One step failed and a later step of its kind then did it. */
    stepRecovered: 'A step retried after an error',
    /** {count} = steps that failed and were then done again (two or more). */
    stepsRecovered: '{count} steps retried after errors',
    /** {count} = steps the answer stopped before they finished. */
    stepsNotFinished: '{count} not finished',
    /** A tool that brings no words of its own. {tool} = its readable name. */
    usingTool: 'Using {tool}',
    usedTool: 'Used {tool}',
    /** {count} = how many times. */
    usedToolTimes: 'Used {tool} {count} times',
    toolFailed: '{tool} failed',
    /** The CLI's WebFetch in a run's summary. {count} = pages read. */
    readingPage: 'Reading a page',
    readPage: 'Read a page',
    readPages: 'Read {count} pages',
    /** The CLI's file and shell tools (Read, Edit, Write, Bash, Grep, Glob). {count} = how many. */
    readingFile: 'Reading a file',
    readFile: 'Read a file',
    readFiles: 'Read {count} files',
    readFileFailed: "Couldn't read a file",
    editingFile: 'Editing a file',
    editedFile: 'Edited a file',
    editedFiles: 'Edited {count} files',
    editFileFailed: "Couldn't edit a file",
    writingFile: 'Writing a file',
    wroteFile: 'Wrote a file',
    wroteFiles: 'Wrote {count} files',
    writeFileFailed: "Couldn't write a file",
    runningCommand: 'Running a command',
    ranCommand: 'Ran a command',
    ranCommands: 'Ran {count} commands',
    commandFailed: 'A command failed',
    searchingCode: 'Searching the code',
    searchedCode: 'Searched the code',
    searchCodeFailed: "Couldn't search the code",
    readPageFailed: "Couldn't read a page",
    /** An inline widget (show_widget): its title follows. {count} = widgets made in one run. */
    widgetRunning: 'Creating a widget',
    widgetDone: 'Created a widget',
    widgetFailed: "Couldn't create a widget",
    widgetsDone: 'Created {count} widgets',
    /**
     * The CLI's AskUserQuestion: the agent asks the person; the first question follows.
     * `...Declined`: the person chose not to answer, or no one answered in time (an outcome, not a failure).
     */
    askQuestionRunning: 'Asking you a question',
    askQuestionDone: 'Got your answer',
    askQuestionDeclined: 'Question left unanswered',
    askQuestionFailed: "Couldn't ask a question",
    /** The CLI's EnterPlanMode: the agent starts planning before it changes anything. */
    enterPlanModeRunning: 'Starting a plan',
    enterPlanModeDone: 'Started a plan',
    enterPlanModeFailed: "Couldn't start a plan",
    /**
     * The CLI's ExitPlanMode: the agent hands over its plan and asks to start.
     * `...Declined`: the plan went back to the agent (with feedback, or unanswered in time) and it keeps planning.
     */
    exitPlanModeRunning: 'Waiting for the plan to be approved',
    exitPlanModeDone: 'Plan approved',
    exitPlanModeDeclined: 'Plan sent back',
    exitPlanModeFailed: "Couldn't hand over the plan",
  },
  /* TWidgetCall / TWidgetFrame - an interactive widget an agent put into its reply. */
  widget: {
    /** While the agent is still writing it. */
    building: 'Building the widget…',
    /** Shown when the widget has no title. */
    untitled: 'Widget',
    expand: 'Open larger',
    close: 'Close',
    copySource: 'Copy HTML',
    copied: 'Copied',
    download: 'Download HTML',
    /** The widget navigated its frame away and was stopped. */
    navigated: 'This widget tried to leave the page and was stopped.',
    reload: 'Reload',
    /** The product registered the renderer without a usable runner URL. */
    noRunner: 'This widget cannot be shown here.',
    /** The widget asks to send a message as the user; the text follows. */
    messageRequest: 'The widget wants to send this message:',
    send: 'Send',
    cancel: 'Cancel',
  },
  /* TLandingPage - the empty state before the first message. */
  landing: {
    greeting: 'What can I do for you?',
    placeholder: 'Assign a task or ask anything',
  },
  /* The signed-out welcome screen (defineChatApp({ guestWelcome })). */
  welcome: {
    signIn: 'Sign in',
    /** Under the composer: what happens when the visitor sends. */
    hint: 'You will be asked to sign in first, and your message is sent right after.',
  },
  sidebar: {
    collapse: 'Collapse sidebar',
    /** The same button on a narrow screen, where the sidebar is a drawer. */
    close: 'Close sidebar',
    expand: 'Expand sidebar',
    show: 'Show sidebar',
    settings: 'Settings',
    commandPalette: 'Command palette',
    /** {group} = nav group label. */
    collapseGroup: 'Collapse {group}',
    expandGroup: 'Expand {group}',
    /** Read after a collapsed group's name: its items' badges added up. */
    groupBadgeCount: '{count} inside',
    /** Read after a collapsed group's name when its items have badges that are not counts. */
    groupBadgeDot: 'something new inside',
    /** A sidebar entry's menu when the groups can be rearranged (`TSidebarNav` `reorderable`). */
    moveUp: 'Move up',
    moveDown: 'Move down',
    /** Opens the list of groups an entry can go to (each named by `NavGroup.menuLabel` or its label). */
    moveTo: 'Move to',
    /** Heard after a move: where the entry is now. */
    movedTo: 'Moved to position {position}',
    movedToGroup: 'Moved to {group}, position {position}',
    /** The collapsible group the shell keeps the rest of its entries in (`TChatApp` `navLayout`). */
    moreNav: 'More',
    /** The top run of the pinned nav, in an entry's "Move to" list. */
    topNav: 'Top',
    /** The nav menus' submenu of the entries the person hid (`TChatApp` `navLayout.hidden`). */
    hiddenNav: 'Hidden',
    hideEntry: 'Hide',
    /** The person's own nav groups (`TChatApp` `navCustomGroups`, `TNavGroupDialog`). */
    newGroup: 'New group…',
    editGroup: 'Edit group…',
    deleteGroup: 'Delete group',
    newGroupTitle: 'New group',
    editGroupTitle: 'Edit group',
    groupName: 'Name',
    groupIcon: 'Icon',
    createGroup: 'Create',
    saveGroup: 'Save',
  },
  composer: {
    /** Accessible name of the model picker. */
    model: 'Model',
    /** The effort row in the model picker, and the title of its submenu. */
    effort: 'Thinking effort',
    /** Shown beside the model's default effort in the effort submenu. */
    effortDefault: 'Default',
    /** The entry of a model picker's effort list that leaves the effort to the model (`TModelPicker` `effortDefault`). */
    effortModelDefault: 'Model default',
    /**
     * Names of reasoning efforts, by the runtime's own value (Claude Code's and Codex's levels, Kimi Code's off / on
     * switch); a value not listed here is shown as it is.
     */
    effortNames: {
      none: 'None',
      minimal: 'Minimal',
      low: 'Low',
      medium: 'Medium',
      high: 'High',
      xhigh: 'Extra high',
      max: 'Max',
      off: 'Off',
      on: 'On',
    } as Record<string, string>,
    /** One line under each effort in the effort submenu, by its value; none for a value not listed here. */
    effortHints: {
      none: 'Answers without thinking first',
      minimal: 'Barely thinks: the quickest replies',
      low: 'Quick answers for simple questions, using the least',
      medium: 'A balance of speed, depth and usage',
      high: 'Thinks longer before answering harder questions',
      xhigh: 'Thinks at length for complex, many-step work',
      max: 'The deepest thinking: slowest, and uses the most',
      off: 'Answers without thinking first',
      on: 'Thinks before answering',
    } as Record<string, string>,
    attach: 'Attach files',
    removeAttachment: 'Remove attachment',
    /** Accessible name of the strip of attachments inside the composer. */
    attachments: 'Attachments',
    voiceInput: 'Voice input',
    /** The primary button while dictating: ends it, keeping what was heard. */
    stopRecording: 'Stop dictation',
    /** Placeholder and screen-reader status while dictating. */
    listening: 'Listening…',
    send: 'Send',
    /** The primary button while a turn runs and the box has a message: it goes once the turn has ended. */
    queue: 'Send when this reply ends',
    /** {size} = human-readable limit, {names} = comma-separated file names. */
    filesTooLarge: 'Not attached, larger than {size}: {names}',
    /** {names} = comma-separated file names. */
    filesNotAccepted: 'Not attached, this type of file is not accepted here: {names}',
    dismiss: 'Dismiss',
    /* Why voice input stopped: what happened and what the user can do. */
    voiceMicBlocked:
      'Microphone access is blocked for this site. Click the icon at the left of the address bar, allow the microphone, then try again.',
    voiceMicNotGranted:
      "Microphone access wasn't granted. If your browser asked, choose Allow and try again. If it didn't ask, this browser or app doesn't let this page use the microphone.",
    voiceServiceNotAllowed:
      "This browser doesn't provide speech recognition on this page. Type your message instead, or try another browser.",
    voiceNoMicrophone: 'No microphone could be used. Connect one, or close other apps that are using it, then try again.',
    voiceNetwork:
      "Couldn't reach the speech recognition service. Check your connection and try again. Some browsers and apps don't provide this service; type your message instead.",
    voiceNoSpeech: 'No speech was heard. Check that the right microphone is selected, then try again.',
    voiceLanguageNotSupported: "Voice input doesn't support this language in this browser. Type your message instead.",
    voiceAborted: 'Voice input was interrupted. Try again.',
    voiceUnavailable: "Voice input couldn't start. Try again, or type your message instead.",
    /** The primary button and screen-reader status while a dictation's recording is turned into text. */
    transcribing: 'Transcribing…',
    /** Notice above the text when a recording could not be transcribed; the recording is kept for Retry. */
    transcriptionFailed: 'Transcription failed',
    retryTranscription: 'Retry',
    /** {seconds} = the silence limit the recording stopped at. */
    voiceSilenceStopped: 'Dictation stopped after {seconds} seconds without speech.',
    voiceMaxDurationStopped: 'Dictation stopped at its 10-minute limit.',
  },
  account: {
    signOut: 'Sign out',
    email: 'Email',
    role: 'Role',
    fallbackName: 'User',
    accountLabel: 'Account',
    userMenu: 'Account menu',
    switchAccount: 'Switch account',
    /** Back row of a submenu in the account menu. {label} = the item that opened it. */
    backTo: 'Back to {label}',
  },
  settings: {
    appearance: 'Appearance',
    /* Built-in section names in the settings dialog. */
    security: 'Security',
    personalization: 'Personalization',
    usage: 'Usage',
    about: 'About',
    themeLight: 'Light',
    themeDark: 'Dark',
    themeSystem: 'Follow System',
    /** {brand} = brand name passed to TChatApp. */
    poweredBy: 'Powered by Tnzi.NET, a modular AI framework.',
    search: 'Search',
    searchAria: 'Search settings',
    noResults: 'No matching settings.',
    /** The list of settings found, in place of the sections while a search is typed. */
    results: 'Settings found',
    /** Accessible name of the settings dialog's section list. */
    sections: 'Settings sections',
    language: 'Language',
    theme: 'Theme',
    /* TStepUpPrompt - re-authentication for [RequireStepUp] account writes. */
    stepUpTitle: 'Confirm it is you',
    stepUpIntro: 'This action requires you to verify it is really you before it goes ahead.',
    stepUpMethodPasskey: 'Use a passkey',
    stepUpMethodTotp: 'Authenticator app code',
    stepUpMethodSms: 'Send a code by SMS',
    stepUpMethodEmail: 'Send a code by email',
    stepUpNoMethods:
      'No verification method is available for this account. Add a passkey, or verify your email address or phone number, then try again.',
    stepUpCodeHintTotp: 'Enter the code from your authenticator app.',
    /** {to} = masked address the code went to. */
    stepUpCodeSentTo: 'We sent a code to {to}.',
    stepUpCodeSent: 'We sent you a code.',
    stepUpCodePlaceholder: 'Verification code',
    stepUpBack: 'Use another method',
    stepUpResend: 'Resend code',
    stepUpCancel: 'Cancel',
    stepUpVerify: 'Verify',
  },
  /* TAccountSettings - the signed-in user's own profile and password. */
  accountSettings: {
    profileTitle: 'Profile',
    displayName: 'Display name',
    email: 'Email',
    emailHint: 'A code is sent to the new address to prove you own it.',
    phone: 'Phone',
    phoneHint: 'A code is sent to the new number to prove you own it.',
    notSet: 'Not set',
    change: 'Change',
    newEmail: 'New email',
    newPhone: 'New phone',
    codeSentHint: 'Enter the code we just sent there.',
    willSendHint: 'We will send a verification code to it.',
    emailPlaceholder: 'name@example.com',
    phonePlaceholder: 'Phone number',
    codePlaceholder: 'Verification code',
    cancel: 'Cancel',
    sendCode: 'Send code',
    confirm: 'Confirm',
    emailUpdated: 'Email updated.',
    phoneUpdated: 'Phone updated.',
    reset: 'Reset',
    save: 'Save',
    passwordTitle: 'Password',
    currentPassword: 'Current password',
    newPassword: 'New password',
    confirmPassword: 'Confirm new password',
    currentPasswordPlaceholder: 'Enter your current password',
    newPasswordPlaceholder: 'Enter a new password',
    confirmPasswordPlaceholder: 'Enter the new password again',
    passwordMismatch: 'The two new passwords do not match.',
    passwordUpdated: 'Password updated.',
    updatePassword: 'Update password',
    showPassword: 'Show password',
    hidePassword: 'Hide password',
    photo: 'Profile photo',
    photoHint: 'PNG, JPEG, or WebP, up to {size} MB.',
    photoChange: 'Change profile photo',
    photoRemove: 'Remove profile photo',
    photoWrongType: 'Choose a PNG, JPEG, or WebP image.',
    photoTooLarge: 'That image is larger than {size} MB.',
    photoFailed: 'The photo could not be saved.',
    deleteTitle: 'Delete account',
    deleteLabel: 'Delete your account',
    deleteHint: 'You will be signed out everywhere and will not be able to sign in again.',
    deleteButton: 'Delete account',
    deleteConfirmLabel: 'Confirm deletion',
    deleteTypeToConfirm: 'Type {target} to confirm.',
    deleteConfirmButton: 'Delete my account',
    deleteMismatch: 'That does not match your account.',
    deleteInUse: 'Your account is still in use, so it cannot be deleted yet.',
    deleteNeedsVerification: 'Verify it is you, then try again.',
    deleteFailed: 'The account could not be deleted.',
  },
  /* TSecuritySettings - two-factor authentication and active sessions. */
  securitySettings: {
    twoFactorTitle: 'Two-factor authentication',
    authenticator: 'Authenticator app',
    authenticatorHint: 'A six-digit code from an app such as 1Password or Google Authenticator.',
    on: 'On',
    off: 'Off',
    scan: 'Scan this',
    qrLabel: 'QR code for your authenticator app',
    cantScan: "Can't scan? Enter this key in your app:",
    codePlaceholder: '6-digit code',
    setUp: 'Set up',
    turnOn: 'Turn on',
    paused: 'Currently paused',
    pausedHint: 'Your authenticator is still enrolled. Resume to require codes again.',
    resume: 'Resume',
    pause: 'Pause',
    remove: 'Remove authenticator',
    sessionsTitle: 'Active sessions',
    unknownDevice: 'Unknown device',
    thisDevice: 'This device',
    revoke: 'Revoke',
    revokeConfirm: 'Sign out this device?',
    noSessions: 'No sessions recorded.',
    signOutOthers: 'Sign out other devices',
    signOutOthersConfirm: 'Sign out every other device? You stay signed in here.',
    turnOff: 'Turn off',
    emailCode: 'Email verification code',
    emailCodeHint: 'Get a code by email when you sign in.',
    emailNeedsAddress: 'Confirm your email address first.',
    passkey: 'Passkey or security key',
    passkeyHint: 'Verify with your device, a fingerprint or a hardware key.',
    passkeyAdd: 'Add a passkey',
    passkeyAddAnother: 'Add another',
    unnamedPasskey: 'Passkey',
    passkeyBackedUp: 'Synced',
    removeKey: 'Remove',
    removeKeyConfirm: 'Remove this key?',
  },
  /* TPersonalizationSettings - what the assistant should know about the user. */
  personalizationSettings: {
    name: 'What should the assistant call you?',
    nameHint: 'Used when it addresses you directly.',
    namePlaceholder: 'Your preferred name',
    role: 'What do you do?',
    roleHint: 'Helps it pitch answers at the right level.',
    rolePlaceholder: 'e.g. Backend engineer',
    language: 'Preferred language',
    languageHint: 'What it should answer in unless you ask otherwise.',
    languagePlaceholder: 'e.g. English',
    content: 'Anything else it should know',
    contentHint: 'Applied to every new conversation.',
    contentPlaceholder: 'Preferences, context about your work, how you like answers structured…',
    reset: 'Reset',
    save: 'Save',
  },
  /* TUsageSettings - the signed-in user's usage limits, as shares of each window. */
  usageSettings: {
    title: 'Usage limits',
    session: 'Current session',
    weekly: 'Weekly limit',
    /** {duration} = window length, e.g. "5 hours". */
    sessionHint: 'Starts with your first message and lasts {duration}.',
    /** {duration} = window length, e.g. "7 days". */
    weeklyHint: 'Renews every {duration}.',
    /** {percent} = whole number. */
    used: '{percent}% used',
    noLimit: 'No limit',
    notStarted: 'Starts with your next message',
    /** {time} = when the figures were read. */
    lastUpdated: 'Last updated: {time}',
    refresh: 'Refresh',
    loadFailed: 'Usage could not be loaded.',
    noLimits: 'No usage limits apply to your account.',
  },
  /* The usage ring beside the avatar (`TUsageIndicator`). */
  usageIndicator: {
    title: 'Usage limits',
    /** Accessible name of the ring: {name} = tightest limit, {percent} = whole number. */
    ringShare: 'Usage limits: {name}, {percent}% used',
    /** Accessible name of the ring for a limit without a share: {status} = one of the status words below. */
    ringStatus: 'Usage limits: {name}, {status}',
    /** {percent} = whole number. */
    percent: '{percent}%',
    statusOk: 'Within limit',
    statusNear: 'Near limit',
    statusExhausted: 'Limit reached',
    /** The figures shown are from an earlier read (the latest refresh failed). {time} = when they were read. */
    readAt: 'Read at {time}',
  },
  /* Usage-limit wording shared by the settings page, the composer notice and a refused reply. */
  usageLimits: {
    /** BCP-47 tag for dates and times in this dictionary's language. */
    dateLocale: 'en-US',
    /** {time} = countdown, e.g. "2 hr 13 min". */
    resetsIn: 'Resets in {time}',
    /** {time} = day and time, e.g. "Thu 10:59 PM". */
    resetsAt: 'Resets {time}',
    hoursMinutes: '{hours} hr {minutes} min',
    hours: '{hours} hr',
    minutes: '{minutes} min',
    lessThanMinute: 'less than a minute',
    /** Window lengths: {count} = number. */
    durationMinutes: '{count} minutes',
    durationHour: '1 hour',
    durationHours: '{count} hours',
    durationDay: '1 day',
    durationDays: '{count} days',
    reachedSession: "You've reached your session limit.",
    reachedWeekly: "You've reached your weekly limit.",
    reached: "You've reached your usage limit.",
    /** {time} = countdown. */
    resetSentenceIn: 'It resets in {time}.',
    /** {time} = day and time. */
    resetSentenceAt: 'It resets {time}.',
    /** A limit of zero does not reset on its own. */
    noReset: 'Ask an administrator to raise it.',
    draftKept: 'Your message was not sent and is still in the box.',
    /** {percent} = whole number. */
    warningSession: "You've used {percent}% of your session limit.",
    /** {percent} = whole number. */
    warningWeekly: "You've used {percent}% of your weekly limit.",
    /** The user's own subscription (behind an external CLI) is close to its limit. */
    subscriptionWarning: 'Your subscription is close to its usage limit.',
    /** The user's own API key: {percent} = whole number, {spent} / {limit} = amounts. */
    ownKeyWarning: "Your API key has used {percent}% of this month's limit ({spent} of {limit}).",
    /** {spent} / {limit} = amounts. */
    ownKeyReached: "Your API key has reached this month's limit ({spent} of {limit}).",
    dismiss: 'Dismiss',
  },
  views: {
    agents: 'Agents',
    scheduled: 'Scheduled',
    artifacts: 'Artifacts',
    skills: 'Skills',
    knowledge: 'Knowledge',
    chat: 'Chat',
  },
  palette: {
    placeholder: 'Type a command or search...',
    noResults: 'No matching actions.',
    escHint: 'Esc',
    /** The section of the actions run lately, shown on an empty search. */
    recent: 'Recent',
    /** While an async source is still being asked. */
    searching: 'Searching...',
    /** {source} = the source's category. */
    sourceFailed: "Couldn't search {source}.",
    /** The entry that opens the palette (sidebar, rail). */
    open: 'Search',
    /** The search box's placeholder while the scope list shows (Tab on an empty query). */
    scopePlaceholder: 'Narrow to...',
    /** Accessible name of the scope list. */
    scopes: 'Scopes',
    noScopes: 'No matching scopes.',
    /** A chip's remove button; {scope} = the scope's label. */
    removeScope: 'Remove {scope}',
  },
  reasoning: {
    thinking: 'Thinking...',
    collapsed: 'Show reasoning',
    expanded: 'Hide reasoning',
    duration: '{seconds}s',
    thoughtFor: 'Thought for {seconds}s',
  },
  cli: {
    working: 'Working...',
    waitingTools: 'Running tools...',
    noActivity: 'No activity yet',
    showMore: 'Show full output',
    showLess: 'Show less',
  },
  tasks: {
    /** A sub-agent with neither a description nor a type. */
    agent: 'Sub-agent',
    /** A background command with neither a description nor a command line. */
    command: 'Background command',
    running: 'Running',
    completed: 'Done',
    failed: 'Failed',
    stopped: 'Stopped',
    /** Tag on a task that runs in the background. */
    background: 'Background',
    /** A run's line: the phrases are the start of a line, like the other steps' (see `tools`). */
    agentRunning: 'Running an agent',
    agentOngoing: 'An agent running',
    /** {count} = how many. */
    agentsOngoing: '{count} agents running',
    agentDone: 'Ran an agent',
    agentsDone: 'Ran {count} agents',
    agentFailed: 'An agent failed',
    agentStopped: 'Stopped an agent',
    agentsStopped: 'Stopped {count} agents',
    commandRunning: 'Running a background command',
    commandOngoing: 'A background command running',
    commandsOngoing: '{count} background commands running',
    commandDone: 'Finished a background command',
    commandsDone: 'Finished {count} background commands',
    commandFailed: 'A background command failed',
    commandStopped: 'Stopped a background command',
    commandsStopped: 'Stopped {count} background commands',
    /** {count} = tool calls a sub-agent made (one). */
    oneTool: '1 tool call',
    /** {count} = tool calls a sub-agent made. */
    tools: '{count} tool calls',
    /** What a running sub-agent does when the CLI has not said yet. */
    working: 'Working...',
    /** A task's own panel (`TTaskPanel`): the task it was given, folded. */
    prompt: 'Instructions',
    showMore: 'Show more',
    showLess: 'Show less',
    model: 'Model',
    result: 'Report',
    /** The panel's sections, in order: what it does now, what it produced, its steps. */
    now: 'Now',
    /** A command's output section. */
    output: 'Output',
    /** The command line of a command task. */
    commandLine: 'Command',
    /** {code} = the exit code a finished command reported. */
    exitCode: 'Exit code {code}',
    /** A running command: the CLI does not stream its output. */
    runningInBackground: 'Running in the background. The CLI keeps its output and says how it ended.',
    /** A running sub-agent before its report. */
    reportPending: 'Its report shows here when it finishes.',
    steps: 'Steps',
    /** {count} = steps folded above the latest ones. */
    earlierSteps: 'Show {count} earlier steps',
    noSteps: 'No steps yet',
    nestedSteps: 'The CLI does not stream the steps of a sub-agent that another sub-agent started; its state and report are here.',
    back: 'Back',
    close: 'Close',
    /** {title} = the task's description. Opens a sub-agent's panel. */
    open: 'Open {title}',
    stop: 'Stop',
    /** {title} = the task's description. Accessible name of a stop button. */
    stopNamed: 'Stop {title}',
    stopping: 'Stopping...',
    /** The side panel's list, and the short name for a tab or a button that shows it. */
    listTitle: 'Tasks',
    listEmpty: 'No tasks yet',
    /** The composer's task indicator (`TTaskIndicator`) when nothing is under way. */
    indicator: 'Tasks',
    /** The indicator's panel with nothing left running. */
    noneRunning: 'Nothing is running',
    /** Opens the full list. */
    viewAll: 'View all',
    /** {count} = how many have finished. A row that opens and closes the finished ones. */
    finished: '{count} finished',
    /** Images a run's steps returned, at the end of its line. */
    images: 'Images from these steps',
    /** {index} / {count}: which image of the run's images. */
    imageCount: '{index} of {count}',
    /** {count} = lines the run's steps added / removed in files. */
    linesAdded: '{count} lines added',
    linesRemoved: '{count} lines removed',
    /** The indicator's chip: counts of what is under way, joined by ` · ` ("2 delegates · 1 command"). */
    chipDelegate: '1 delegate',
    chipDelegates: '{count} delegates',
    chipCommand: '1 command',
    chipCommands: '{count} commands',
    chipAgent: '1 sub-agent',
    chipAgents: '{count} sub-agents',
    /** {count} = entries that need the user. Accessible addition to the chip's label. */
    chipAttention: '{count} need you',
    /** Outside tasks the product reports (`ExternalTask`): the heading of their group. */
    externalTitle: 'Delegated',
    /** An outside task's kind, on its second line. */
    delegate: 'Delegated',
    /** Where an outside task stands (`ExternalTaskStatus`). */
    externalStatus: {
      pending: 'Waiting to deliver',
      running: 'In progress',
      awaiting: 'Waiting for you',
      answered: 'Answered',
      failed: 'Failed',
    },
    /** How an outside task came out (`ExternalTaskOutcomeKind`), in place of its status word. */
    externalOutcome: {
      done: 'Done',
      blocked: 'Blocked',
      'needs-decision': 'Needs your decision',
      declined: 'Declined',
    },
    /** {title} = the entry's title. Accessible name of a row's clear button. */
    dismissNamed: 'Clear {title}',
    dismiss: 'Clear',
    /** Clears every entry that may be cleared. */
    dismissAll: 'Clear all',
  },
  find: {
    /** The find-in-conversation field's placeholder and label. */
    placeholder: 'Find in conversation',
    /** {current} = the hit shown; {total} = hits in the conversation. */
    position: '{current} of {total}',
    noResults: 'No results',
    /** The server could not search the whole history: hits in older messages may be missing. */
    incomplete: "Couldn't search the whole history",
    previous: 'Previous match (Shift+Enter)',
    next: 'Next match (Enter)',
    close: 'Close (Esc)',
  },
  turn: {
    /** {duration} = how long the turn worked ("4 min"); {steps} = its steps ("30 steps"). The folded turn's status line. */
    foldedSummary: '{duration} · {steps}',
    /** The folded turn's status line when it took no steps. */
    foldedDuration: '{duration}',
    seconds: '{count} sec',
    minutes: '{count} min',
    hoursMinutes: '{hours} h {minutes} min',
    oneStep: '1 step',
    steps: '{count} steps',
    showWork: 'Show the work',
    hideWork: 'Hide the work',
    /** {count} = files changed in the turn. Title of the changed files card. */
    changedFiles: 'Changed {count} files',
    changedOneFile: 'Changed 1 file',
    /** {count} = files not listed. */
    moreFiles: '{count} more files',
    openInChanges: 'Open in changes',
    /** {path} = the file's path. Accessible name of a file row that shows its diff. */
    showDiff: 'Show changes to {path}',
    renamedFrom: 'Renamed from {path}',
    created: 'New',
    deleted: 'Deleted',
    truncated: 'Truncated',
    noLines: 'No line changes',
    /** {count} = items done, {total} = all items. The docked task list. */
    tasksProgress: 'Tasks {count}/{total}',
    tasks: 'Tasks',
    showTasks: 'Show all tasks',
    hideTasks: 'Hide tasks',
    taskAdded: 'Added',
    taskStarted: 'Started',
    taskCompleted: 'Completed',
    taskRemoved: 'Removed',
    /** {count} = items removed. The removed items of a replaced list, folded into one line that opens on them. */
    tasksRemoved: 'Removed {count}',
    taskPending: 'To do',
    taskInProgress: 'In progress',
    taskDone: 'Done',
    /** The inline list's title when it is the first list of the conversation. */
    taskListCreated: 'Task list',
    /** The inline list's title when it changed. */
    taskListUpdated: 'Updated tasks',
    taskListCleared: 'Cleared the task list',
  },
  feedback: {
    helpful: 'Helpful',
    notHelpful: 'Not helpful',
    report: 'Report',
    thankYou: 'Thanks for your feedback',
    reasonPlaceholder: 'What went wrong?',
    sendReason: 'Send feedback',
  },
  agent: {
    handoff: 'Handing off to {agent}...',
    toolCall: 'Using {tool}...',
    toolResult: 'Result from {tool}',
    running: 'Agent running...',
    completed: 'Agent completed',
    failed: 'Agent failed',
    cancelled: 'Agent cancelled',
  },
  skill: {
    search: 'Search skills...',
    noResults: 'No skills found',
    activate: 'Activate',
    deactivate: 'Deactivate',
    category: 'Category',
    builtIn: 'Built-in',
    custom: 'Custom',
  },
  workflow: {
    run: 'Run workflow',
    stop: 'Stop workflow',
    addNode: 'Add node',
    deleteNode: 'Delete node',
    connect: 'Connect',
    status: 'Status',
    running: 'Running',
    completed: 'Completed',
    failed: 'Failed',
    paused: 'Paused',
    zoomIn: 'Zoom in',
    zoomOut: 'Zoom out',
    fitView: 'Fit to view',
  },
  quota: {
    usage: 'Usage',
    limit: 'Limit',
    remaining: 'Remaining',
    exceeded: 'Quota exceeded',
    resetDate: 'Resets on {date}',
  },
  token: {
    input: 'Input tokens',
    output: 'Output tokens',
  },
  plan: {
    title: 'Plan',
    collapse: 'Toggle plan',
  },
  task: {
    queue: 'Task Queue',
    pending: 'Pending',
    completed: 'Completed',
    running: 'Running',
    attachment: 'Attachment',
  },
  model: {
    select: 'Select model',
    search: 'Search models...',
    noResults: 'No models found',
    current: 'Current model',
  },
  checkpoint: {
    label: 'Checkpoint',
    save: 'Save checkpoint',
  },
  artifact: {
    title: 'Artifact',
    preview: 'Preview',
    code: 'Code',
    download: 'Download',
    close: 'Close',
    console: 'Console',
    openExternal: 'Open in new tab',
    noPreview: 'Preview not available',
    address: 'Preview address',
  },
  knowledge: {
    panel: 'Knowledge Base',
    selectBase: 'Select knowledge base',
    noBase: 'No knowledge bases',
    citations: 'Sources',
    usedSources: 'Used {count} sources',
    documentCount: '{count} docs',
  },
  mcp: {
    tools: 'MCP Tools',
    connected: 'Connected',
    disconnected: 'Disconnected',
    error: 'Error',
    toolCount: '{count} tools',
  },
  openIn: {
    label: 'Open in...',
    chatgpt: 'ChatGPT',
    claude: 'Claude',
    cursor: 'Cursor',
  },
  embed: {
    title: 'AI Chat',
    open: 'Open chat',
    close: 'Close chat',
    minimize: 'Minimize',
    expand: 'Expand',
  },
  toolbar: {
    search: 'Search',
    more: 'More actions',
    clearSearch: 'Clear search',
    /** Shown beside a folded action that has something applied (a filter). */
    active: 'On',
    /** {label} = the primary action, e.g. "New task". */
    primaryMenu: '{label}: more options',
    /** A tab's close button (`TTabStrip`). {label} = the tab. */
    closeTab: 'Close {label}',
    /** Read after a tab whose content has changes not saved. */
    unsavedTab: 'Unsaved changes',
  },
  list: {
    loadingMore: 'Loading more',
    loadMoreFailed: "Couldn't load more.",
    loadMore: 'Load more',
    end: "That's everything",
    /** {count} = how many are selected. */
    selected: '{count} selected',
    clearSelection: 'Clear selection',
  },
  approvals: {
    /** Accessible name of the cards above the composer. */
    region: 'Waiting for you',
    /** {time} = m:ss left. */
    expires: '{time} left; no answer by then counts as no',
    expired: 'Timed out, counted as no',
    /** {message} = why it failed. */
    failed: "Couldn't send your answer: {message}",
    closed: 'This card is no longer waiting for an answer',
    /** A card answered on another device or page before this answer arrived. */
    alreadyApproved: 'Already approved',
    alreadyDeclined: 'Already declined',
    /** {action} = one of the action* entries. */
    permissionTitle: 'The agent wants to {action}',
    allowOnce: 'Allow once',
    allowAlways: 'Always allow',
    reject: 'Deny',
    reason: 'Why',
    path: 'Path',
    file: 'File',
    url: 'Address',
    actionBash: 'run a command',
    actionWrite: 'write a file',
    actionEdit: 'edit a file',
    actionNotebookEdit: 'edit a notebook',
    actionWebFetch: 'read a web page',
    actionWebSearch: 'search the web',
    /** {tool} = the tool's name. */
    actionOther: 'use {tool}',
    questionTitle: 'The agent has a question for you',
    /** {count} = how many questions. */
    questionTitleMany: 'The agent has {count} questions for you',
    submit: 'Send answers',
    decline: 'Skip',
    own: 'Other',
    ownPlaceholder: 'Write your answer',
    multiple: 'Pick any',
    planTitle: 'The agent has a plan for your approval',
    approve: 'Approve',
    approveAskEdits: 'Approve, ask before changes',
    approveAcceptEdits: 'Approve, accept file edits',
    revise: 'Revise',
    send: 'Send back',
    cancel: 'Cancel',
    feedback: 'What to change (optional)',
    feedbackPlaceholder: 'For example: leave the database alone, only change the page',
    planEmpty: 'The agent handed over no plan.',
    planDraft: 'This is the draft the agent wrote while thinking.',
    /** Opens a box for what to tell the agent with the refusal. */
    denyWithWords: 'Deny and tell it…',
    denyWordsPlaceholder: 'What should it do instead?',
    denyWordsSend: 'Deny and send',
    /** {index} and {count}: which question of how many. */
    questionStep: '{index} of {count}',
    previousQuestion: 'Previous question',
    nextQuestion: 'Next question',
    /** Read out on a question card: how to answer it with the keyboard. */
    questionKeys: 'Press 1 to 9 to pick, left and right arrows to change question, Enter on the last one to send, Escape to fold the card.',
    /** The folded question card. {title} = the card's title. */
    waitingFor: 'Waiting for your answer: {title}',
    attachFiles: 'Attach files',
    /** The words given with a refusal could not be sent as a message: they are put back in the box. */
    wordsBack: "Your words couldn't be sent; they are back in the message box",
    /** {tool} = the tool's name. */
    receiptAllowed: 'You allowed {tool}',
    receiptDenied: 'You denied {tool}',
    /** {text} = the line before; {detail} = the command, file or address. */
    receiptWithDetail: '{text}: {detail}',
    /** {text} = the line before; {feedback} = what the user told the agent. */
    receiptSaid: '{text}, and said: {feedback}',
    receiptTimedOut: 'Request cancelled (timed out)',
    receiptCancelled: 'Request cancelled (the run ended)',
    receiptAnswered: 'You answered',
    receiptDeclined: 'You skipped the questions',
    receiptPlanApproved: 'You approved the plan',
    receiptPlanReturned: 'You sent the plan back',
    receiptPlan: 'The plan',
    receiptOnPhone: 'Answered on your phone',
    receiptOnTablet: 'Answered on your tablet',
    receiptOnDesktop: 'Answered on your computer',
    /** {device} = the device or client as the answer named it. */
    receiptOnDevice: 'Answered on {device}',
    /** {where} = one of the on* entries; {time} = the time. */
    receiptFooter: '{where} · {time}',
    /** A list row answered elsewhere ({where} = one of the rowOn* entries). */
    rowApproved: 'Approved',
    rowApprovedWhere: 'Approved {where}',
    rowDeclined: 'Declined',
    rowDeclinedWhere: 'Declined {where}',
    rowExpired: 'Timed out',
    rowCancelled: 'Cancelled',
    rowOnPhone: 'on your phone',
    rowOnTablet: 'on your tablet',
    rowOnDesktop: 'on your computer',
    /** {device} = the device or client as the answer named it. */
    rowOnDevice: 'on {device}',
    /** A list row whose card needs more than one row (a code to type): opens the full card. */
    rowOpen: 'Open',
  },
  waiting: {
    /** {time} = the time left before the deadline wakes the agent. */
    wakesIn: 'Wakes up in {time}',
    /** {time} = the time left before the agent stops waiting. */
    givesUpIn: 'Stops waiting in {time}',
    due: 'Deadline reached',
    /** A time left of an hour or more. */
    hours: '{hours}h {minutes}m',
    /** A time left of a day or more. */
    days: '{days}d {hours}h',
    woken: 'It happened; the agent carried on',
    wokenAtDeadline: 'Deadline reached; the agent carried on',
    cancelled: 'Wait cancelled',
    expired: 'Time ran out; the agent stopped waiting',
    cancel: 'Stop waiting',
    /** {message} = why it failed. */
    cancelFailed: "Couldn't stop the wait: {message}",
  },
  queue: {
    /** Accessible name of the queued messages above the composer. */
    region: 'Queued messages',
    /** {count} = how many wait to go. */
    title: '{count} queued',
    /** Accessible name of the info button beside the title. */
    about: 'How queued messages go',
    /** Behind the info button beside the title while the turn runs and cannot take messages: they go as the next turn. */
    hint: 'They go together when this turn ends',
    /** Behind the info button beside the title while the turn runs and takes messages as it works. */
    hintToAgent: 'The agent reads them between its steps',
    sending: 'Sending…',
    next: 'Goes next',
    /** A queued message written to the running agent, not yet taken in. */
    handed: 'With the agent',
    /** Behind the info button beside "With the agent". */
    handedInfo: 'The agent reads it after its current step',
    stopped: 'The turn was stopped, so this was not sent',
    /** Held: the turn it waited for (or was handed to) failed or was interrupted. */
    turnFailed: 'The previous turn failed, so this was not sent',
    /** In the title row when messages are held: sends every held one as one turn. */
    resume: 'Resume sending',
    /** {reason} = why its turn was refused. */
    failed: 'Not sent: {reason}',
    /** A held message whose refusal came with no reason the page can show. */
    failedNoReason: 'Not sent',
    reasonModel: 'this model is not available to you',
    reasonEffort: 'this thinking effort is not available for the model',
    reasonAgent: 'this assistant is not available to you',
    reasonLimit: 'you have reached your usage limit',
    reasonInterrupted: 'sending was interrupted; it may not have arrived',
    reasonNotTaken: 'the agent did not take it in',
    edit: 'Edit',
    remove: 'Remove',
    sendNow: 'Send now',
    /** Tooltip of "Send now" while the turn runs and takes messages: nothing is stopped. */
    sendNowHint: 'Give this to the agent now; it reads it after its current step',
    /** The button while the turn runs and cannot take this message: sending it stops the turn. */
    stopAndSend: 'Stop and send',
    /** Tooltip of "Stop and send". */
    stopAndSendHint: 'This turn cannot take a message while it works: stop it and send this one right away',
    /** The toggle on a waiting message: on, it waits for the turn to end instead of going into it. */
    afterTurn: 'Send after this turn',
    /** Accessible name of a queued message's attachments. */
    attachments: 'Attachments',
    send: 'Send',
    save: 'Save',
    cancel: 'Cancel',
    editLabel: 'Edit the queued message',
    /** The folded list on a phone while cards wait: shows the messages again. */
    show: 'Show',
    hide: 'Hide',
  },
  slash: {
    /** Heading and accessible name of the composer's `/` menu. */
    title: 'Skills and commands',
    loading: 'Reading…',
    loadFailed: "Couldn't read the commands here. Type / again in a moment.",
    none: 'No skill or command matches',
    keys: '↑↓ to choose · Enter to insert · Esc to close',
    /** Group headings of the menu. */
    commands: 'Commands',
    skills: 'Skills',
    /** The chip above the composer after a skill is chosen. {name} = the skill. */
    skillChip: 'Skill: {name}',
    removeSkill: 'Remove skill',
  },
  context: {
    /** The context meter's tooltip and accessible name: tokens used against the window. */
    used: 'Context {used} / {window}',
    /** The same when the window's size is not known. */
    usedOnly: 'Context {used}',
  },
  imageViewer: controlsEn.imageViewer,
  common: controlsEn.common,
};

/**
 * String record type derived from en structure. An entry is a string, or a map of strings keyed by a value the
 * backend gives (`composer.effortNames`: a runtime's own effort values), looked up at run time.
 */
export type AiLocaleMessages = {
  [K in keyof typeof en]: {
    [P in keyof (typeof en)[K]]: (typeof en)[K][P] extends string ? string : Record<string, string>;
  };
};
