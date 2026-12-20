import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { clearSession, getToken, saveSession } from '../session'
import { inFifteenMinutes, json, mount, renderRoutes, stubFetch, unmount, Where, type Mounted } from '../testUtils'
import { ReportsPage } from './ReportsPage'

let m: Mounted
const routes = [
  { path: '/portal', element: <Where /> },
  { path: '/portal/login', element: <Where /> },
  { path: '/portal/reports', element: <ReportsPage /> },
]

beforeEach(() => {
  m = mount()
  saveSession('patient.tok', inFifteenMinutes())
})

afterEach(() => {
  unmount(m)
  clearSession()
  vi.unstubAllGlobals()
})

describe('ReportsPage', () => {
  it('lists the reports with the patient token and never shows internal ids', async () => {
    const fetchMock = stubFetch(
      json(200, [
        {
          reportId: 5,
          reportNumber: 'RPT-2026-0005',
          requestId: 991,
          status: 'Issued',
          issuedAt: '2026-03-15T12:00:00Z',
          documentLocation: 'reports/secret.pdf',
          resultIds: [771, 772],
        },
      ]),
    )

    await renderRoutes(m, routes, '/portal/reports')
    await vi.waitFor(() => expect(m.container.textContent).toContain('RPT-2026-0005'))

    const headers = [...m.container.querySelectorAll('th')].map((th) => th.textContent)
    expect(headers.slice(0, 2)).toEqual(['Numri i raportit', 'Data e lëshimit'])
    expect(m.container.querySelector('tbody td:nth-child(2)')?.textContent).toMatch(/^15\.03\.2026 \d{2}:\d{2}$/)
    expect(m.container.querySelector('a')?.getAttribute('href')).toBe('/portal/reports/5')
    expect(m.container.querySelector('a')?.textContent).toBe('Shiko')
    expect(m.container.textContent).not.toMatch(/991|771|secret/)
    expect((fetchMock.mock.calls[0][1]!.headers as Record<string, string>).Authorization).toBe('Bearer patient.tok')
  })

  it('shows the empty state', async () => {
    stubFetch(json(200, []))
    await renderRoutes(m, routes, '/portal/reports')
    await vi.waitFor(() => expect(m.container.textContent).toContain('Nuk keni raporte të gatshme.'))
  })

  it('clears the session and redirects to /portal/login on 401', async () => {
    stubFetch(new Response(null, { status: 401 }))
    await renderRoutes(m, routes, '/portal/reports')
    await vi.waitFor(() => expect(m.container.textContent).toBe('/portal/login expired'))
    expect(getToken()).toBeNull()
  })

  it('shows an error on a server failure', async () => {
    stubFetch(new Response(null, { status: 500 }))
    await renderRoutes(m, routes, '/portal/reports')
    await vi.waitFor(() =>
      expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Gabim në lidhje me serverin. Provoni përsëri.'),
    )
  })
})
