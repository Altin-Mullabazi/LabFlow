import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { inFifteenMinutes, mount, renderRoutes, unmount, Where, type Mounted } from '../portal/testUtils'
import { RequireStaff } from './RequireStaff'
import { clearSession, getToken, saveProfile, saveSession } from './session'
import { testProfile } from './testData'

let m: Mounted
const routes = [
  { path: '/staff/login', element: <Where /> },
  {
    path: '/staff',
    element: (
      <RequireStaff>
        <p>staff page</p>
      </RequireStaff>
    ),
  },
  {
    path: '/staff/employees',
    element: (
      <RequireStaff allowedRoles={['Administrator']}>
        <p>admin page</p>
      </RequireStaff>
    ),
  },
]

beforeEach(() => {
  m = mount()
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.useRealTimers()
})

describe('RequireStaff', () => {
  it('redirects to /staff/login without a session', async () => {
    await renderRoutes(m, routes, '/staff')
    expect(m.container.textContent).toBe('/staff/login')
  })

  it('redirects and clears a token that has no profile', async () => {
    saveSession('staff.tok', inFifteenMinutes())

    await renderRoutes(m, routes, '/staff')

    expect(m.container.textContent).toBe('/staff/login')
    expect(getToken()).toBeNull()
  })

  it('shows the page with a session and logs out when the token expires', async () => {
    vi.useFakeTimers()
    saveSession('staff.tok', new Date(Date.now() + 60_000).toISOString())
    saveProfile(testProfile())

    await renderRoutes(m, routes, '/staff')
    expect(m.container.textContent).toBe('staff page')

    await act(async () => vi.advanceTimersByTime(60_000))
    expect(m.container.textContent).toBe('/staff/login expired')
    expect(getToken()).toBeNull()
  })

  it('shows the page to an allowed role', async () => {
    saveSession('staff.tok', inFifteenMinutes())
    saveProfile(testProfile({ role: 'Administrator' }))

    await renderRoutes(m, routes, '/staff/employees')

    expect(m.container.textContent).toBe('admin page')
  })

  it('shows "no permission" to another role instead of redirecting', async () => {
    saveSession('staff.tok', inFifteenMinutes())
    saveProfile(testProfile({ role: 'Technician' }))

    await renderRoutes(m, routes, '/staff/employees')

    expect(m.container.querySelector('h1')?.textContent).toBe('Nuk keni leje për këtë faqe')
    expect(m.container.textContent).not.toContain('admin page')
    expect(getToken()).toBe('staff.tok')
  })
})
