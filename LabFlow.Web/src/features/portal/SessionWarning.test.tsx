import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { clearSession, saveSession } from './session'
import { SessionWarning } from './SessionWarning'
import { button, mount, unmount, type Mounted } from './testUtils'

let m: Mounted
const start = new Date('2026-12-20T10:00:00Z').getTime()

beforeEach(() => {
  vi.useFakeTimers()
  vi.setSystemTime(start)
  m = mount()
})

afterEach(() => {
  unmount(m)
  clearSession()
  vi.useRealTimers()
})

async function renderWithExpiryIn(seconds: number, onLogOut = vi.fn()) {
  saveSession('patient.tok', new Date(start + seconds * 1000).toISOString())
  await act(async () => m.root.render(<SessionWarning onLogOut={onLogOut} />))
  return onLogOut
}

const visible = () => m.container.querySelector('.session-warning p[aria-hidden=true]')?.textContent
const announcement = () => m.container.querySelector('[aria-live=polite]')?.textContent
const tick = (seconds: number) => act(async () => vi.advanceTimersByTime(seconds * 1000))

describe('SessionWarning', () => {
  it('stays hidden while more than 2 minutes remain, then appears at 2:00', async () => {
    await renderWithExpiryIn(125)
    expect(m.container.querySelector('.session-warning')).toBeNull()

    await tick(4)
    expect(m.container.querySelector('.session-warning')).toBeNull()

    await tick(1)
    expect(visible()).toBe('Sesioni skadon për 2:00. Pas skadimit duhet të hyni përsëri me kod.')
  })

  it('updates the visible countdown every second but announces only 2:00, 1:00 and 0:30', async () => {
    await renderWithExpiryIn(120)
    expect(announcement()).toBe('Sesioni skadon për 2:00. Pas skadimit duhet të hyni përsëri me kod.')

    await tick(1)
    expect(visible()).toContain('1:59')
    expect(announcement()).toContain('2:00')

    await tick(59)
    expect(visible()).toContain('1:00')
    expect(announcement()).toContain('për 1:00.')

    await tick(15)
    expect(visible()).toContain('0:45')
    expect(announcement()).toContain('për 1:00.')

    await tick(15)
    expect(visible()).toContain('0:30')
    expect(announcement()).toContain('për 0:30.')

    await tick(25)
    expect(visible()).toContain('0:05')
    expect(announcement()).toContain('për 0:30.')
  })

  it('offers only "Dil tani", which logs out, and no way to extend the session', async () => {
    const onLogOut = await renderWithExpiryIn(90)

    expect([...m.container.querySelectorAll('button')].map((b) => b.textContent)).toEqual(['Dil tani'])
    await act(async () => button(m.container, 'Dil tani').click())
    expect(onLogOut).toHaveBeenCalledTimes(1)
  })

  it('shows nothing without a session', async () => {
    await act(async () => m.root.render(<SessionWarning onLogOut={vi.fn()} />))
    expect(m.container.innerHTML).toBe('')
  })
})
