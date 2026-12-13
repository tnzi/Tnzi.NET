import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import { h } from 'vue'
import TLoadState from '../../../src/components/display/TLoadState.vue'
import TDetailSection from '../../../src/components/detail/TDetailSection.vue'
import TDetailBlock from '../../../src/components/detail/TDetailBlock.vue'

const body = { default: () => h('p', { class: 'body' }, 'rows') }

describe('TLoadState', () => {
  it('shows the content when neither loading nor failed', () => {
    const w = mount(TLoadState, { slots: body })
    expect(w.find('.body').exists()).toBe(true)
    expect(w.find('.t-load-state').exists()).toBe(false)
  })

  it('shows a busy status while loading, over an error', () => {
    const w = mount(TLoadState, { props: { loading: true, error: new Error('x') }, slots: body })
    const status = w.find('.t-load-state--loading')
    expect(status.attributes('role')).toBe('status')
    expect(status.attributes('aria-busy')).toBe('true')
    expect(w.find('.body').exists()).toBe(false)
    expect(w.text()).not.toContain('x')
  })

  it.each([
    [new Error('Timed out'), 'Timed out'],
    ['Server said no', 'Server said no'],
  ])('shows the failure message (%s)', (error, text) => {
    const w = mount(TLoadState, { props: { error }, slots: body })
    expect(w.text()).toContain(text)
    expect(w.find('.body').exists()).toBe(false)
  })

  it.each([[null], [undefined], [false], ['']])('treats %s as no failure', (error) => {
    const w = mount(TLoadState, { props: { error }, slots: body })
    expect(w.find('.body').exists()).toBe(true)
  })

  it('offers Retry only when someone listens to it', async () => {
    const silent = mount(TLoadState, { props: { error: true } })
    expect(silent.find('button').exists()).toBe(false)

    let retried = 0
    const w = mount(TLoadState, { props: { error: true, onRetry: () => retried++ } })
    await w.find('button').trigger('click')
    expect(retried).toBe(1)
  })

  it('lets the error slot replace the alert', () => {
    const w = mount(TLoadState, {
      props: { error: new Error('boom') },
      slots: { error: ({ message }: { message?: string }) => h('em', { class: 'mine' }, message) },
    })
    expect(w.find('.mine').text()).toBe('boom')
  })
})

describe.each([
  ['TDetailSection', TDetailSection, { title: 'Sessions' }],
  ['TDetailBlock', TDetailBlock, { title: 'Sessions' }],
])('%s loading / error', (_name, component, base) => {
  it('renders its body when idle', () => {
    const w = mount(component as never, { props: base, slots: body })
    expect(w.find('.body').exists()).toBe(true)
  })

  it('renders the load state in place of the body while loading', () => {
    const w = mount(component as never, { props: { ...base, loading: true }, slots: body })
    expect(w.find('.t-load-state--loading').exists()).toBe(true)
    expect(w.find('.body').exists()).toBe(false)
  })

  it('renders the failure with Retry wired to its own retry event', async () => {
    const w = mount(component as never, { props: { ...base, error: new Error('Nope'), onRetry: () => {} }, slots: body })
    expect(w.text()).toContain('Nope')
    await w.find('.t-load-state button').trigger('click')
    expect(w.emitted('retry')).toHaveLength(1)
  })

  it('has no Retry when the page does not listen', () => {
    const w = mount(component as never, { props: { ...base, error: 'Nope' }, slots: body })
    expect(w.find('.t-load-state button').exists()).toBe(false)
  })
})
