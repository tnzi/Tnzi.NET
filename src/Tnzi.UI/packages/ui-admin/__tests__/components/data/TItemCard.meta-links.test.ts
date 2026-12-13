import { describe, it, expect, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { createRouter, createMemoryHistory } from 'vue-router'
import TItemCard from '../../../src/components/data/TItemCard.vue'

function router() {
  return createRouter({
    history: createMemoryHistory(),
    routes: [
      { path: '/', component: { template: '<div />' } },
      { path: '/customers/:id', name: 'customer', component: { template: '<div />' } },
    ],
  })
}

describe('TItemCard meta tone and links', () => {
  it('colours an item by its tone', () => {
    const w = mount(TItemCard, { props: { title: 'INV-1', meta: [{ text: 'Overdue', tone: 'error' }, { text: 'Plain' }] } })
    const items = w.findAll('.t-item-card__meta-item')
    expect(items[0]!.classes()).toContain('t-item-card__meta-item--error')
    expect(items[1]!.classes().some((c) => c.startsWith('t-item-card__meta-item--'))).toBe(false)
  })

  it('renders an href item as a link whose click does not open the card', async () => {
    const w = mount(TItemCard, {
      props: { title: 'INV-1', clickable: true, meta: [{ text: 'a@b.c', href: 'mailto:a@b.c' }, { text: 'Site', href: 'https://x.test', external: true }] },
    })
    const links = w.findAll('a.t-item-card__meta-item')
    expect(links[0]!.attributes('href')).toBe('mailto:a@b.c')
    expect(links[0]!.attributes('target')).toBeUndefined()
    expect(links[1]!.attributes('target')).toBe('_blank')
    expect(links[1]!.attributes('rel')).toBe('noopener noreferrer')
    await links[0]!.trigger('click')
    expect(w.emitted('click')).toBeUndefined()
  })

  it('renders a `to` item as a router link and navigates without opening the card', async () => {
    const r = router()
    await r.push('/')
    const push = vi.spyOn(r, 'push')
    const w = mount(TItemCard, {
      props: { title: 'INV-1', clickable: true, meta: [{ text: 'Acme', to: { name: 'customer', params: { id: '7' } } }] },
      global: { plugins: [r] },
    })
    const link = w.find('a.t-item-card__meta-item')
    expect(link.attributes('href')).toBe('/customers/7')
    await link.trigger('click', { button: 0 })
    expect(push).toHaveBeenCalledWith({ name: 'customer', params: { id: '7' } })
    expect(w.emitted('click')).toBeUndefined()
  })

  it('leaves a modified click to the browser (new tab)', async () => {
    const r = router()
    const push = vi.spyOn(r, 'push')
    const w = mount(TItemCard, { props: { title: 'INV-1', meta: [{ text: 'Acme', to: '/customers/7' }] }, global: { plugins: [r] } })
    await w.find('a').trigger('click', { button: 0, ctrlKey: true })
    expect(push).not.toHaveBeenCalled()
  })

  it('renders a `to` item as text outside a router', () => {
    const w = mount(TItemCard, { props: { title: 'INV-1', meta: [{ text: 'Acme', to: '/customers/7' }] } })
    expect(w.find('a').exists()).toBe(false)
    expect(w.find('.t-item-card__meta-item').text()).toBe('Acme')
  })
})
