/**
 * The stylesheet, in order: the engine's core and the component styles this
 * package wraps (scoped at build time, see tools/scope-engine-css.mjs), what
 * the TMobile* components need from the engine's markup and variables, then
 * the shell root and the theme token mapping. All of it lands in
 * `dist/style.css`.
 */
import 'framework7/css';
import 'framework7/components/actions/css';
import 'framework7/components/dialog/css';
import 'framework7/components/form/css';
import 'framework7/components/infinite-scroll/css';
import 'framework7/components/input/css';
import 'framework7/components/messagebar/css';
import 'framework7/components/messages/css';
import 'framework7/components/panel/css';
import 'framework7/components/popover/css';
import 'framework7/components/popup/css';
import 'framework7/components/preloader/css';
import 'framework7/components/pull-to-refresh/css';
import 'framework7/components/searchbar/css';
import 'framework7/components/sheet/css';
import 'framework7/components/sortable/css';
import 'framework7/components/swipeout/css';
import 'framework7/components/toast/css';
import 'framework7/components/toggle/css';
import './components.css';
import './shell.css';
import './theme-tokens.css';
import './design-variables.css';
