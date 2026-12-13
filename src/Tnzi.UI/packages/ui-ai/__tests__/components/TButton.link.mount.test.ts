/** `TButton` with `href`: a link drawn as the button, with `download`, `target` and `rel`. */
import { afterEach, describe, expect, it } from 'vitest'
import { mount } from '../support/mini-mount'

const { default: TButton } = await import('../../src/components/controls/TButton.vue')

afterEach(() => {
  document.body.innerHTML = ''
})

describe('TButton as a link', () => {
  it('stays a button without href', () => {
    const w = mount(TButton, { props: { type: 'submit' }, slots: { default: () => 'Save' } })
    expect(w.element.tagName).toBe('BUTTON')
    expect(w.attributes('type')).toBe('submit')
    expect(w.attributes('href')).toBeUndefined()
  })

  it('renders an anchor with the button classes, and no type or disabled', () => {
    const w = mount(TButton, { props: { href: '/files/report.pdf', variant: 'primary', icon: 'lucide:download' }, slots: { default: () => 'Download' } })
    expect(w.element.tagName).toBe('A')
    expect(w.attributes('href')).toBe('/files/report.pdf')
    expect(w.classes()).toEqual(expect.arrayContaining(['t-button', 't-button--primary']))
    expect(w.attributes('type')).toBeUndefined()
    expect(w.attributes('disabled')).toBeUndefined()
    expect(w.attributes('download')).toBeUndefined()
    expect(w.text()).toBe('Download')
  })

  it('passes download as a name or as the bare attribute', () => {
    expect(mount(TButton, { props: { href: '/a', download: 'report.pdf' } }).attributes('download')).toBe('report.pdf')
    expect(mount(TButton, { props: { href: '/a', download: true } }).attributes('download')).toBe('')
    expect(mount(TButton, { props: { href: '/a', download: false } }).attributes('download')).toBeUndefined()
  })

  it('adds noopener noreferrer for a new tab unless rel is given', () => {
    const blank = mount(TButton, { props: { href: 'https://example.com', target: '_blank' } })
    expect(blank.attributes('target')).toBe('_blank')
    expect(blank.attributes('rel')).toBe('noopener noreferrer')
    expect(mount(TButton, { props: { href: 'https://example.com', target: '_blank', rel: 'noopener' } }).attributes('rel')).toBe('noopener')
    expect(mount(TButton, { props: { href: '/a', target: 'docs' } }).attributes('rel')).toBeUndefined()
  })

  it('drops the address of a disabled or busy link and announces it as disabled', () => {
    for (const props of [{ disabled: true }, { loading: true }]) {
      const w = mount(TButton, { props: { href: '/a', download: true, ...props } })
      expect(w.element.tagName).toBe('A')
      expect(w.attributes('href')).toBeUndefined()
      expect(w.attributes('download')).toBeUndefined()
      expect(w.attributes('aria-disabled')).toBe('true')
      expect(w.attributes('role')).toBe('link')
      expect(w.classes()).toContain('is-disabled')
    }
  })

  it('follows a change of href', async () => {
    const w = mount(TButton, { props: { href: '/a' } })
    await w.setProps({ href: '/b' })
    expect(w.attributes('href')).toBe('/b')
  })
})
