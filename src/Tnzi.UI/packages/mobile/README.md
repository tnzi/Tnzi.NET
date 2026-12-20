# @tnzi/mobile

> 手机应用外壳与组件（Vue 3）：原生手感的页面栈与转场、iOS 侧滑返回、抽屉、可拖动的底部面板、消息栏。
> 底层由 Framework7 9 绘制，但应用只使用本包导出的东西，从不直接 import framework7。

## 安装

```bash
pnpm add @tnzi/core @tnzi/mobile vue-router
```

`framework7` / `framework7-vue` 是本包的依赖（锁定 9.3.0），应用不需要也不应该直接依赖它们。
`@iconify/vue`（>=5）是对等依赖，与应用里其他 `@tnzi/*` 包共用同一个图标实例；分段控件的选项图标用它画。
`pinia` 是可选的对等依赖：只有从 `@tnzi/mobile/stores` 引入 store 的应用才需要安装它，只用外壳与组件的应用不需要。

## 最小接线

```ts
// main.ts
import { createApp } from 'vue';
import { createTnziMobile } from '@tnzi/mobile';
import '@tnzi/mobile/style.css';
import App from './App.vue';
import router from './router';

createApp(App)
  .use(router)
  .use(createTnziMobile({ locale: 'zh-CN', router }))
  .mount('#app');
```

```vue
<!-- App.vue -->
<script setup lang="ts">
import { computed } from 'vue';
import { useRoute } from 'vue-router';
import { TMobileApp, TMobilePanel, TMobileView, type MobileRoute } from '@tnzi/mobile';
import { useSession } from './session';

const routes: MobileRoute[] = [
  { path: '/', load: () => import('./pages/Chats.vue'), root: true },
  { path: '/settings', load: () => import('./pages/Settings.vue'), root: true },
  { path: '/chats/:id', load: () => import('./pages/Chat.vue') },
];
const route = useRoute();
const session = useSession();
const active = computed(() => session.signedIn && route.path !== '/login');
</script>

<template>
  <TMobileApp :active="active">
    <TMobilePanel side="left"><DrawerMenu /></TMobilePanel>
    <TMobileView :routes="routes" />
    <!-- 未登录时渲染在外壳之外的普通网页（vue-router 的登录、注册页） -->
    <template #outside><RouterView /></template>
  </TMobileApp>
</template>
```

页面组件（导航栏按钮放在 `#navbar-left` / `#navbar-right`）：

```vue
<!-- pages/Chats.vue：根页面，左边菜单按钮打开抽屉，右边一个图标按钮 -->
<script setup lang="ts">
import { Icon } from '@iconify/vue';
import { TMobilePage, TMobileList, TMobileListItem, TMobileNavbarButton } from '@tnzi/mobile';
</script>

<template>
  <TMobilePage title="Chats" large-title menu-button>
    <template #navbar-right>
      <TMobileNavbarButton label="New chat" @click="startChat">
        <Icon icon="lucide:square-pen" />
      </TMobileNavbarButton>
    </template>
    <TMobileList inset>
      <TMobileListItem v-for="c in chats" :key="c.id" :title="c.title" :link="`/chats/${c.id}`" />
    </TMobileList>
  </TMobilePage>
</template>
```

```vue
<!-- 编辑页：文字按钮，主操作加粗 -->
<TMobilePage title="Edit profile" :back-link="false">
  <template #navbar-left><TMobileNavbarButton text="Cancel" @click="cancel" /></template>
  <template #navbar-right><TMobileNavbarButton text="Save" strong :disabled="!dirty" @click="save" /></template>
  ...
</TMobilePage>
```

导航栏里的按钮一律用 `TMobileNavbarButton`，不要放 `TMobileButton`（那是正文里的普通按钮样式），也不要自己写 `<a class="link icon-only">`（那是引擎的类名）。

`index.html` 的 viewport 需要 `viewport-fit=cover`（安全区才有值）：

```html
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
```

## API 摘要

### 插件 `createTnziMobile(options)`

| 选项 | 默认 | 说明 |
|---|---|---|
| `locale` | `'en-US'` | 内置文案（返回、菜单、取消、确认……）走 `@tnzi/core` 的 `t()`。可给 ref 或 getter（`locale: () => settings.language`），切换后外壳的内置文案随之更新；也可随时调 `setMobileLocale(locale)` |
| `registerComponents` | `true` | 全局注册全部 `TMobile*`；关掉后按需 import，或用同名注册自己的组件 |
| `components` | — | 全应用替换组合组件内部用到的部件（见「替换部件」） |
| `router` | — | vue-router；core 运行时适配器与 app-update 用 |
| `registerAdapters` | `true` | 注册 core 的 UI 适配器（toast / 对话框 / 主题）与运行时适配器 |
| `appUpdate` | 开 | 部署后旧页面的恢复，见 `@tnzi/core/app-update`；`false` 关闭 |
| `backText` | `'previous'` | 返回键显示什么：`previous` 上一页的标题（iOS 的做法；标题未知时只有箭头），`none` 只有箭头。单页可用 `TMobilePage` 的 `backText` 覆盖 |

### 外壳

| 组件 | 要点 |
|---|---|
| `TMobileApp` | 根。props：`active`（false 时渲染 `#outside`）、`theme`（`auto` / `ios` / `md`）、`primaryColor`、`pinViewport`、`keyboardThreshold`、`edgeSwipeGuard`（默认 `false`；在 iOS / iPadOS 上，落在屏幕左右边缘 20px 内、且不在链接 / 按钮 / 输入框上的触摸取消其 `touchstart`，让 Safari 自己的边缘手势不和视图的侧滑返回抢同一根手指；代价是从最边缘开始的滚动不动。WebKit 没有承诺这一点，见坑 1）、`engineOptions`（直传引擎、非稳定；外壳必需的参数不会被它覆盖，例如 `clicks.externalLinks` 会与外壳自己的选择器合并）。事件 `ready` |
| `TMobileView` | 主视图（页面栈）与其上的页面面板（见「页面面板」）。props：`routes`、`router`（默认取应用的 `$router`，`false` 关同步）、`isRoot`、`home`（深链接时没有 `parent` 的页面与页面面板下面的页）、`url`、`swipeBack`、`panelSide`、`historyEntries`（默认 `true`：推入页面加一条浏览器历史、返回一页退一条，浏览器自己的返回（安卓返回键 / 手势、Safari 边缘右滑）回到上一页；`false` 时每次都替换、历史不增长，见坑 1）。事件 `navigated(url)`（主视图或页面面板里的页面变了） |
| `TMobilePanel` | 抽屉。`side`、`effect`（`cover` / `reveal` / `push` / `floating`）、`swipe`、`visibleBreakpoint`、`v-model:opened`、`surface`（`glass` 默认：主题的半透明表面并把后面的页面模糊掉，不会透出后面的文字；`solid`：不透明）。颜色是 `--tnzi-mobile-panel-bg`（未设时 glass 用主题的抽屉色、solid 用页面背景色），模糊程度 `--tnzi-mobile-panel-blur`（默认 24px）；class 钩子 `tnzi-mobile-panel--glass` / `--solid` |
| `TMobilePage` | 页面。`title` / `subtitle` / `largeTitle` / `backLink`（默认：非根页面显示；字符串是固定文字）/ `backText`（返回键文字，见下面「返回键」）、`menuButton`（`true` / `'left'` / `'right'`：没有返回链接和 `#navbar-left` 时，左边放一个打开该侧抽屉的菜单按钮，经 `NavbarButton` 部件渲染）、`pullToRefresh` + `@refresh(done)` 或受控 `refreshing`、`infinite` + `loadingMore` / `hasMore` + `@load-more`、`messages`、`noSwipeBack`、`closeButton`（页面面板的根页面右上角的关闭按钮：默认在那里且没有 `#navbar-right` 时显示，文字默认本地化的「完成」；`false` 不显示，字符串换文字）。事件 `enter` / `reenter` / `leave` / `transition`。插槽 `navbar` / `navbar-left` / `navbar-right` / `fixed` / 默认 |
| `TMobileNavbarButton` | 导航栏按钮。图标按钮：图标放默认插槽（任何图标系统，如 Iconify 的 `<Icon>`），必须给 `label`（`aria-label`），iOS 主题下是玻璃圆钮；文字按钮：`text`（「取消」「保存」），`strong` 加粗表示主操作，图标和 `text` 可同时给。`disabled`、`@click`；`openPanel` / `closePanel`（`true` = 左侧，或 `'left'` / `'right'`）点击时开 / 关抽屉，等同 `useMobileShell().openPanel(side)`。class 钩子 `tnzi-mobile-navbar-button`（`--icon` / `--text` / `--strong`），图标尺寸变量 `--tnzi-mobile-navbar-icon-size`（默认 22px） |
| `TMobileNavbar` | 导航栏。`title` / `subtitle` / `large` / `transparent` / `backLink`（`true` 只有箭头，字符串是箭头旁的文字）/ `outline`，插槽 `left` / `right` / `title` / `title-large` / 默认（栏下方一行），事件 `back`。标题、副标题或两侧按钮变了（标题晚到、`v-if` 的按钮后出现）会重新排版让标题居中；两侧没有内容时不占位也不画玻璃底 |

