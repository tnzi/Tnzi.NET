/**
 * `MobileRoute` -> Framework7 route.
 *
 * Every page component is wrapped once: the wrapper takes the props the
 * engine passes (`f7route`, `f7router`, the params), provides the page's own
 * route (`useMobileRoute`) and its lifecycle, and renders the consumer's component with the
 * props the route gives it (`props`: params, fixed, or computed). Without the wrapper those
 * engine props would fall through to the page's root element as attributes.
 *
 * Loaders become Framework7's `asyncComponent`, which waits for the chunk
 * before mounting the page (see `routeLoader` for why `defineAsyncComponent`
 * cannot be used).
 */
import { defineComponent, h, markRaw, type Component } from 'vue';
import { providePageLifecycle } from '../headless/page-lifecycle';
import { providePageScroll } from '../headless/page-scroll';
import { provideMobileRoute, resolveRouteProps, routeLoader, type MobileRoute, type MobileRouteInfo, type MobileRouteProps } from '../headless/mobile-routes';
import type { EngineObject } from './framework7';

function toRouteInfo(f7route: EngineObject): MobileRouteInfo {
  return {
    url: String(f7route?.url ?? ''),
    path: String(f7route?.path ?? ''),
    name: f7route?.name ?? f7route?.route?.name ?? undefined,
    params: { ...(f7route?.params ?? {}) },
    query: { ...(f7route?.query ?? {}) },
  };
}

export function wrapPageComponent(page: Component, routeProps: MobileRouteProps | undefined): Component {
  return markRaw(
    defineComponent({
      name: 'TMobileRoutePage',
      inheritAttrs: false,
      props: { f7route: { type: Object, default: undefined }, f7router: { type: Object, default: undefined } },
      setup(props) {
        const info = toRouteInfo(props.f7route);
        provideMobileRoute(info);
        // Provided here, above the consumer's page component, so composables
        // called in that component's own setup (onPageReenter,
        // usePageSnapshot) find it; TMobilePage inside feeds it.
        providePageLifecycle();
        providePageScroll();
        const pageProps = resolveRouteProps(routeProps, info);
        return () => h(page, pageProps);
      },
    }),
  );
}

function unwrapModule(mod: Component | { default: Component }): Component {
  return (mod as { default?: Component }).default ?? (mod as Component);
}

let pageLoads = 0;

/**
 * Lazy pages whose chunk is still on its way. The engine counts a view as
 * free to navigate while a chunk loads, so a second tap would start a
 * second navigation alongside the first; the navigation gate reads this.
 */
export function pageLoadsInFlight(): number {
  return pageLoads;
}

function counted<T>(load: () => Promise<T>): Promise<T> {
  pageLoads += 1;
  return load().finally(() => {
    pageLoads -= 1;
  });
}

export function toEngineRoutes(routes: readonly MobileRoute[]): EngineObject[] {
  return routes.map((route) => {
    const base: Record<string, unknown> = { path: route.path };
    if (route.name) base.name = route.name;
    const loader = routeLoader(route);
    if (loader) {
      base.asyncComponent = () => counted(loader).then(mod => wrapPageComponent(unwrapModule(mod), route.props));
    } else if (route.component) {
      base.component = wrapPageComponent(route.component, route.props);
    } else {
      throw new Error(`@tnzi/mobile: route "${route.path}" has neither a component nor a load function.`);
    }
    return base;
  });
}
