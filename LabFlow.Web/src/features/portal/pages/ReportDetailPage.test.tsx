import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { clearSession, saveSession } from '../session'
import { inFifteenMinutes, json, mount, renderRoutes, stubFetch, unmount, Where, type Mounted } from '../testUtils'
import { ReportDetailPage } from './ReportDetailPage'

let m: Mounted
const routes = [
  { path: '/portal', element: <Where /> },
  { path: '/portal/reports/:id', element: <ReportDetailPage /> },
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

describe('ReportDetailPage', () => {
  it('shows the report and its results, with "—" for empty fields', async () => {
    const fetchMock = stubFetch(
      json(200, {
        reportId: 5,
        reportNumber: 'RPT-2026-0005',
        issuedAt: '2026-03-15T12:00:00Z',
        results: [
          { analysisTypeCode: 'GLU', analysisTypeName: 'Glukoza', value: '5.4', unit: 'mmol/L', normalRange: '3.9–5.6', interpretation: 'Normal' },
          { analysisTypeCode: 'BG', analysisTypeName: 'Grupi i gjakut', value: 'A+', unit: null, normalRange: null, interpretation: null },
        ],
      }),
    )

    await renderRoutes(m, routes, '/portal/reports/5')
    await vi.waitFor(() => expect(m.container.textContent).toContain('RPT-2026-0005'))

    expect(fetchMock.mock.calls[0][0]).toBe('/api/portal/reports/5')
    expect([...m.container.querySelectorAll('th')].map((th) => th.textContent)).toEqual([
      'Analiza',
      'Vlera',
      'Njësia',
      'Intervali normal',
      'Interpretimi',
    ])
    const rows = [...m.container.querySelectorAll('tbody tr')].map((tr) =>
      [...tr.querySelectorAll('td')].map((td) => td.textContent),
    )
    expect(rows).toEqual([
      ['GlukozaGLU', '5.4', 'mmol/L', '3.9–5.6', 'Normal'],
      ['Grupi i gjakutBG', 'A+', '—', '—', '—'],
    ])
    expect(m.container.querySelector('small')?.textContent).toBe('GLU')
    expect(m.container.textContent).toMatch(/15\.03\.2026 \d{2}:\d{2}/)
    expect(m.container.textContent).toContain('Rezultatet duhet të interpretohen nga mjeku juaj.')
    expect(m.container.querySelector('a')?.textContent).toBe('Kthehu te raportet')
    expect(m.container.querySelector('.report-value')?.textContent).toBe('5.4')
    expect(m.container.textContent).toContain('Raport laboratorik')

    const print = vi.fn()
    vi.stubGlobal('print', print)
    const printButton = [...m.container.querySelectorAll('button')].find((b) => b.textContent === 'Printo')!
    printButton.click()
    expect(print).toHaveBeenCalled()
  })

  it('shows "Raporti nuk u gjet." on 404', async () => {
    stubFetch(new Response(null, { status: 404 }))
    await renderRoutes(m, routes, '/portal/reports/99')
    await vi.waitFor(() => expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Raporti nuk u gjet.'))
  })

  it('redirects to /portal on 401', async () => {
    stubFetch(new Response(null, { status: 401 }))
    await renderRoutes(m, routes, '/portal/reports/5')
    await vi.waitFor(() => expect(m.container.textContent).toBe('/portal expired'))
  })
})