路由 `MobileRoute`：`{ path, name?, component? | load?, root?, props?, parent?, sheet?, title? }`。`path` 的参数写法与 vue-router 相同：`:id` 一段，`:id(\\d+)` 按正则匹配一段，`:id?` 可省略，`:parts+` / `:parts*` 一段或多段，`:path(.*)` 是余下的整个地址（含 `/`，`/library/drive/:path(.*)` 匹配 `/library/drive/a/b`，`path` 为 `a/b`）。懒加载页面用 `load: () => import(...)`
（原因见坑 2）；`root: true` 标记开启一个栈的页面（tab、首页）。`props` 与 vue-router 相同：`true` 把路由参数作为 props 传给页面组件，
对象是固定 props，函数按本页的路由算出 props：

```ts
const routes: MobileRoute[] = [
  // 同一个页面组件服务多个根地址
  { path: '/overview', load: () => import('./SectionPage.vue'), root: true, props: { section: 'overview' } },
  { path: '/automations', load: () => import('./SectionPage.vue'), root: true, props: { section: 'automations' } },
  { path: '/chats/:id', load: () => import('./Chat.vue'), props: route => ({ id: Number(route.params.id), q: route.query.q }) },
];
```

`parent`：这个页面下面应该是哪一页。直接打开推入页的地址（刷新、通知里的链接）时，视图按 `parent` 往上把整条栈建起来，
返回键与侧滑返回回到它自己的列表，而不是首页。可以是字符串，也可以是本页路由（`params` / `query`）的函数，函数返回
`undefined` 表示没有。沿父页面的 `parent` 一直往上，到根页面（`root`）为止；链条停在非根页面时，下面再垫 `TMobileView` 的 `home`。
没有 `parent` 的推入页仍然垫在 `home` 上。

```ts
const routes: MobileRoute[] = [
  { path: '/', load: () => import('./Chats.vue'), root: true },
  { path: '/books', load: () => import('./Books.vue'), root: true },
  { path: '/books/overview', load: () => import('./Overview.vue'), parent: '/books' },
  { path: '/books/:book/entries/:entry', load: () => import('./Entry.vue'), parent: r => `/books/${r.params.book}` },
  { path: '/connectors', load: () => import('./Connectors.vue') },
  { path: '/connectors/:id', load: () => import('./Connector.vue'), parent: '/connectors' }, // 栈：/ → /connectors → /connectors/github
];
```

只对打开应用时（以及 vue-router 第一次导航落定时）的地址生效；应用运行中 `router.push` 到一个推入页，仍然推在当前页上面。

`sheet`：见下面「页面面板」。

### 返回键

返回键显示**栈里下面那一页的标题**（「‹ 设置」），和 iOS 一样：同一页从两条路径进入，各自写对的上一页，不用每页写死返回文字。
标题来自那一页 `TMobilePage` 的 `title`；那一页从没渲染过（深链接按 `parent` 垫在下面的页）时取它路由的 `title`
（字符串或本页路由的函数），都没有时只显示箭头。过长的标题以省略号收尾（`--tnzi-mobile-back-text-max-width`，默认 30vw）。

- 全应用只要箭头：`createTnziMobile({ backText: 'none' })`；单页：`<TMobilePage back-text="none">`。
- 固定文字：`<TMobilePage back-link="取消">`，优先于上面两者。

```ts
const routes: MobileRoute[] = [
  { path: '/settings', load: () => import('./Settings.vue'), root: true, title: '设置' },
  { path: '/settings/privacy', load: () => import('./Privacy.vue'), parent: '/settings' },
];
```

### 根页面的大标题

抽屉应用的根页面用大标题，搜索栏放在内容最前面：

```vue
<TMobilePage title="收件箱" large-title menu-button pull-to-refresh @refresh="reload">
  <TMobileSearchbar v-model="query" />
  <TMobileList inset>...</TMobileList>
</TMobilePage>
```

大标题、菜单按钮、下拉刷新、搜索栏同时存在时由浏览器测试验证（`__tests__/browser/page-pieces.browser.test.ts`）：大标题在菜单按钮下方、
搜索栏在大标题下方、下拉触发 `refresh`、滚动后大标题收进导航栏。页面给了自己的 `#navbar` 插槽时 `large-title` 不起作用（大标题属于默认导航栏）。

### 页面面板（自带导航栈的 sheet）

iOS 应用（ChatGPT、Claude）的「设置」是一个从底部滑上来盖住当前页的页面面板：后面的页面缩小下沉，面板里的页面照常推入、
返回、边缘侧滑返回，下滑或点「完成」关掉，回到原来那一页。给路由加同一个 `sheet` 名字，它们就以这种方式呈现：

```ts
const routes: MobileRoute[] = [
  { path: '/', load: () => import('./Chats.vue'), root: true },
  { path: '/settings', load: () => import('./Settings.vue'), sheet: 'settings' },
  { path: '/settings/profile', load: () => import('./Profile.vue'), sheet: 'settings', parent: '/settings' },
  { path: '/settings/profile/avatar', load: () => import('./Avatar.vue'), sheet: 'settings', parent: '/settings/profile' },
];
```

- 导航到组里的任一地址（链接、`router.push`、`useMobileShell().navigate`）而这个面板没开：面板打开，**那一页是面板的根**。
- 面板开着时导航到同组的地址：在面板里推入（是面板里上一页就返回）。
- 导航到组外的地址：面板关上，主视图照常导航（主视图已经在那一页时什么都不用做）。另一个组的地址：换成那个组的面板。
- 关闭：下滑、根页面导航栏右边的「完成」（`TMobilePage` 自动放，`closeButton` 控制）、在根页面上返回，或自己调
  `useMobileView()?.close?.()`。关上后地址回到下面那一页。
- 地址与 vue-router 同步，和主视图一样：面板里推入、返回、关闭都会 `router.replace`；vue-router 自己去了组里或组外的地址，面板跟着开、推、关。
- 深链接到组里的地址：主视图显示 `home`，面板在上面打开，面板里按 `parent`（只取同组的）把栈建好。
- 面板里的页面用 `useMobileView()` 拿到 `{ presentation: 'sheet', isRoot, close }`；主视图里是 `{ presentation: 'main', isRoot }`。
- 面板开着时抽屉的滑动关闭，左边缘只归面板里的侧滑返回。

### 组件

