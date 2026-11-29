import { describe, expect, it } from 'vitest'
import { createNavigationGate, type MobileNavigationRequest } from '../src/headless/navigation-gate'

/** A view whose transitions last until `finish()`. */
function fakeView(start = '/') {
  const stack = [start]
  let transitioning = false
  const runs: MobileNavigationRequest[] = []
  const gate = createNavigationGate({
    busy: () => transitioning,
    currentUrl: () => stack[stack.length - 1],
    run(request) {
      runs.push(request)
      transitioning = true
      if (request.kind === 'back') stack.pop()
      else if (request.options?.reloadAll) stack.splice(0, stack.length, request.url!)
      else stack.push(request.url!)
    },
  })
  const finish = () => {
    transitioning = false
    gate.settle()
  }
  return { stack, runs, gate, finish, setBusy: (b: boolean) => { transitioning = b } }
}

describe('createNavigationGate', () => {
  it('runs a navigation when idle', () => {
    const v = fakeView()
    expect(v.gate.request({ kind: 'navigate', url: '/a' })).toBe('run')
    expect(v.stack).toEqual(['/', '/a'])
  })

  it('ignores a second tap on the row being opened', () => {
    const v = fakeView()
    v.gate.request({ kind: 'navigate', url: '/m?id=a%2Fb' })
    expect(v.gate.request({ kind: 'navigate', url: '/m?id=a/b' })).toBe('ignored')
    v.finish()
    expect(v.stack).toEqual(['/', '/m?id=a%2Fb'])
    expect(v.runs).toHaveLength(1)
  })

  it('ignores a navigation to the page on screen', () => {
    const v = fakeView('/a')
    expect(v.gate.request({ kind: 'navigate', url: '/a/' })).toBe('ignored')
    expect(v.runs).toHaveLength(0)
  })

  it('a reload of the page on screen still runs', () => {
    const v = fakeView('/a')
    expect(v.gate.request({ kind: 'navigate', url: '/a', options: { reloadAll: true } })).toBe('run')
  })

  it('runs a navigation asked for mid-transition after it, not alongside', () => {
    const v = fakeView()
    v.gate.request({ kind: 'navigate', url: '/a' })
    expect(v.gate.request({ kind: 'navigate', url: '/b' })).toBe('queued')
    expect(v.runs).toHaveLength(1)
    v.finish()
    expect(v.stack).toEqual(['/', '/a', '/b'])
    v.finish()
    expect(v.gate.active).toBe(false)
  })

  it('keeps only the latest waiting request', () => {
    const v = fakeView()
    v.gate.request({ kind: 'navigate', url: '/a' })
    v.gate.request({ kind: 'navigate', url: '/b' })
    v.gate.request({ kind: 'navigate', url: '/c' })
    v.finish()
    expect(v.stack).toEqual(['/', '/a', '/c'])
  })

  it('a waiting navigation to where the view ended up is dropped', () => {
    const v = fakeView()
    v.gate.request({ kind: 'navigate', url: '/a' })
    v.gate.request({ kind: 'navigate', url: '/b' })
    v.gate.request({ kind: 'navigate', url: '/a' })
    // '/a' is the one running: the last request is ignored, '/b' still waits.
    v.finish()
    expect(v.stack).toEqual(['/', '/a', '/b'])
  })

  it('a double tap on Back goes back once', () => {
    const v = fakeView()
    v.gate.request({ kind: 'navigate', url: '/a' })
    v.finish()
    v.gate.request({ kind: 'navigate', url: '/b' })
    v.finish()
    expect(v.gate.request({ kind: 'back' })).toBe('run')
    expect(v.gate.request({ kind: 'back' })).toBe('ignored')
    v.finish()
    expect(v.stack).toEqual(['/', '/a'])
  })

  it('waits while the view is busy with something it did not ask (a swipe back)', () => {
    const v = fakeView()
    v.setBusy(true)
    expect(v.gate.request({ kind: 'navigate', url: '/a' })).toBe('queued')
    expect(v.gate.settle()).toBe(false)
    v.finish()
    expect(v.stack).toEqual(['/', '/a'])
  })

  it('settle() clears a navigation the engine dropped without a transition', () => {
    const runs: MobileNavigationRequest[] = []
    const gate = createNavigationGate({ busy: () => false, currentUrl: () => '/', run: r => runs.push(r) })
    gate.request({ kind: 'navigate', url: '/x' })
    expect(gate.active).toBe(true)
    expect(gate.settle()).toBe(true)
    expect(gate.active).toBe(false)
    expect(gate.request({ kind: 'navigate', url: '/x' })).toBe('run')
  })
})
