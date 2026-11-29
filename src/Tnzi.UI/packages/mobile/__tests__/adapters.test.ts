import { afterEach, describe, expect, it, vi } from 'vitest'
import { createMobileThemeAdapter, resolveMobileThemeMode } from '../src/adapters/theme'
import { createMobileMessageAdapter } from '../src/adapters/message'
import { createMobileDialogAdapter } from '../src/adapters/dialog'
import { createMobileUiAdapter } from '../src/adapters/create-ui-adapter'

afterEach(() => {
  vi.unstubAllGlobals()
  vi.useRealTimers()
  document.documentElement.className = ''
  document.documentElement.removeAttribute('style')
  document.body.innerHTML = ''
})

describe('theme adapter', () => {
  it('writes the dark class on <html> (the one the engine and @tnzi/ui use) and reads it back', () => {
    const theme = createMobileThemeAdapter()
    theme.applyTheme('dark')
    expect(document.documentElement.classList.contains('dark')).toBe(true)
    expect(theme.getResolvedTheme()).toBe('dark')
    theme.applyTheme('light')
    expect(document.documentElement.classList.contains('dark')).toBe(false)
    expect(document.documentElement.style.colorScheme).toBe('light')
  })

  it('resolves auto from the system', () => {
    vi.stubGlobal('matchMedia', (q: string) => ({ matches: q.includes('dark'), addEventListener() {}, removeEventListener() {} }))
    expect(resolveMobileThemeMode('auto')).toBe('dark')
    expect(resolveMobileThemeMode('light')).toBe('light')
  })

  it('without a shell, sets the primary colour through the CSS token', () => {
    createMobileThemeAdapter().setPrimaryColor?.('#ff0000')
    expect(document.documentElement.style.getPropertyValue('--tnzi-mobile-primary')).toBe('#ff0000')
  })
})

describe('message adapter before the shell exists', () => {
  it('shows a plain toast that goes away, and a loading toast until closed', () => {
    vi.useFakeTimers()
    const message = createMobileMessageAdapter()
    message.error('Nope', { duration: 1000 })
    const toast = document.querySelector('.tnzi-mobile-toast--error')
    expect(toast?.textContent).toBe('Nope')
    expect(toast?.getAttribute('role')).toBe('alert')
    vi.advanceTimersByTime(1000)
    expect(document.querySelector('.tnzi-mobile-toast--error')).toBeNull()

    const stop = message.loading('Saving')
    vi.advanceTimersByTime(60_000)
    expect(document.querySelector('.tnzi-mobile-toast--loading')).not.toBeNull()
    stop()
    expect(document.querySelector('.tnzi-mobile-toast--loading')).toBeNull()
  })
})

describe('dialog adapter before the shell exists', () => {
  it('asks through the browser and never answers yes by itself', async () => {
    const confirm = vi.fn(() => true)
    vi.stubGlobal('confirm', confirm)
    await expect(createMobileDialogAdapter().confirm('Sure?')).resolves.toBe(true)
    expect(confirm).toHaveBeenCalledWith('Sure?')
    vi.stubGlobal('confirm', () => false)
    await expect(createMobileDialogAdapter().confirm('Sure?')).resolves.toBe(false)
  })
})

describe('composite UI adapter', () => {
  it('has message, dialog and theme', () => {
    const ui = createMobileUiAdapter()
    expect(Object.keys(ui).sort()).toEqual(['dialog', 'message', 'theme'])
  })
})