| 组件 | 要点 |
|---|---|
| `TMobileList` | `title` / `footer` / `tip`（组标题旁的 ⓘ，点开弹层显示这段说明）/ `inset` / `strong` / `dividers` / `mediaList` / `collapsible`（组标题变成带箭头的按钮，点一下收起或展开这组的行与说明，`v-model:collapsed`，默认展开；要有 `title`）；默认插槽放行，或 `items` + `itemKey` 自动渲染（`#item="{ item, index }"` 自绘一行，`@item-click`）。`sortable`：每行右边出现拖动把手，拖完发 `reorder({ from, to })`（行的序号）；列表自己不挪行，把这次移动应用到你的数组上（`moveItem(rows, from, to)` 返回重排后的新数组），行就跟着变。单行 `TMobileListItem :sortable="false"` 不参与。放在 `TMobileSheet` 里也能拖；一行的左滑按钮露出时把手让开 |
| `TMobileListItem` | `title` / `subtitle` / `text` / `header` / `footer` / `after` / `tip`（标题后的 ⓘ，点它不会点到这一行；行尾的 `after` 或开关仍与没有 ⓘ 的行对齐，标题太长时在 ⓘ 前省略）/ `badge`（`badgeTone`：`accent` / `danger` / `neutral`，颜色 `--tnzi-mobile-badge-<tone>-bg` / `-text`；`quiet` 是不重要的计数：只有数字、行尾的浅色、没有底色胶囊，颜色 `--tnzi-mobile-badge-quiet-text`；`badgeColor` 是引擎色名，有 `badgeTone` 时不用）/ `link`（`true` 可点并有箭头，字符串则在视图里导航）/ `selected` / `disabled`；同名插槽 + `media`；左滑操作放 `#actions-right` / `#actions-left`；事件 `click` / `swipe-opened` / `swipe-closed` / `deleted` |
| `TMobileSwipeAction` | 左滑露出的按钮：`text` / `color` / `overswipe` / `close` / `confirm` / `delete`。`color` 是引擎色名（`red`、`orange`、`blue`……），或引擎没有的分类色 `gray` / `mint` / `cyan` / `indigo` / `brown`（随明暗变化；`gray` 用更深的 `--tnzi-mobile-swipe-gray`，白字在深色模式下也看得清）；直接指定用 `--tnzi-mobile-swipe-action-bg` / `-text` |
| `TMobileInput` | 列表里的输入行，`v-model`、`label` / `type`（含 `textarea`）/ `placeholder` / `clearButton` / `errorMessage` / `info` ……；`class` / `style` / 事件监听落在行上，其余属性（`maxlength`、`autocapitalize`、`spellcheck`、`inputmode`、`enterkeyhint`、`autocomplete`、`data-*`、`aria-*`）落在输入框本身。值的写法同 Vue：`null` / `undefined` 去掉属性，`false` 只在布尔属性（`required`、`readonly`……）上去掉，别的写成 `"false"`（`:spellcheck="false"`、`:aria-invalid="false"`） |
| `TMobileSelect` | 选择行（iOS 滚轮），`v-model` 是选项的 `value`（数字原样回来），`options: MobileSelectOption[]` |
| `TMobileToggle` | 开关，`v-model`；`label` 是开关的无障碍名称（行标题不算它的名字）。`class` / `style` / 事件监听落在开关上，其余属性（`aria-*`、`data-*`、`id`）落在里面的复选框上 |
| `TMobileSegmented` | 分段控件，`v-model`、`options`（`icon` 是 iconify 名，画在文字前，16 px、间隔 5 px，可用 `--tnzi-mobile-segmented-icon-size` / `--tnzi-mobile-segmented-icon-gap` 调；`dot: true` 在这一段右上角画提示点，颜色 `--tnzi-mobile-segmented-dot`，默认红）、`label`（整组的读屏名）、`strong` / `round`，`#option` 插槽（自绘的角标要放在段内，段外的部分被裁掉）。整组是 `role="group"`，每段是带 `aria-pressed` 的按钮 |
| `TMobileChips` | 横向滚动的一排筛选胶囊（iOS 样式：新闻列表上方的话题、订单列表上方的状态）。`options: MobileChipOption[]`（`label`、`value`、`count` 标签后面较淡的数字、`color` 标签前的色块：分类色名或任意 CSS 颜色、`disabled`）、插槽 `#leading="{ option, chosen }"` 替换色块、`label`（整排的名字，读屏用）、`v-model`（单选是值；`multiple` 时是值的数组，每个胶囊切换）、`inset`（首尾留白，对齐页面边距，默认 16）。每个胶囊是带 `aria-pressed` 的按钮。整排不换行，放不下就在手指下横向滚动（不显示滚动条）；在它上面竖着滑照常滚动页面（只用浏览器自己的横向滚动，不挂触摸处理）；选中的胶囊在视野外时滚进来，只滚这一排。胶囊 32px 高，上下各有 6px 不可见的触控区（合计 44px）。选中的是强调色，其余是灰底；class 钩子 `--tnzi-mobile-chip-bg`、`--tnzi-mobile-chip-text`、`--tnzi-mobile-chip-active-bg`、`--tnzi-mobile-chip-active-text` |
| `TMobileSwatchPicker` | 选颜色（与 `@tnzi/ui-ai` 的 `TSwatchPicker` 对应）。`v-model` 是选中项的 `value`；`options: MobileSwatchOption[]`（`value`、`label` 读屏名、`color`、`checkColor` 勾的颜色、`disabled`），不给时是全部分类色（`value` 为色名、名称按语言）；`label`、`disabled`。是一组单选（`radiogroup`），方向键 / Home / End 移动；每个色块 30px 圆，触控区 44px，选中有外圈和勾。`custom` 在最后加一格「自定义颜色」（彩虹圈，名称默认本地化，`customLabel` 换），点开系统取色器，`v-model` 变成取到的颜色（`#rrggbb`）；`v-model` 不是任何选项的值时显示在这一格里并选中 |
| `TMobileDateTimeRow` | 列表里的日期 / 时间行（iOS 日历的「开始」行）：左边 `title`，右边一个或两个胶囊，点胶囊打开系统自己的日期或时间选择器。`type`：`date`（`v-model` 为 `YYYY-MM-DD`）/ `time`（`HH:mm`）/ `datetime`（`YYYY-MM-DDTHH:mm`，本地时间、不带时区，两个胶囊；先选其中一半时另一半用今天或 `defaultTime`，默认 `09:00`）；`min` / `max` 与值同格式；`clearable` 加清空按钮；`disabled`。空值显示「无」。只要日期不要时间就是默认的 `type="date"`。胶囊底色 `--tnzi-mobile-datetime-pill-bg` |
| `TMobileModelPicker` | 选 AI 模型与思考强度，与 `@tnzi/ui-ai` 的 `TModelPicker` 同一套选项与规则。`models`（`MobileModelOption[]`，即 `@tnzi/core/services/ai` 的 `ModelChoiceOption`：`id`、`displayName`、`description`、`efforts`、`defaultEffort`）、`v-model`（模型 id）、`v-model:effort`、`variant`（`row` 列表行，默认，放进 `TMobileList`，插槽 `#media` 是行首图标，与带图标的相邻行对齐；`chip` 胶囊）、`defaultModelLabel` / `defaultModelId`（模型列表最前面的默认项，代表 `null`）、`effortDefault`（档位列表最前面的「Model default」，代表 `null`；字符串替换文字）、`label`、`disabled`。触发处写「模型 · 档位」（没选档位、选了模型默认或模型不提供档位时只写模型）。点开是底部面板：第一层是模型（每行 44px、描述一行、当前项打勾），下面单独一组一行「Thinking effort」显示当前档位；点它进入第二层档位列表（返回按钮回到模型），名称旁标出默认档，下面一行写这一档做什么。模型提供至少一档就有档位行（`offersEffortChoice`）。只有一个模型、没有默认模型项时直接打开档位层。选中即关闭；选默认项发 `null`。`row` 的面板渲染在这一行自己的 `<li>` 里，列表的子元素只有行，最后一行不多画分隔线 |
| `TMobileButton` | 正文里的按钮。`variant`：`primary`（强调色填充，一页一个主操作）/ `secondary`（浅色底、强调色字）/ `danger`（红色填充）；`size`：`small` 32px / `medium` 44px（给了 `variant` 时的默认）/ `large` 50px，`small` 外面包一层 44×44 的触控区（`tnzi-mobile-button-target`，点它的空白也算点按钮，`class` 落在这一层上）；`block` 占满整行；`loading` / `disabled` / `type`。颜色 `--tnzi-mobile-button-{primary,secondary,danger}-{bg,text,pressed-bg}`，高度 `--tnzi-mobile-button-height` / `-small-height` / `-large-height`。不给 `variant` 与 `size` 时是原来的普通按钮，旧开关 `fill` / `tonal` / `outline` / `round` / `large` / `small` / `color` 仍可用 |
| `TMobileEmptyState` | 页面或列表没有内容时：`#icon`（任何图标，48px、次要文字色）或 `#image`（插图原样）、`title`、`description`、`actionText` + `@action`（`secondary` 按钮）或 `#actions`；默认撑满页面高度并居中，`compact` 是内容中的一块。class 钩子 `tnzi-mobile-empty-state`（`__icon` / `__image` / `__title` / `__description` / `__actions`） |
| `TMobileProgress` | 细进度条（iOS 进度条样式，用量、配额、完成度）：`value`（百分比，夹在 0..100，超出上限画满）、`tone`（`accent` 默认 / `warning` 接近上限 / `danger` 到了上限，取状态色）、`thickness`（px，默认 4）、`label`（读屏名，给了是 `progressbar`，不给是装饰、对读屏隐藏）。宽度随容器。轨道是 `--tnzi-mobile-fill`；class 钩子 `--tnzi-mobile-progress-track` / `--tnzi-mobile-progress-fill` |
| `TMobilePageState` | 读数据的页面的内容：`loading`（转圈）、`error`（`Error`、消息或 `true`：标题「加载失败」、下面是错误消息、有 `@retry` 时有「重试」按钮）、`notFound`（「找不到」）、否则默认插槽。`@retry` 的处理函数返回 Promise 时（`@retry="load"`，`load` 是 async），从点「重试」到这个 Promise 结束一直显示加载中，期间不管 `loading` 和 `error` 是什么，应用不必先手动清掉错误；处理函数不返回 Promise 时按 props 显示。按这个顺序取第一个成立的；刷新时内容已在就别传 `loading`（`loading && !item`）。`errorTitle` / `errorText` / `retryText` / `notFoundTitle` / `notFoundText`、`compact`；插槽 `loading`、`error`（`{ error, message, retry }`）、`not-found`、`error-icon`、`not-found-icon` |
| `TMobileInfoTip` | ⓘ：点开弹层显示补充说明（`text` 或默认插槽），`label` 是按钮的读屏名（默认本地化的「更多信息」）。图标 20px、触控区 44×44，点它不会点到所在的行或链接。颜色 `--tnzi-mobile-info-tip-color`（默认次要文字色），弹层 `--tnzi-mobile-popover-bg` / `-radius`。补充说明放这里，不要常驻在列表下面 |
| `TMobileSearchbar` | iOS 搜索栏：圆角输入框带放大镜与清除按钮，使用时右边滑出「取消」（清空、收起键盘、发 `cancel`）。`v-model`、`placeholder`（默认本地化的「搜索」）、`cancel`（默认 true）/ `cancelText`、`clearButton`；事件 `search(text)`（键盘的搜索键）/ `cancel` / `focus` / `blur`；暴露 `focus()`。放在 `TMobilePage` 内容的最前面，就在（大）标题下面、随页面滚动，和 iOS 设置一样。过滤由应用做，它不会自己隐藏行 |
| `TMobileSheet` | 底部面板：`v-model:opened`、`height`、`breakpoints`、`backdropBreakpoint`、`swipeToClose`、`handle`、`push`（打开时后面的页面缩小下沉，iOS 效果）/ `pushBreakpoint`；顶栏（见下面「面板顶栏」）`title`、`cancelText`、`cancelDisabled`（取消按钮不能点，面板也不能被手势或遮罩关掉）、`confirmText`、`confirmDisabled`、`confirmLoading`、`closeText`、`closeSide`、插槽 `bar-left` / `bar-right`，事件 `cancel` / `confirm` / `close`；插槽 `header`（把手下面、不随正文滚动；头部与正文一起占满面板高度，正文滚动）/ 默认；事件 `breakpoint` / `closed`。触摸时：正文还能滚就滚正文，正文在顶端时下拉移动（关闭）面板，头部与把手始终拖动面板；有停靠点时只在最高一档（或全开）滚正文，低档上拉正文把面板升到下一档。高度与停靠点见下。要在面板里推入页面，用「页面面板」 |
| `TMobileSheetBar` | 面板顶栏，`TMobileSheet` 给了顶栏属性时自己渲染；自己画头部时单独用（放在面板里，取消与完成会关掉所在的面板，`useMobileSheet()`）。props 同上，插槽 `left` / `title` / `right` |
| `TMobileActions` | 操作表：`v-model:opened`、`groups: MobileAction[][]`、`@select`；或默认插槽自绘 |
| `TMobileMessagebar` | 消息栏：`v-model`、`placeholder` / `disabled` / `maxHeight` / `clearOnSend` / `allowEmpty`，`@send(text)`；插槽 `start` / `end` / `above`（附件、回复预览；画在消息栏滚动边缘的模糊与渐变之上，不被它们盖住）。放在 `TMobilePage` 的 `#fixed` |
| `TMobileMessages` | 消息区域容器，默认插槽放你自己的消息组件；`newestFirst` / `scrollOnEdge`。页面设 `messages`。加了消息、读者在最新一端时滑到最新一条（约 300ms，读者手指或滚轮一碰就停）。页面自己定位时（打开到某一轮）：`ref` 上的 `reveal(el 或列表内的选择器, { block: 'start' \| 'center' \| 'end', offset, animate })` 把那一条滚进视野、停下正在进行的滑动，并在读者滚回最新一端之前不再跟随（`reveal` 自己落在最新一端不算）；或者在页面加载、定位期间设 `follow = false`（或 `suspend()`），之后再打开（`resume({ scroll })`）。另有 `scrollToNewest({ animate })`、`scrollToLatest()`（滑到最新一条并恢复跟随）、`following`、`mode`（`follow` / `untilEdge` / `paused`）、`atEnd`、`distanceFromEnd`（离最新一端的像素），事件 `at-end-change(atEnd)`。跟随看的是内容高度，不只是新增的子元素：回复在最后一条消息里流式变长、图片加载完、消息外面包了几层自己的元素、键盘弹出让区域变矮，读者在最新一端时都保持在最新一行；读者往上翻着看时从不被拉下去：在哪看的是滚动位置本身，脚本 `scrollTo` 往上、同一帧里内容又变长也不跟；滑动途中任何不是它自己造成的滚动（手指、滚轮、键盘、滚动条、脚本）都让它停下。列表里自己的按钮、徽标标上 `data-tnzi-follow-ignore`，它们的变化不算内容。`latestButton` 在读者离开最新一端超过 `latestThreshold`（默认 80px）时，在最新一端浮一个圆形「回到最新」按钮（名称默认本地化，`latestLabel` 换；插槽 `#latest="{ distance, scrollToLatest }"` 换成自己的）。定位按布局位置算，刚出现、还在滑入动画里的消息也落在对的位置。逻辑在 headless `createMessageFollow`，自己画消息区域时可直接用 |
| `TMobilePreloader` / `TMobileSheetHandle` / `TMobileSendButton` / `TMobileActionsButton` | 内置部件，也可单独用 |

