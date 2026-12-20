import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { clearSession, getToken, saveSession } from '../session'
import { button, inFifteenMinutes, json, mount, renderRoutes, stubFetch, typeInto, unmount, Where, type Mounted } from '../testUtils'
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
    expect(m.container.textContent).toContain('Raporti shfaqet këtu pasi laboratori ta lëshojë; do të merrni SMS.')
    expect(m.container.querySelector('#report-search')).toBeNull()
  })

  it('searches by number, filters by real year, sorts, counts and clears the filters', async () => {
    stubFetch(
      json(200, [
        { reportId: 3, reportNumber: 'RPT-2026-0003', status: 'Issued', issuedAt: '2026-12-01T10:00:00Z' },
        { reportId: 2, reportNumber: 'RPT-2026-0002', status: 'Issued', issuedAt: '2026-02-01T10:00:00Z' },
        { reportId: 1, reportNumber: 'RPT-2025-0001', status: 'Issued', issuedAt: '2025-05-01T10:00:00Z' },
      ]),
    )
    await renderRoutes(m, routes, '/portal/reports')
    await vi.waitFor(() => expect(m.container.querySelectorAll('tbody tr')).toHaveLength(3))
    const numbers = () => [...m.container.querySelectorAll('tbody .report-number')].map((td) => td.textContent)
    const summary = () => m.container.querySelector('.list-summary')?.textContent
    const select = (id: string, value: string) =>
      act(async () => {
        const el = m.container.querySelector<HTMLSelectElement>(id)!
        el.value = value
        el.dispatchEvent(new Event('change', { bubbles: true }))
      })

    expect(m.container.querySelector('label[for=report-search]')?.textContent).toBe('Kërko sipas numrit të raportit')
    expect([...m.container.querySelectorAll('#report-year option')].map((o) => o.textContent)).toEqual(['Të gjitha vitet', '2026', '2025'])
    expect(summary()).toBe('U shfaqën 3 nga 3 raporte')
    expect(() => button(m.container, 'Pastro filtrat')).toThrow()

    await select('#report-year', '2026')
    expect(numbers()).toEqual(['RPT-2026-0003', 'RPT-2026-0002'])
    await select('#report-order', 'oldest')
    expect(numbers()).toEqual(['RPT-2026-0002', 'RPT-2026-0003'])
    expect(summary()).toBe('U shfaqën 2 nga 3 raporte')

    await act(async () => typeInto(m.container.querySelector<HTMLInputElement>('#report-search')!, '9999'))
    expect(m.container.querySelector('tbody')).toBeNull()
    expect(m.container.textContent).toContain('Asnjë raport nuk përputhet me kërkimin.')
    expect(m.container.textContent).not.toContain('Nuk keni raporte të gatshme.')

    await act(async () => button(m.container, 'Pastro filtrat').click())
    expect(numbers()).toEqual(['RPT-2026-0003', 'RPT-2026-0002', 'RPT-2025-0001'])
    expect(m.container.querySelector<HTMLInputElement>('#report-search')!.value).toBe('')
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
