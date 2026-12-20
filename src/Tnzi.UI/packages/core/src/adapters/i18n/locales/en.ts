/**
 * @tnzi/core/adapters/i18n/locales/en
 *
 * English translations.
 */

export default {
  // Common
  common: {
    home: 'Home',
    loading: 'Loading...',
    success: 'Success',
    error: 'Error',
    warning: 'Warning',
    info: 'Info',
    confirm: 'Confirm',
    cancel: 'Cancel',
    email: 'Email',
    role: 'Role',
    description: 'Description',
    delete: 'Delete',
    edit: 'Edit',
    view: 'View',
    save: 'Save',
    search: 'Search',
    reset: 'Reset',
    submit: 'Submit',
    close: 'Close',
    done: 'Done',
    back: 'Back',
    next: 'Next',
    prev: 'Previous',
    select: 'Select',
    selectAll: 'Select All',
    deselectAll: 'Deselect All',
    more: 'More',
    menu: 'Menu',
    noData: 'No Data',
    required: 'This field is required',
    minLength: 'Must be at least {min} characters',
    maxLength: 'Must be at most {max} characters',
    minSelected: 'Select at least {min}',
    maxSelected: 'Select at most {max}',
    invalid: 'Invalid value',
    invalidFormat: 'Invalid format',
  },

  // Auth
  auth: {
    login: 'Login',
    logout: 'Logout',
    register: 'Register',
    username: 'Username',
    password: 'Password',
    confirmPassword: 'Confirm Password',
    email: 'Email',
    phone: 'Phone',
    rememberMe: 'Remember Me',
    forgotPassword: 'Forgot Password?',
    noAccount: 'No account?',
    hasAccount: 'Already have an account?',
    loginSuccess: 'Login successful',
    registerSuccess: 'Registration successful',
    logoutSuccess: 'Logout successful',
    loginNow: 'Login now',
    passwordMismatch: 'Passwords do not match',
    enterUsername: 'Enter username',
    enterPassword: 'Enter password',
    enterEmail: 'Enter email',
    enterPhone: 'Enter phone number',
    verificationCode: 'Verification Code',
    enterVerificationCode: 'Enter verification code',
    sendCode: 'Send Code',
    newPassword: 'New Password',
    enterNewPassword: 'Enter new password',
    reenterPassword: 'Re-enter password',
    resetPassword: 'Reset Password',
    enterRegisteredEmail: 'Enter your registered email',
    captcha: 'Captcha',
    enterCaptcha: 'Enter captcha',
    refreshCaptcha: 'Refresh captcha',
    captchaLoadFailed: 'Failed to load captcha',
    captchaRequired: 'Please complete the captcha',
    captchaInvalid: 'Captcha verification failed, please try again',
    captchaUnsupported: 'This captcha provider ({provider}) has no built-in widget',
    captchaNotConfigured: 'The {provider} captcha is required but its configuration was not loaded',
    orLoginWith: 'Or login with',
    orRegisterWith: 'Or register with',
    agreeTerms: 'I agree to the Terms of Service and Privacy Policy',
    passwordMinLength: 'Password must be at least {min} characters',
    pleaseEnter: 'Please enter {field}',
    pleaseConfirm: 'Please confirm {field}',
    pleaseAgreeTerms: 'You must agree to the terms',
  },

  // CRUD
  crud: {
    create: 'Create',
    batchDelete: 'Batch Delete',
    confirmDelete: 'Are you sure you want to delete this item?',
    confirmBatchDelete: 'Are you sure you want to delete the selected items?',
  },

  // Table
  table: {
    total: 'Total {count}',
    totalItems: 'Total {count} items',
    actions: 'Actions',
    noMore: 'No more',
    page: 'Page',
    size: 'per page',
    jumpTo: 'Go to',
    refresh: 'Refresh',
    export: 'Export',
    print: 'Print',
    columns: 'Columns',
  },

  // Form
  form: {
    required: 'This field is required',
    invalidEmail: 'Invalid email address',
    invalidPhone: 'Invalid phone number',
    minLength: 'Must be at least {min} characters',
    maxLength: 'Must be at most {max} characters',
    minSelected: 'Select at least {min}',
    maxSelected: 'Select at most {max}',
    invalidFormat: 'Invalid format',
  },

  // Upload
  upload: {
    selectFile: 'Select File',
    dragDrop: 'Drag and drop file here',
    uploading: 'Uploading...',
    uploadSuccess: 'Upload successful',
    uploadFailed: 'Upload failed',
    cropFailed: 'The image could not be cropped. Please try another file.',
    fileSizeLimit: 'File size exceeds limit',
    fileTypeLimit: 'File type not supported',
  },

  // Date
  date: {
    today: 'Today',
    yesterday: 'Yesterday',
    tomorrow: 'Tomorrow',
    weekAgo: 'A week ago',
    monthAgo: 'A month ago',
    yearAgo: 'A year ago',
  },

  // Page and empty states (the phone's TMobilePageState / TMobileEmptyState / TMobileInfoTip)
  pageState: {
    loadFailed: "Couldn't load",
    retry: 'Try again',
    notFound: 'Not found',
    notFoundHint: 'It may have been moved or deleted.',
    moreInfo: 'More information',
  },

  // Category colour names (the phone's TMobileSwatchPicker: each swatch's accessible name)
  colors: {
    red: 'Red', orange: 'Orange', yellow: 'Yellow', green: 'Green', mint: 'Mint', teal: 'Teal',
    cyan: 'Cyan', blue: 'Blue', indigo: 'Indigo', purple: 'Purple', pink: 'Pink', brown: 'Brown', gray: 'Gray',
    /** The swatch picker's cell that opens a colour of the person's own. */
    custom: 'Custom colour',
  },

  // Conversation area (the phone's TMobileMessages)
  messages: {
    latest: 'Back to latest',
  },

  // Date and time row (the phone's TMobileDateTimeRow)
  dateTimeRow: {
    /** The value pill when nothing is chosen. */
    none: 'None',
    clear: 'Clear',
  },

  // Model picker (the phone's TMobileModelPicker; ui-ai has its own words)
  modelPicker: {
    model: 'Model',
    effort: 'Thinking effort',
    /** Beside the model's default effort in the effort list. */
    effortDefault: 'Default',
    /** The effort entry that leaves the effort to the model. */
    effortModelDefault: 'Model default',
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
    },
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
    },
  },
} as const;