### 组合式函数（`@tnzi/mobile` 或 `@tnzi/mobile/headless`）

| 函数 | 用途 |
|---|---|
| `useMobileShell()` | `navigate(url, { root?, animate? })` / `back()` / `openPanel(side)` / `closePanel(side)` / `ready` / `keyboardOpen`。`navigate` 到页面面板组的地址会打开面板；页面面板开着时 `back()` 在面板里返回 |
| `useMobileView()` | 所在视图：`isRoot(path)`、`presentation`（`main` / `sheet`）、`close()`（只在页面面板里） |
| `useMobileRoute()` | 本页自己的路由（`url` / `path` / `params` / `query`），栈上别的页面推入后也不变；是响应式的，跟随 `useMobilePageQuery` 的改动 |
| `useMobilePageQuery()` | 原地改本页地址的查询参数：`query`（计算属性）、`setQuery(patch)`（合并，`null` / `undefined` 删除该键）。页面不重新进入（不重载、无转场、不触发 `onPageReenter`），视图历史、地址栏与 vue-router 的 `useRoute()` 跟上，上面推入的页面返回时也回到同一个选择。只有栈顶的页面能改，否则返回 `false`。路由的 `props` 不会重算，从 `query` 读。分段控件、筛选条件写进地址用它；`router.replace` 换查询会重新显示（根页面）或推入页面 |
| `onPageEnter` / `onPageReenter` / `onPageLeave` | 页面生命周期，见坑 8 |
| `usePageSnapshot(source, { clone? })` | 每页持有自己的快照，见坑 9 |
| `usePageScroll()` | 本页的滚动区域：`element`、`scrollToTop` / `scrollToBottom`、`scrollIntoTop(el, { offset })`（把某条消息滚到可见区域顶部）、`keepPosition(fn)`（在上方插入更早的内容时保持读者看到的位置）、`onReachTop` / `onReachBottom`（每到达一次触发一次）。页面组件自己的 `setup` 里也能用；`TMobilePage` 也暴露 `scrollElement()` |
| `usePinnedViewport(el, enabled, { keyboardThreshold })` | 把元素钉在可见区域上，返回 `keyboardOpen`，见坑 6；`createFullHeightTracker()` 是它按宽度记完整高度的那部分；`isTextEntryElement(el)` 判断一个获得焦点的元素会不会弹出键盘 |
| `createRouterSync` / `connectRouterSync` / `matchRootPaths` / `viewMoveOf` / `traversalOf` | 两套路由的地址同步逻辑与浏览器历史，见坑 1 |
| `installEdgeSwipeGuard(document, { edge?, applies? })` / `useEdgeSwipeGuard(enabled)` / `hasBrowserEdgeSwipe()` | `TMobileApp` 的 `edgeSwipeGuard` 背后的逻辑：在屏幕边缘取消 `touchstart`，自己的外壳根也能用 |
| `sameMobileUrl(a, b)` / `canonicalMobileUrl(url)` / `decodeMobilePath(path)` | 地址比较：路径逐段解码、查询参数按 `URLSearchParams` 解析（`+` 是空格）并按名字排序后比较，见坑 1 |
| `createNavigationGate(host)` | 一个视图同一时间只跑一次导航，见坑 13 |
| `createMobileStacks({ routes, main, presenter })` | 主视图与页面面板合成一个「当前位置」：地址该去哪个栈、何时开关面板 |
| `matchMobileRoute` / `parentOf` / `mobileParentChain` / `sheetGroupOf` | 地址匹配路由、`parent` 链、所属面板组 |
| `moveItem(items, from, to)` | 返回把一项挪到新位置的数组副本（配合 `TMobileList` 的 `reorder`） |
| `panelSwipeEnabled({ root, historyLength })` | 左边缘归属，见坑 7 |
| `providePageLifecycle` / `usePageLifecycle` / `createPageLifecycle` | 自己写页面组件时喂生命周期 |
| `useLoginForm` / `useRegisterForm` / `usePasswordReset` / `useDynamicForm` / `useDataList` / `useSwipeCell` / `useMobileViewport` | 与组件库无关的表单、列表、视口逻辑（自绘登录页等） |

