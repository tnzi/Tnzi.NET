import { describe, expect, it } from 'vitest'
import { defineComponent, h, nextTick, reactive, ref } from 'vue'
import { mount } from '@vue/test-utils'
import {
  createPageLifecycle,
  onPageEnter,
  onPageLeave,
  onPageReenter,
  providePageLifecycle,
  type MobilePageLifecycle,
  type MobilePagePhase,
} from '../src/headless/page-lifecycle'
import { usePageSnapshot } from '../src/headless/usePageSnapshot'

const t = (phase: MobilePagePhase, direction: 'forward' | 'backward' | 'none' = 'none', swipeBack = false) => ({ phase, direction, swipeBack })

describe('page lifecycle', () => {
  it('tracks visits and whether the page is the current one', () => {
    const lc = createPageLifecycle()
    expect(lc.current.value).toBe(false)
    lc.emit(t('afterIn', 'forward'))
    expect([lc.visits.value, lc.current.value]).toEqual([1, true])
    lc.emit(t('beforeOut', 'forward'))
    expect(lc.current.value).toBe(false)
    lc.emit(t('restore'))
    expect(lc.current.value).toBe(true)
  })

  it('onPageReenter fires on later entries only, after the transition (not at beforeIn)', () => {
    const calls: string[] = []
    let lc!: MobilePageLifecycle
    const Child = defineComponent({
      setup() {
        onPageEnter(() => calls.push('enter'))
        onPageReenter(() => calls.push('reenter'))
        onPageLeave(() => calls.push('leave'))
        return () => null
      },
    })
    const Page = defineComponent({ setup() { lc = providePageLifecycle(); return () => h(Child) } })
    const wrapper = mount(Page)
    lc.emit(t('beforeIn', 'forward'))
    lc.emit(t('afterIn', 'forward'))
    lc.emit(t('beforeOut', 'forward'))
    // A back swipe starts: the page is entering again, but nothing refreshes yet.
    lc.emit(t('beforeIn', 'backward', true))
    expect(calls).toEqual(['enter', 'leave'])
    lc.emit(t('afterIn', 'backward', true))
    expect(calls).toEqual(['enter', 'leave', 'enter', 'reenter'])
    wrapper.unmount()
    lc.emit(t('afterIn'))
    expect(calls).toHaveLength(4)
  })

  it('composables outside a page do nothing', () => {
    expect(() => mount(defineComponent({ setup() { onPageEnter(() => {}); return () => null } }))).not.toThrow()
  })
})

describe('usePageSnapshot', () => {
  it('follows the source on screen, freezes a copy when leaving, follows again once back', async () => {
    const lc = createPageLifecycle()
    const shared = reactive({ messages: ['a'] })
    let snapshot!: { value: { messages: string[] } }
    mount(defineComponent({ setup() { snapshot = usePageSnapshot(() => shared, { lifecycle: lc }); return () => null } }))

    shared.messages.push('b')
    expect(snapshot.value.messages).toEqual(['a', 'b'])

    lc.emit(t('beforeOut', 'forward'))
    // The incoming page changes the shared data in place during the transition.
    shared.messages.push('c')
    await nextTick()
    expect(snapshot.value.messages).toEqual(['a', 'b'])

    // A back swipe starts: still frozen while the finger is down.
    lc.emit(t('beforeIn', 'backward', true))
    expect(snapshot.value.messages).toEqual(['a', 'b'])

    lc.emit(t('afterIn', 'backward', true))
    expect(snapshot.value.messages).toEqual(['a', 'b', 'c'])
  })

  it('thaws when a back swipe away from the page is cancelled', () => {
    const lc = createPageLifecycle()
    const source = ref(1)
    let snapshot!: { value: number }
    mount(defineComponent({ setup() { snapshot = usePageSnapshot(source, { lifecycle: lc }); return () => null } }))
    lc.emit(t('beforeOut', 'backward', true))
    source.value = 2
    expect(snapshot.value).toBe(1)
    lc.emit(t('restore'))
    expect(snapshot.value).toBe(2)
  })

  it('takes a custom clone, and simply follows outside a page', () => {
    const lc = createPageLifecycle()
    const source = ref({ n: 1 })
    let frozen!: { value: { n: number } }
    let free!: { value: { n: number } }
    mount(defineComponent({
      setup() {
        frozen = usePageSnapshot(source, { lifecycle: lc, clone: v => ({ n: v.n * 10 }) })
        free = usePageSnapshot(source)
        return () => null
      },
    }))
    lc.emit(t('beforeOut'))
    source.value = { n: 2 }
    expect(frozen.value).toEqual({ n: 10 })
    expect(free.value).toEqual({ n: 2 })
  })
})
