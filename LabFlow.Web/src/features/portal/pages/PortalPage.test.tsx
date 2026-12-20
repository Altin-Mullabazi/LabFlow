import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { clearSession, getToken, saveSession } from '../session'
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
} from '../testUtils'
import { PortalPage } from './PortalPage'

let m: Mounted
const routes = [
  { path: '/portal/login', element: <PortalPage /> },
  { path: '/portal', element: <Where /> },
]
const neutral = 'Nëse numri është i regjistruar dhe telefoni i verifikuar, do të merrni një kod me SMS.'

beforeEach(() => {
  m = mount()
})

afterEach(() => {
  unmount(m)
  clearSession()
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

const input = (id: string) => m.container.querySelector<HTMLInputElement>(`#${id}`)!

async function submitNumber(value = ' 1234567890 ') {
  await act(async () => typeInto(input('personal-number'), value))
  await act(async () => button(m.container, 'Dërgo kodin').click())
}

async function submitCode(value = '123456') {
  await act(async () => typeInto(input('otp-code'), value))
  await act(async () => button(m.container, 'Hyr').click())
}

describe('PortalPage', () => {
  it('shows the neutral message and step 2 after 202, with the trimmed number sent', async () => {
    const fetchMock = stubFetch(new Response(null, { status: 202 }))
    await renderRoutes(m, routes, '/portal/login')

    await submitNumber()

    expect(m.container.querySelector('[role=status]')?.textContent).toBe(neutral)
    const code = input('otp-code')
    expect(code.getAttribute('inputmode')).toBe('numeric')
    expect(code.getAttribute('autocomplete')).toBe('one-time-code')
    expect(code.maxLength).toBe(6)
    expect(m.container.querySelector('[aria-current=step]')?.textContent).toContain('Kodi me SMS')
    expect(document.activeElement).toBe(code)
    expect(m.container.querySelector('label[for=otp-code]')?.textContent).toBe('Kodi nga SMS')
    expect(fetchMock.mock.calls[0][0]).toBe('/api/portal/otp')
    expect(fetchMock.mock.calls[0][1]?.body).toBe('{"personalNumber":"1234567890"}')
  })

  it('saves the session and navigates to the reports on success', async () => {
    const fetchMock = stubFetch(
      new Response(null, { status: 202 }),
      json(200, { accessToken: 'patient.tok', expiresAtUtc: inFifteenMinutes() }),
    )
    await renderRoutes(m, routes, '/portal/login')

    await submitNumber()
    await submitCode(' 123456 ')

    await vi.waitFor(() => expect(m.container.textContent).toBe('/portal'))
    expect(getToken()).toBe('patient.tok')
    expect(fetchMock.mock.calls[1][1]?.body).toBe('{"personalNumber":"1234567890","code":"123456"}')
  })

  it('shows the invalid code message on 403', async () => {
    stubFetch(new Response(null, { status: 202 }), new Response(null, { status: 403 }))
    await renderRoutes(m, routes, '/portal/login')

    await submitNumber()
    await submitCode()

    expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Kodi nuk është i vlefshëm ose ka skaduar.')
    expect(getToken()).toBeNull()
  })

  it('shows the rate limit message on 429 with an empty body', async () => {
    stubFetch(new Response(null, { status: 429 }))
    await renderRoutes(m, routes, '/portal/login')

    await submitNumber()

    expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Shumë kërkesa. Provoni pas një minute.')
    expect(input('personal-number')).not.toBeNull()
  })

  it('shows the server error message on other failures', async () => {
    stubFetch(() => Promise.reject(new TypeError('Failed to fetch')))
    await renderRoutes(m, routes, '/portal/login')

    await submitNumber()

    expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Gabim në lidhje me serverin. Provoni përsëri.')
  })

  it('disables the button while the request runs', async () => {
    let release!: (r: Response) => void
    stubFetch(() => new Promise<Response>((resolve) => (release = resolve)))
    await renderRoutes(m, routes, '/portal/login')

    await submitNumber()
    expect(button(m.container, 'Duke dërguar').disabled).toBe(true)

    await act(async () => release(new Response(null, { status: 202 })))
    expect(button(m.container, 'Hyr').disabled).toBe(false)
  })

  it('keeps resend disabled for 60 s with a countdown, and goes back to step 1', async () => {
    vi.useFakeTimers()
    stubFetch(new Response(null, { status: 202 }), new Response(null, { status: 202 }))
    await renderRoutes(m, routes, '/portal/login')
    await submitNumber()

    const resend = () => button(m.container, 'Dërgo përsëri kodin')
    expect(resend().disabled).toBe(true)
    expect(resend().textContent).toContain('60 s')

    await act(async () => vi.advanceTimersByTime(30_000))
    expect(resend().textContent).toContain('30 s')
    expect(resend().disabled).toBe(true)

    await act(async () => vi.advanceTimersByTime(30_000))
    expect(resend().disabled).toBe(false)
    expect(resend().textContent).toBe('Dërgo përsëri kodin')

    await act(async () => resend().click())
    expect(resend().disabled).toBe(true)

    await act(async () => button(m.container, 'Ndrysho numrin').click())
    expect(input('personal-number').value).toBe('1234567890')
  })

  it('redirects to the overview when a session exists', async () => {
    saveSession('tok', inFifteenMinutes())
    await renderRoutes(m, routes, '/portal/login')
    expect(m.container.textContent).toBe('/portal')
  })
})