### 适配器与 store

- `createMobileUiAdapter()`：`message`（toast）、`dialog`（alert / confirm / prompt）、`theme`；插件默认注册。外壳还没建起来时（登录页），toast 用一个普通元素、对话框用浏览器自带的，确认框从不自作主张地回答「是」。
- 页面怎么发提示、怎么确认，见下面「提示与对话框」。
- `createMobileThemeAdapter()`：深浅色就是 `<html>` 上的 `dark` 类。
- `createMobileRuntimeAdapter({ router })`：vue-router + localStorage。
- `@tnzi/mobile/stores`（`useAuthStore` / `useUserStore` / `useAppStore`）：只从这个子路径导出，根入口不导出，所以只用外壳的应用不需要 Pinia。见 Known Issues。

### 提示与对话框

保持 `registerAdapters` 为默认的 `true`，页面里用 `@tnzi/core/adapters` 的 `useMessage()` 与 `useDialog()`：toast 与 alert / confirm / prompt 都由外壳画，在 sheet、popup 之上。toast 的文字总是按纯文本显示。

toast 可以带一个按钮、显示期间还能改：`openMessage(text, { type, duration, action })`（`@tnzi/core/adapters`）返回 `{ update(text, { type?, duration? }), close() }`。`action: { label, onClick }` 在 toast 里加一个按钮（「撤销」「恢复」），按下运行 `onClick` 并关闭 toast；带按钮的 toast 默认停 5 秒。`update` 原地换文字，`type` 换种类（`loading` 变成 `success` 后按新的时长关闭），`duration` 从此刻重新计时。`useMessage().success(text, { action })` 也能带按钮，只是拿不到句柄。

```ts
import { openMessage } from '@tnzi/core/adapters';

const toast = openMessage('已删除', { type: 'success', action: { label: '撤销', onClick: restore } });
const upload = openMessage('上传中 0 / 10', { type: 'loading' });
upload.update('上传中 3 / 10');
upload.update('已上传', { type: 'success' });
```
改名之类要带初值的输入用 `useDialog().prompt('重命名', { defaultValue: item.name, placeholder })`，不要用 `window.prompt`；`confirm` 的 `type: 'warning' | 'error'` 把确认按钮画成红色。

`registerAdapters: false` 时 core 的适配器还是默认的那一套：`useMessage()` 只写到控制台，`useDialog()` 用浏览器自带的 `alert` / `confirm` / `prompt`。受影响的不只是页面自己的调用，还有 core 内部的调用，例如 HTTP 错误中间件给出的错误提示，此时用户看不到。

**与 `@tnzi/ui-ai` 同时使用**

- `@tnzi/ui-ai` 的组件从不调用 `useMessage()` / `useDialog()`，用的是它自己的 `useToast()` 与 `useConfirm()`，由它的 `TToastHost` 与 `TConfirmHost` 画（`TChatApp` 自带两者，别的外壳要各挂一个）。`registerAdapters` 开或关都不影响它们，没挂宿主时它们的提示不显示。
- 所以开着 `registerAdapters` 的同一页面里有两套：页面与 core 的调用走外壳，ui-ai 组件走 ui-ai 的宿主。两套互不接管，同时出现时外壳的 toast 在屏幕中间，ui-ai 的在顶部。
- 推荐配置：`registerAdapters: true`；页面自己的代码只用 `useMessage()` / `useDialog()`；页面里还有 ui-ai 组件时在应用根部挂一个 `TToastHost` 和一个 `TConfirmHost`，供那些组件用。
- **冲突：层级。** ui-ai 的对话框、弹层与 toast 默认 z-index 是 1000 / 2000 / 3000，外壳的 sheet 与 popup 是 12500 起，所以在 `TMobileSheet` 或页面面板里打开的 ui-ai 确认框、toast 会被挡在面板后面。两包并存时把 ui-ai 的层级抬到外壳的面板之上、外壳的对话框之下：

  ```css
  /* html:root 比 ui-ai 在 :root 上的声明优先，与样式表的先后无关 */
  html:root {
    --tnzi-ai-z-dialog: 13000;
    --tnzi-ai-z-popover: 13100;
    --tnzi-ai-z-toast: 13200;
    --tnzi-ai-z-tooltip: 13300;
  }
  ```

  外壳的对话框（13500）与 toast（20000）仍在最上面。
- 深浅色不冲突：两包都读写 `<html>` 上的同一个 `dark` 类。

### 主题（`@tnzi/mobile/theme`）

`MOBILE_THEME_TOKENS`（`{ name, description }`，不含引擎的变量名）、`mobileThemeStyle(tokens)`、`MOBILE_APP_CLASS`、`NATIVE_ISLAND_CLASS`；
设计变量 `MOBILE_TEXT_STYLES`、`MOBILE_CATEGORY_COLORS`、`MOBILE_SHADOWS`、`MOBILE_SCRIM`、`MOBILE_ON_COLOR`、`mobileOnCategoryColor(name | index)`、`mobileTextSize(style)`、`mobileCategoryColor(name | index)`、`mobileShadow(height)`、`MOBILE_STATUS_COLORS`、`mobileStatusColor(status, 'fill' | 'text')`（见「设计变量」）。

## 四种自定义方式

### 1. 样式：主题变量与 class 钩子

所有可调的东西是一层 `--tnzi-mobile-*` 变量，映射到引擎的变量上；没设的保持引擎在当前主题（iOS / Material、深 / 浅）下的原值。

```css
:root {
  --tnzi-mobile-primary: #0a7d5a;
  --tnzi-mobile-primary-rgb: 10, 125, 90;
  --tnzi-mobile-page-bg: #f4f6f5;
  --tnzi-mobile-list-radius: 16px;
}
.dark {
  --tnzi-mobile-page-bg: #0c0f0e;
}
```

