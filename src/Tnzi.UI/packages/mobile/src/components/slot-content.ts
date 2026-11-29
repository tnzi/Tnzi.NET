/**
 * Whether a slot renders anything: a slot passed with every child behind a
 * `v-if` that is false renders only comments, and must count as empty (an
 * empty navbar side would still draw its glass pill).
 */
import { Comment, Fragment, Text, type Slot, type VNode } from 'vue';

function hasVNodeContent(nodes: readonly unknown[]): boolean {
  return nodes.some((node) => {
    const vnode = node as VNode;
    if (vnode === null || vnode === undefined || typeof vnode === 'boolean') return false;
    if (typeof vnode !== 'object') return String(vnode).trim().length > 0;
    if (vnode.type === Comment) return false;
    if (vnode.type === Text) return String(vnode.children ?? '').trim().length > 0;
    if (vnode.type === Fragment) return Array.isArray(vnode.children) && hasVNodeContent(vnode.children);
    return true;
  });
}

/** Number of top-level things the slot renders (0 = empty). */
export function slotContentCount(slot: Slot | undefined): number {
  if (!slot) return 0;
  const nodes = slot();
  let count = 0;
  const walk = (list: readonly unknown[]) => {
    list.forEach((node) => {
      const vnode = node as VNode;
      if (vnode && typeof vnode === 'object' && vnode.type === Fragment && Array.isArray(vnode.children)) walk(vnode.children);
      else if (hasVNodeContent([node])) count += 1;
    });
  };
  walk(nodes);
  return count;
}
