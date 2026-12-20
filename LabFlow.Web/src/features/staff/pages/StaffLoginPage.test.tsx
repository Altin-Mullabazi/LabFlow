import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import {
  button,
  inFifteenMinutes,
  json,
  mount,
  renderRoutes,
  stubFetch,
  typeInto,
  unmount,
  Where,
  type Mounted,
} from '../../portal/testUtils'
import { clearSession, getProfile, getToken, saveProfile, saveSession } from '../session'
import { testProfile } from '../testData'
import { StaffLoginPage } from './StaffLoginPage'

let m: Mounted
const routes = [
  { path: '/staff/login', element: <StaffLoginPage /> },
  { path: '/staff', element: <Where /> },
]

beforeEach(() => {
  m = mount()
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
})

const input = (id: string) => m.container.querySelector<HTMLInputElement>(`#${id}`)!

async function submit(email = ' arta@labflow.test ', password = 'Secret-Pass-1') {
  await act(async () => typeInto(input('staff-email'), email))
  await act(async () => typeInto(input('staff-password'), password))
  await act(async () => button(m.container, 'Hyr').click())
}

const alertText = () => m.container.querySelector('[role=alert]')?.textContent

describe('StaffLoginPage', () => {
  it('has labelled email and password fields', async () => {
    await renderRoutes(m, routes, '/staff/login')

    expect(m.container.querySelector('label[for=staff-email]')?.textContent).toBe('Email')
    expect(m.container.querySelector('label[for=staff-password]')?.textContent).toBe('Fjalëkalimi')
    expect(input('staff-password').type).toBe('password')
    expect(input('staff-password').getAttribute('autocomplete')).toBe('current-password')
    expect(document.title).toBe('Hyrje për stafin · LabFlow')
  })

  it('logs in, loads the profile and goes to /staff', async () => {
    const fetchMock = stubFetch(
      json(200, { accessToken: 'staff.tok', expiresAtUtc: inFifteenMinutes() }),
      json(200, testProfile()),
    )
    await renderRoutes(m, routes, '/staff/login')

    await submit()

    await vi.waitFor(() => expect(m.container.textContent).toBe('/staff'))
    expect(getToken()).toBe('staff.tok')
    expect(getProfile()?.fullName).toBe('Arta Krasniqi')
    expect(fetchMock.mock.calls[0][1]?.body).toBe('{"email":"arta@labflow.test","password":"Secret-Pass-1"}')
  })

  it('shows one message on 401, clears the password and keeps the email', async () => {
    stubFetch(json(401, { status: 401, title: 'Login failed', detail: 'The account is deactivated.' }))
    await renderRoutes(m, routes, '/staff/login')

    await submit()

    expect(alertText()).toBe('Email ose fjalëkalim i pasaktë.')
    expect(input('staff-password').value).toBe('')
    expect(input('staff-email').value).toBe('arta@labflow.test')
    expect(getToken()).toBeNull()
    expect(JSON.stringify(window.sessionStorage)).not.toContain('Secret-Pass-1')
  })

  it('says when the account is temporarily locked', async () => {
    stubFetch(
      json(401, {
        status: 401,
        title: 'Login failed',
        detail: 'The account is temporarily locked after failed attempts. Try again later.',
      }),
    )
    await renderRoutes(m, routes, '/staff/login')

    await submit()

    expect(alertText()).toContain('bllokuar përkohësisht')
  })

  it('shows too many attempts on 429', async () => {
    stubFetch(json(429, { status: 429, title: 'Too Many Requests' }))
    await renderRoutes(m, routes, '/staff/login')

    await submit()

    expect(alertText()).toBe('Shumë përpjekje. Provoni pas një minute.')
  })

  it('clears the session and shows an error when the profile fails', async () => {
    stubFetch(json(200, { accessToken: 'staff.tok', expiresAtUtc: inFifteenMinutes() }), json(500, { title: 'Error' }))
    await renderRoutes(m, routes, '/staff/login')

    await submit()

    expect(alertText()).toBe('Hyrja u krye, por profili nuk u ngarkua. Provoni përsëri.')
    expect(getToken()).toBeNull()
    expect(m.container.textContent).not.toContain('/staff')
  })

  it('shows a connection error when the network fails', async () => {
    stubFetch(() => Promise.reject(new TypeError('Failed to fetch')))
    await renderRoutes(m, routes, '/staff/login')

    await submit()

    expect(alertText()).toBe('Gabim në lidhje me serverin. Provoni përsëri.')
    expect(button(m.container, 'Hyr').disabled).toBe(false)
  })

  it('says the session expired when sent back with the expired state', async () => {
    const { createMemoryRouter, RouterProvider } = await import('react-router')
    const router = createMemoryRouter(routes, {
      initialEntries: [{ pathname: '/staff/login', state: { expired: true } }],
    })
    await act(async () => m.root.render(<RouterProvider router={router} />))

    expect(m.container.querySelector('[role=status]')?.textContent).toBe('Sesioni skadoi. Hyni përsëri.')
  })

  it('goes straight to /staff with a session and a profile', async () => {
    saveSession('staff.tok', inFifteenMinutes())
    saveProfile(testProfile())

    await renderRoutes(m, routes, '/staff/login')

    expect(m.container.textContent).toBe('/staff')
  })
})