| 变量 | 作用 |
|---|---|
| `primary` / `primary-rgb` | 强调色（及其 `r, g, b` 三元组，用于半透明与水波纹） |
| `text` / `font-family` / `font-size` | 正文 |
| `page-bg` | 页面背景 |
| `bars-bg` / `bars-text` / `bars-border` | 导航栏、工具栏 |
| `list-bg` / `list-border` / `list-radius` / `list-title` / `list-after` / `block-title` | 列表 |
| `button-radius` | 按钮圆角 |
| `sheet-bg` / `sheet-radius` / `dialog-bg` | 浮层 |
| `panel-bg` | 抽屉背景（见 `TMobilePanel` 的 `surface`） |
| `glass-bg` / `glass-shadow` | iOS Liquid Glass 表面 |
| `list-row-height` / `list-padding-x` / `list-padding-y` / `list-inset-margin` / `list-margin-y` | 列表行高、行内边距、圆角列表的左右边距、列表上下间距 |
| `list-subtitle-size` / `list-text-size` / `list-after-size` / `list-footer-size` / `block-title-size` | 列表各部分与分组标题的字号 |
| `segmented-bg` / `segmented-active-bg` | 分段控件的底与选中段 |
| `searchbar-bg` / `searchbar-height` / `searchbar-radius` | 搜索框 |
| `dialog-radius` / `popover-bg` / `popover-radius` | 对话框与弹层（`TMobileInfoTip`） |
| `messagebar-bg` / `messagebar-border` / `messagebar-link` | 消息栏的底、上沿细线、按钮与链接 |
| `messagebar-input-bg` / `messagebar-input-text` / `messagebar-input-placeholder` / `messagebar-input-border` / `messagebar-input-radius` | 消息栏输入框（`border` 是完整的 `border` 值） |
| `toggle-on-bg` / `toggle-off-bg` / `toggle-off-border` / `toggle-on-knob` / `toggle-off-knob` | 开关的轨道（开时边框跟随 `toggle-on-bg`）与圆钮 |
| `panel-scrim` | 抽屉打开时后面的遮罩 |

- 强调色要连同深浅层次一起换，用 `TMobileApp` 的 `primaryColor`（或主题适配器的 `setPrimaryColor`），引擎会派生全部色阶；CSS 变量只换颜色本身与三元组。
- 变量在外壳根（`.tnzi-mobile-app`）上映射，所以设在根或其祖先上；只想让某个子树换一套值，给那个元素加 `tnzi-mobile-theme` 类，映射会在那里重新计算。
- 也可以从代码给：`<TMobileApp :style="mobileThemeStyle({ primary: '#0a7d5a' })">`。
- 每个组件根元素都有稳定的 class 钩子（`tnzi-mobile-page`、`tnzi-mobile-navbar-button`、`tnzi-mobile-list`、`tnzi-mobile-list-item`、`tnzi-mobile-sheet`、`tnzi-mobile-messagebar`……），`class` / `style` / 其他属性透传到根元素；本包样式里没有 `!important`，消费方一条同等或更具体的规则即可覆盖。
- 深浅色跟随 `<html>` 的 `dark` 类，不管它是谁写的（`@tnzi/ui` 的主题上下文、本包的主题适配器、应用自己）。

#### 设计变量

不映射引擎、组件与应用直接读的一组变量（声明在 `:where(:root)` 与 `:where(.dark)`，不占优先级，应用在 `:root` 或 `.dark` 上写同名变量即覆盖）：

| 变量 | 值 |
|---|---|
| `--tnzi-mobile-font-{large-title,title1,title2,title3,headline,body,callout,subheadline,footnote,caption1,caption2}` | 34 / 28 / 22 / 20 / 17 / 17 / 16 / 15 / 13 / 12 / 11 px（iOS 的文字样式） |
| `--tnzi-mobile-text-secondary` / `--tnzi-mobile-text-tertiary` / `--tnzi-mobile-fill` | 次要、再次要的文字色与浅灰填充，明暗各一 |
| `--tnzi-mobile-input-label` | iOS 主题下 `TMobileInput` / `TMobileSelect` 标签的颜色：浅色跟随 `--tnzi-mobile-text`（默认黑），深色为白 |
| `--tnzi-mobile-color-{red,orange,yellow,green,mint,teal,cyan,blue,indigo,purple,pink,brown,gray}` | 分类色（文件类型、账目分类、邮件标签），明暗各一 |
| `--tnzi-mobile-{success,warning,danger}` / `--tnzi-mobile-{success,warning,danger}-text` | 状态色：前者是填充（进度条、圆点、徽标），即分类色绿 / 橙 / 红；`-text` 是这一状态的文字色，在页面与列表底上 4.5:1 以上，明暗各一 |
| `--tnzi-mobile-shadow-{raised,floating,overlay}` | 阴影三档：`raised` 卡片、抬起的胶囊；`floating` 浮动按钮、拖动中的行；`overlay` 应用自己的菜单与弹层。深色模式更重 |
| `--tnzi-mobile-scrim` | 模态浮层（对话框、底部面板、弹窗、弹层、操作表）后面的遮罩，默认 `rgba(0, 0, 0, 0.4)`；应用自己的遮罩也读它。抽屉的遮罩是主题令牌 `panel-scrim` |
| `--tnzi-mobile-on-color` | 强调色或其他饱和色块上的文字与图标（填充按钮、徽标、着色头像），默认 `#fff` |
| `--tnzi-mobile-on-color-{red,orange,yellow,green,mint,teal,cyan,blue,indigo,purple,pink,brown,gray}` | 这一种分类色上的文字与图标：白色或深色墨（`--tnzi-mobile-on-color-ink`），按明暗分别取看得清（3:1 以上）的那个。选色格子上的勾、着色的左滑按钮都用它 |
| `--tnzi-mobile-swipe-gray` | 灰色左滑按钮的底色，比分类灰深，白字对比度 5:1 以上 |

代码里：`mobileTextSize('footnote')` → `var(--tnzi-mobile-font-footnote)`；`mobileShadow('floating')` → `var(--tnzi-mobile-shadow-floating)`；`MOBILE_SCRIM`；`mobileOnCategoryColor('yellow')` → `var(--tnzi-mobile-on-color-yellow)`、`MOBILE_ON_COLOR`；`mobileCategoryColor('green')` 或 `mobileCategoryColor(index)`（按序号循环分配，同一序号永远同一色）；`mobileStatusColor('warning')` → `var(--tnzi-mobile-warning)`、`mobileStatusColor('danger', 'text')` → `var(--tnzi-mobile-danger-text)`。

### 2. 结构：插槽

每个可见部分都有插槽：页面的 `navbar` / `navbar-left` / `navbar-right`（放 `TMobileNavbarButton`）/ `fixed`，导航栏按钮的默认插槽（图标），导航栏的 `left` / `right` / `title` / `title-large`，列表项的 `media` / `title` / `subtitle` / `text` / `header` / `footer` / `after` / `actions-left` / `actions-right`，列表的 `title` / `footer` / `item`，面板的 `header`，消息栏的 `start` / `end` / `above`，分段控件的 `option`，操作表的默认插槽。

### 3. 替换：部件注册表

组合组件自己渲染的几个部件按名字解析，可以整体换成你的组件（收到与内置部件相同的 props 和插槽）：

| 部件 | 用在 | 收到的 props |
|---|---|---|
| `Navbar` | `TMobilePage` 给了 `title` 时 | `TMobileNavbar` 的 props |
| `NavbarButton` | `TMobilePage` 的 `menuButton` | `TMobileNavbarButton` 的 props，图标在默认插槽 |
| `ListItem` | `TMobileList :items` | 行字段 + `item` |
| `SwipeAction` | （供自绘列表项使用） | `TMobileSwipeAction` 的 props |
| `ActionsButton` | `TMobileActions :groups` | `text` / `color` / `bold` / `disabled`，发 `click` |
| `SheetHandle` | `TMobileSheet` | 无 |
| `SendButton` | `TMobileMessagebar` | `disabled`，发 `click` |
| `Preloader` | `TMobilePage` 加载更多 | `size` |

```ts
// 全应用
app.use(createTnziMobile({ components: { Navbar: MyNavbar, SendButton: MySendButton } }));
```

```ts
// 某个子树（在父组件的 setup 里）
import { provideMobileComponents } from '@tnzi/mobile';
provideMobileComponents({ ListItem: CompactRow });
```

内层覆盖合并在外层之上；某个键给 `undefined` 则回落到外层（或内置）。
全局注册可以整体关掉（`registerComponents: false`），只 import 用到的组件，或用同名注册自己的组件。

### 面板顶栏

