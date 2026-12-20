/**
 * @tnzi/core/adapters/i18n/locales/zh-cn
 *
 * Chinese translations.
 */

export default {
  // Common
  common: {
    home: '首页',
    loading: '加载中...',
    success: '成功',
    error: '错误',
    warning: '警告',
    info: '信息',
    confirm: '确认',
    cancel: '取消',
    email: '邮箱',
    role: '角色',
    description: '描述',
    delete: '删除',
    edit: '编辑',
    view: '查看',
    save: '保存',
    search: '搜索',
    reset: '重置',
    submit: '提交',
    close: '关闭',
    done: '完成',
    back: '返回',
    next: '下一步',
    prev: '上一步',
    select: '请选择',
    selectAll: '全选',
    deselectAll: '取消全选',
    more: '更多',
    menu: '菜单',
    noData: '暂无数据',
    required: '此字段为必填项',
    minLength: '至少 {min} 个字符',
    maxLength: '最多 {max} 个字符',
    minSelected: '至少选择 {min} 项',
    maxSelected: '最多选择 {max} 项',
    invalid: '无效值',
    invalidFormat: '格式不正确',
  },

  // Auth
  auth: {
    login: '登录',
    logout: '退出',
    register: '注册',
    username: '用户名',
    password: '密码',
    confirmPassword: '确认密码',
    email: '邮箱',
    phone: '手机号',
    rememberMe: '记住我',
    forgotPassword: '忘记密码？',
    noAccount: '还没有账号？',
    hasAccount: '已有账号？',
    loginSuccess: '登录成功',
    registerSuccess: '注册成功',
    logoutSuccess: '退出成功',
    loginNow: '立即登录',
    passwordMismatch: '两次输入的密码不一致',
    enterUsername: '请输入用户名',
    enterPassword: '请输入密码',
    enterEmail: '请输入邮箱',
    enterPhone: '请输入手机号',
    verificationCode: '验证码',
    enterVerificationCode: '请输入验证码',
    sendCode: '发送验证码',
    newPassword: '新密码',
    enterNewPassword: '请输入新密码',
    reenterPassword: '请再次输入密码',
    resetPassword: '重置密码',
    enterRegisteredEmail: '请输入注册邮箱',
    captcha: '验证码',
    enterCaptcha: '请输入验证码',
    refreshCaptcha: '刷新验证码',
    captchaLoadFailed: '验证码加载失败',
    captchaRequired: '请完成人机验证',
    captchaInvalid: '人机验证未通过，请重试',
    captchaUnsupported: '该验证码提供商（{provider}）没有内置控件',
    captchaNotConfigured: '需要完成 {provider} 验证码，但未加载到它的配置',
    orLoginWith: '或通过以下方式登录',
    orRegisterWith: '或通过以下方式注册',
    agreeTerms: '我同意服务条款和隐私政策',
    passwordMinLength: '密码至少 {min} 个字符',
    pleaseEnter: '请输入{field}',
    pleaseConfirm: '请确认{field}',
    pleaseAgreeTerms: '请先同意服务条款',
  },

  // CRUD
  crud: {
    create: '新建',
    batchDelete: '批量删除',
    confirmDelete: '确定要删除此项吗？',
    confirmBatchDelete: '确定要删除选中的项吗？',
  },

  // Table
  table: {
    total: '共 {count} 条',
    totalItems: '共 {count} 条',
    actions: '操作',
    noMore: '没有更多了',
    page: '页',
    size: '条/页',
    jumpTo: '跳至',
    refresh: '刷新',
    export: '导出',
    print: '打印',
    columns: '列设置',
  },

  // Form
  form: {
    required: '此字段为必填项',
    invalidEmail: '邮箱格式不正确',
    invalidPhone: '手机号格式不正确',
    minLength: '至少 {min} 个字符',
    maxLength: '最多 {max} 个字符',
    minSelected: '至少选择 {min} 项',
    maxSelected: '最多选择 {max} 项',
    invalidFormat: '格式不正确',
  },

  // Upload
  upload: {
    selectFile: '选择文件',
    dragDrop: '拖拽文件到此处',
    uploading: '上传中...',
    uploadSuccess: '上传成功',
    uploadFailed: '上传失败',
    cropFailed: '图片无法裁剪，请换一个文件再试。',
    fileSizeLimit: '文件大小超出限制',
    fileTypeLimit: '不支持的文件类型',
  },

  // Date
  date: {
    today: '今天',
    yesterday: '昨天',
    tomorrow: '明天',
    weekAgo: '一周前',
    monthAgo: '一个月前',
    yearAgo: '一年前',
  },

  // 页面与空状态（手机的 TMobilePageState / TMobileEmptyState / TMobileInfoTip）
  pageState: {
    loadFailed: '加载失败',
    retry: '重试',
    notFound: '找不到',
    notFoundHint: '它可能已被移动或删除。',
    moreInfo: '更多信息',
  },

  // 分类色的名称（手机端 TMobileSwatchPicker：每个色块的无障碍名称）
  colors: {
    red: '红色', orange: '橙色', yellow: '黄色', green: '绿色', mint: '薄荷色', teal: '水鸭色',
    cyan: '青色', blue: '蓝色', indigo: '靛蓝色', purple: '紫色', pink: '粉色', brown: '棕色', gray: '灰色',
    custom: '自定义颜色',
  },

  // 对话区（手机端 TMobileMessages）
  messages: {
    latest: '回到最新',
  },

  // 日期时间行（手机端 TMobileDateTimeRow）
  dateTimeRow: {
    none: '无',
    clear: '清除',
  },

  // 模型选择器（手机的 TMobileModelPicker）
  modelPicker: {
    model: '模型',
    effort: '思考强度',
    effortDefault: '默认',
    effortModelDefault: '模型默认',
    effortNames: {
      none: '不思考',
      minimal: '极低',
      low: '低',
      medium: '中',
      high: '高',
      xhigh: '超高',
      max: '最高',
      off: '关',
      on: '开',
    },
    effortHints: {
      none: '不先思考，直接回答',
      minimal: '几乎不思考，回答最快',
      low: '回答最快，适合简单问题，用量最少',
      medium: '兼顾速度、深度与用量',
      high: '多想一会儿再回答较难的问题',
      xhigh: '为复杂、多步骤的工作长时间思考',
      max: '最深入的思考：最慢，用量也最多',
      off: '不先思考，直接回答',
      on: '先思考再回答',
    },
  },
} as const;
