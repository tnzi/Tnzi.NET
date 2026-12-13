/** `TGuestPage`: the column's width tier, the top and bottom space, the corners. */
import { afterEach, describe, expect, it } from 'vitest'
import { mount } from '../support/mini-mount'

const { default: TGuestPage } = await import('../../src/components/layout/TGuestPage.vue')

afterEach(() => {
  document.body.innerHTML = ''
})

const style = (el: Element, name: string) => (el as HTMLElement).style.getPropertyValue(name)

describe('TGuestPage', () => {
  it('is a main landmark with the default column and spacing', () => {
    const w = mount(TGuestPage, { slots: { default: () => 'Body' } })
    expect(w.element.tagName).toBe('MAIN')
    expect(style(w.element, '--t-guest-page-width')).toBe('480px')
    expect(style(w.element, '--t-guest-page-top')).toBe('72px')
    expect(style(w.element, '--t-guest-page-bottom')).toBe('96px')
    expect(w.find('.t-guest-page__column').text()).toBe('Body')
  })

  it('takes a tier, a number or a CSS length for the width, and numbers or lengths for the spacing', () => {
    expect(style(mount(TGuestPage, { props: { width: 'narrow' } }).element, '--t-guest-page-width')).toBe('360px')
    expect(style(mount(TGuestPage, { props: { width: 'wide' } }).element, '--t-guest-page-width')).toBe('720px')
    expect(style(mount(TGuestPage, { props: { width: 560 } }).element, '--t-guest-page-width')).toBe('560px')
    expect(style(mount(TGuestPage, { props: { width: '40rem' } }).element, '--t-guest-page-width')).toBe('40rem')
    const spaced = mount(TGuestPage, { props: { top: 56, bottom: '6rem' } })
    expect(style(spaced.element, '--t-guest-page-top')).toBe('56px')
    expect(style(spaced.element, '--t-guest-page-bottom')).toBe('6rem')
  })

  it('draws the corners only when one is given', () => {
    expect(mount(TGuestPage).find('.t-guest-page__corners').exists()).toBe(false)
    const w = mount(TGuestPage, { slots: { corner: () => 'EN', 'corner-start': () => 'Logo' } })
    expect(w.find('[data-guest-corner]').text()).toBe('EN')
    expect(w.find('[data-guest-corner-start]').text()).toBe('Logo')
  })
})