`TMobileSheet` 把手下面的一行：中间标题，两边文字按钮（`NavbarButton` 部件，和页面导航栏一样）。三种形态：

```vue
<!-- 编辑：左取消，中标题，右主操作（加粗）。取消关面板；确认只发 confirm，保存成功后自己关 -->
<TMobileSheet v-model:opened="open" title="新建清单" cancel-text confirm-text="添加"
  :confirm-disabled="!name" :confirm-loading="saving" :cancel-disabled="saving" @confirm="save" />

<!-- 选择或只读：只有右边「完成」 -->
<TMobileSheet v-model:opened="open" title="标签" close-text />

<!-- 查看器：左「完成」，右边是操作 -->
<TMobileSheet v-model:opened="open" close-text close-side="left">
  <template #bar-right><TMobileNavbarButton label="分享" @click="share"><ShareIcon /></TMobileNavbarButton></template>
</TMobileSheet>
```

`true` 用本地化的「取消」「完成」，字符串换文字。`confirm-loading` 时确认按钮换成转圈且不能点。`cancel-disabled` 让取消按钮变灰不能点，同时面板也不能下滑关闭、点遮罩或按 Escape 关闭，保存请求在途时用；为了禁用取消而改写 `#bar-left` 的不必再写。

### 底部面板的高度与停靠点

- **固定高度的大面板**：`<TMobileSheet height="92%">`，不给 `breakpoints`。
- **带停靠点**：`breakpoints` 是面板**完整高度**的分数。不给 `height` 时完整高度就是状态栏以下的整个屏幕，所以
  `:breakpoints="[0.5, 0.92]"` 停在屏幕的一半和 92%（再往上拖可完全展开）；给了 `height` 时是那个高度的分数。
- **后面的页面缩小下沉**：加 `push`。有停靠点时从 `pushBreakpoint`（默认最高的停靠点）起才缩小，半开时页面保持原样。

### 4. headless：自己画组件

外壳背后的逻辑都以组合式函数导出（见上表），与引擎无关：自己的外壳根用 `usePinnedViewport`，自己的路由视图用 `connectRouterSync`，
自己的页面组件用 `providePageLifecycle()` 并在合适的时机 `emit` 各阶段，子组件里的 `onPageReenter` / `usePageSnapshot` 照常工作。

## 必读：坑与解法

1. **两套路由**。外壳的主视图有自己的页面栈（原生转场与侧滑返回靠它），登录、守卫与页面里的 `router.push` 属于 vue-router。两套都留，地址双向同步（`TMobileView` 内置，逻辑在 `createRouterSync`）：
   - 视图导航了（点链接、侧滑返回）→ vue-router 跟上，浏览器历史也跟上：推入一页就 `router.push` 加一条历史，返回一页就 `router.back()` 退一条，所以浏览器自己的返回（安卓返回键或手势、Safari 标签页的边缘右滑）回到上一页，而不是离开应用。只在历史里下面那一条正是这一页时才退（vue-router 的 web history 在 `state.back` 里记着它）；深链接按 `parent` 建出的页、刷新后的栈在历史里没有那一条，这时换成替换。其余（根页面、替换当前页、原地改查询）都替换当前这一条。`TMobileView` 的 `historyEntries: false` 回到每次都替换；
   - vue-router 自己导航了 → 视图跟随：地址正好是视图上一页就后退，在视图历史里更深的地方就一次退到那一页（下面的页留着，栈不重建），是根页面（`root: true` 或 `isRoot`）就替换整个栈，否则推入。经浏览器历史来的移动（返回、前进，代码里的 `router.back()` 也算）不再播转场，浏览器可能已经播过自己的（Safari 边缘手势滑进来的快照）；要带转场的返回用外壳的 `back()`；
   - **Safari 的边缘手势**（标签页和主屏应用都有，页面关不掉）和视图的侧滑返回抢同一根手指，三种结局都接住了：Safari 中途接管手指时页面收到 `touchcancel`，引擎的侧滑按松手处理（完成或弹回），不再冻在半路；两边都完成（同一下手势退了两条历史），紧跟在视图自己侧滑返回之后 1 秒内的那次浏览器返回被撤销，视图那页重新拿到它的历史条目，不动也不重载；只有 Safari 完成，视图不播第二遍转场地退回去，下面那页还是原来的元素、滚动位置还在。想让 Safari 的手势少出现，可开 `TMobileApp` 的 `edgeSwipeGuard`；
   - 方向取 vue-router 历史监听给的 `direction`；它报不出来时（别的脚本在 vue-router 启动前写了第一条历史的状态，vue-router 就不在历史里记位置），从落到的那一条的 `back` / `forward` 读出方向（`traversalOf`）；
   - 和 `@tnzi/ui-ai` 的 back layers（窄屏上返回先关抽屉 / 弹层）一起用：它每次返回后清掉前进历史、在 iOS 上把第一条推两次（从起始页离开应用要多按一次返回），这两样都不经过 vue-router，同步看不到也不受影响；
   - 每一侧都跳过对方刚做的那一次，不会循环。视图发起的导航在 vue-router 那边的几种结局：
     - **守卫重定向**（未登录被送去 `/login`）：vue-router 只报告最终地址（带 `redirectedFrom`）。视图把为原地址推入的那一页**换成**最终地址，
       受保护的页不会留在栈里，从登录页返回不会回到它再被重定向一次；最终地址正好是下面那一页时视图后退。
     - **守卫拒绝**（返回 `false`）：视图退回 vue-router 停留的地址。
     - **被更新的导航取消**（守卫还在等待时应用又 `router.push` 了别处）：视图先不动，等那次导航有结果：落定了，vue-router 没到过的那一页被落定的地址换掉；
       也被拒绝了，视图退回 vue-router 停留的地址。不会先退一步再推入。
     - 视图连续发起的几次导航在 vue-router 落定前都记着，晚到的落定仍算回声；被视图自己后一次取代的那次不算要撤回。
   - **地址按含义比较，不按字符串**：链接里的 `?in=tan%40x.com&id=a%2Fb%3D%3D` 回到 vue-router 是 `?in=tan@x.com&id=a/b==`，
     `/library/drive/%E6%96%87` 与 `/library/drive/文` 也是同一个地址。路径逐段解码、查询参数解析后按名字排序再比较
     （`sameMobileUrl`）；否则同步把 vue-router 的写法当成一次新导航，同一页会被推两次。
   - 直接打开一个推入页的地址（深链接）时，按路由的 `parent` 把下面的页建好（没有 `parent` 则垫 `home`，默认 `/`），返回键回到它该回的地方。
     vue-router 的第一次导航还没落定时（登录守卫、懒加载路由），视图等它落定再同步，落定的地址照样按深链接建栈。
2. **懒加载页面用 `load: () => import(...)`**，不要用 `defineAsyncComponent`：视图在挂载页面的那一刻就要找到页面的根元素，而异步组件在 chunk 回来前什么都不渲染。作为 `component` 传进来的 `defineAsyncComponent` 会被自动拆回加载函数。
3. **不需要 `registerComponents`**：本包内部只局部注册引擎的组件，framework7-vue 的 bundle 类型里缺这个函数的问题不再出现。
4. **引擎一页只能初始化一次**：`TMobileApp` 在第一次 `active` 时创建引擎，之后根元素一直留在页面里（未激活时隐藏），每次重新激活把抽屉和视图整个重建，所以登出再登录时页面栈是干净的，上一个会话的页面不会残留，**不需要整页刷新**。登录前引擎根本不创建。
5. **引擎的全局样式重置已限定作用域**：构建时把引擎对 `a` / `button` / `input` / `p` / `*` 等裸元素的规则限定到外壳根内（`:where()`，不提高优先级），针对 `html` / `body` 的规则直接去掉。所以 `#outside` 里的登录页、外壳外的任何东西都不受影响。外壳**里面**要放一段保持浏览器原样的网页控件（从桌面包复用的组件）时，给它的容器加 `class="tnzi-mobile-native"`。仍需注意：引擎有一些通用的类名（`.button`、`.list`、`.link`、`.page`、`.disabled`、`.block`……）是全局的，自己的组件别用这些类名。
   本包自己的组件样式同样不碰引擎：组件的样式只选 `tnzi-mobile-*` 类，凡是要伸进引擎结构（`.navbar-inner`、`.page-content`、`.searchbar`）或读引擎变量（`--f7-*`）的规则都在 `src/engine/components.css`，主题变量的映射在 `src/engine/theme-tokens.css`；换引擎只重写 `src/engine/`。另外，引擎会接管外壳里所有 `<a>` 的点击（按 href 在视图里导航）；外壳外的链接和带 `external` 类的链接不受影响。
