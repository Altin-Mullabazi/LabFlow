import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { RequirePatient } from './RequirePatient'
import { clearSession, getToken, saveSession } from './session'
import { mount, renderRoutes, unmount, Where, type Mounted } from './testUtils'

let m: Mounted
const routes = [
  { path: '/portal', element: <Where /> },
  { path: '/portal/login', element: <Where /> },
  {
    path: '/portal/reports',
    element: (
      <RequirePatient>
        <p>secret</p>
      </RequirePatient>
    ),
  },
]

beforeEach(() => {
  m = mount()
})

afterEach(() => {
  unmount(m)
  clearSession()
  vi.useRealTimers()
})

describe('RequirePatient', () => {
  it('redirects to /portal/login without a session', async () => {
    await renderRoutes(m, routes, '/portal/reports')
    expect(m.container.textContent).toBe('/portal/login')
  })

  it('shows the page with a session and logs out when the token expires', async () => {
    vi.useFakeTimers()
    saveSession('tok', new Date(Date.now() + 60_000).toISOString())

    await renderRoutes(m, routes, '/portal/reports')
    expect(m.container.textContent).toBe('secret')

    await act(async () => vi.advanceTimersByTime(60_000))
    expect(m.container.textContent).toBe('/portal/login expired')
    expect(getToken()).toBeNull()
  })
})