6. **键盘**：外壳根 `position: fixed`，top 与 height 跟随 `visualViewport`（`usePinnedViewport`），否则 iOS 弹出键盘时会把整个页面往上推，导航栏被推出屏幕。键盘打开（有文本字段获得焦点、可见高度比完整高度矮出 `keyboardThreshold`，默认 150px）时外壳根加 `tnzi-mobile-app--keyboard`，底部不再留安全区空白。
   完整高度是当前布局宽度下见过的最高的 `innerHeight` / `visualViewport.height`，不是此刻的窗口高度：Safari 标签页里键盘弹出时窗口高度不变，添加到主屏幕的应用里窗口却跟着可见区域一起变矮，两者相等，只比窗口量不出键盘。键盘只会让高度变低，所以见过的最高值就是键盘收起时的高度。每个布局宽度（`documentElement.clientWidth`：横竖屏、iPad 分屏的各个宽度）各记一份，双指缩放不改变这个宽度。获得焦点但高度没掉（外接键盘）或只掉了一点（浏览器工具栏、外接键盘的快捷栏）仍算收起。
   没覆盖的两种情况：主屏应用里键盘开着旋转到一个还没在键盘收起时见过的方向，这一次读作收起，离开字段再进入后恢复；同一宽度下窗口被调矮（iPad 台前调度），字段有焦点时读作打开。
   iOS（尤其添加到主屏幕的应用）收起键盘后 `visualViewport.height` 可能一直停在键盘打开时的高度。键盘只为正在输入的字段打开，所以没有文本字段获得焦点时，比完整高度矮出阈值的可见区域按过期处理：外壳回到整屏高度（输入栏回到底部），`keyboardOpen` 为 false（底部安全区恢复），浏览器留下的页面滚动归零。字段失去焦点后在键盘收起的那段时间里再检查几次，因为 iOS 不一定报告。
7. **左边缘归属**：抽屉的滑动和 iOS 的右滑返回都从左边缘开始。根页面上抽屉占左边缘，推入页上把抽屉的滑动关掉、左边缘留给返回（`TMobileView` 在页面进入时切换；推入页开始进入时就关，根页面完全进入后才开，所以取消的返回手势不会误开）。推入页上抽屉仍可用按钮打开（`<TMobileNavbarButton open-panel>` 或 `useMobileShell().openPanel()`）。
8. **重新进入时刷新数据放在 `onPageReenter`（转场结束后）**，不要放在页面开始进入时：侧滑返回时手指一按下去，上一页就已经在"进入"了，这时刷新会让列表在手指下重排，看起来就是跳动。生命周期由路由包装层提供，页面组件自己的 `setup` 里就能用。
9. **同一份数据被栈里两个页面同时显示**（两个对话页读同一个 store）时，转场期间退场的那一页会被新数据改掉。用 `usePageSnapshot(source)`：页面在屏幕上时跟随数据，开始离开时冻结一份深拷贝，完全回来（或取消了离开的侧滑）后再跟随。
10. **Safari 标签页里的系统左边缘返回手势网页关不掉**，会和应用自己的返回动画叠在一起（闪屏、重复）。只有添加到主屏幕（PWA，`display: standalone`）或用 Capacitor 等打包成原生应用能避开。浏览器标签页里用时要接受这一点，或者把 `swipeBack` 关掉只留返回按钮（系统手势仍在）。
11. **外观**：Framework7 9 的 iOS 主题自带 iOS 26 的 Liquid Glass 外观，默认保留。`theme: 'auto'` 按设备选（iPhone 上是 iOS 外观，安卓上是 Material，**桌面浏览器上是 Material**）；开发时想在桌面上看 iOS 外观，设 `theme="ios"`。
12. **深浅色**：framework7-vue 的根组件把引擎的 `darkMode` 默认成 `false`，引擎初始化时会因此把 `<html>` 的 `dark` 类删掉；`TMobileApp` 在初始化后立即恢复，并让引擎的深色状态此后跟随这个类。
13. **一次一个转场**：引擎自己不排队。转场进行中再导航会被它丢掉（视图与 vue-router 从此对不上），而懒加载页面的 chunk 还在路上时
    它又认为可以导航，于是连点一个懒加载行会让两次推入同时跑在一个栈上，之后哪里都点不动。主视图和页面面板的每次导航与返回
    （引擎自己接管的链接、返回链接、地址同步、`useMobileShell().navigate`）都经过一道闸门（`createNavigationGate`）：
    导航到正显示的页、正在打开的页或已在等待的页直接忽略；返回进行中再返回忽略；其他在转场中提出的请求等转场结束后执行，
    只保留最新的一个。引擎在一次导航开始 5 秒后仍报告忙、又没有页面在加载时，视为卡住并放开，点击恢复可用。

## 本地开发与测试

```bash
pnpm -C packages/mobile build      # vite build（JS + 作用域化后的 style.css）+ vue-tsc 出 .d.ts
pnpm -C packages/mobile test       # vitest（happy-dom）
pnpm -C packages/mobile typecheck
```

单元测试覆盖：部件替换与自定义（`customization.test.ts`）、地址同步不循环与根页面 / 推入页划分（`router-sync.test.ts`）、
地址按含义比较（`router-sync-encoding.test.ts`）、导航闸门（`navigation-gate.test.ts`）、`parent` 链（`mobile-parent-chain.test.ts`）、
主视图与页面面板（`mobile-stacks.test.ts`）、导航栏后出现的按钮与重新排版、面板头部、属性透传（`iphone-gaps.test.ts`）、主题变量映射（`theme-tokens.test.ts`）、
与真实 vue-router 的地址同步：守卫重定向、取消的导航（`router-sync-vue-router.test.ts`）、外壳根的引擎参数与卸载清理、深链接落地（`shell-lifecycle.test.ts`）、
样式作用域（`scope-engine-css.test.ts`）、徽标语气、分段控件的按下状态与提示点、胶囊色块、选色与日期时间行、左滑按钮的颜色、原地改查询参数、懒加载首页、面板里的排序列表、阴影遮罩开关与消息栏令牌（`component-gaps.test.ts`）、面板顶栏三种形态、空状态与页面状态、按钮角色与尺寸、ⓘ、返回键标题、设计变量（`page-pieces.test.ts`）、生命周期与快照、视口与键盘、路由包装、适配器，以及引擎边界的约定门禁（`conventions/engine-boundary.test.ts`：只有 `src/engine/` 能 import 引擎、写 `--f7-*` 变量，组件样式只选 `tnzi-mobile-*` 类）。
引擎组件在单测里是桩；真实的转场、侧滑、键盘只有浏览器与真机能验证。浏览器测试（`__tests__/browser/`，Playwright 的 Chromium）里，
`history.browser.test.ts` 用真实触摸（CDP）与 `history.back()` 扮演 Safari 的边缘手势，覆盖中途 `touchcancel`、两边都完成、只有 Safari 完成、一次退两条，
以及和 `@tnzi/ui-ai` back layers 同时在场（要先构建 `ui-ai` 的 `dist/`，否则这两条跳过）；Safari 的真实手势仍要在 iPhone 上验证。

## Known Issues

- framework7-vue 的消息栏在开发模式下会打一条 Vue 警告（`Non-function value encountered for default slot`，来自它自己的 `ToolbarPane` 调用），生产构建不出现。
- `TMobileListItem` 的 `link` 为字符串时由引擎在视图里导航（随后同步到 vue-router）；需要守卫先跑的导航，用 `link` + `@click` 调 `router.push`。
- Pinia store 层（`@tnzi/mobile/stores`）与 `@tnzi/ui` 的同名 store 已有漂移，在框架内无人使用，去留未定；在那之前别往这一层加新能力。
- SSR 不可用：模块级单例（store 运行时、引擎实例）。
- Safari 边缘手势的三种结局是在 Chromium 里模拟的（`touchcancel`、`history.back()`），没在 iPhone 上验证过；`edgeSwipeGuard` 取消 `touchstart` 能挡住 Safari 手势这一点 WebKit 没有承诺。

## License

MIT
