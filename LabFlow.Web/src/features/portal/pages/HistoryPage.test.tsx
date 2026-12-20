import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { clearSession, getToken, saveSession } from '../session'
import { inFifteenMinutes, json, mount, renderRoutes, typeInto, unmount, Where, type Mounted } from '../testUtils'
import { HistoryPage } from './HistoryPage'

let m: Mounted
const routes = [
  { path: '/portal/login', element: <Where /> },
  { path: '/portal/history', element: <HistoryPage /> },
]

const list = [
  { reportId: 2, reportNumber: 'RPT-2026-00002', status: 'Issued', issuedAt: '2026-12-10T08:00:00Z' },
  { reportId: 1, reportNumber: 'RPT-2026-00001', status: 'Issued', issuedAt: '2026-10-12T08:00:00Z' },
]
const details: Record<number, unknown> = {
  1: {
    reportId: 1,
    reportNumber: 'RPT-2026-00001',
    issuedAt: '2026-10-12T08:00:00Z',
    results: [
      { analysisTypeCode: 'GLU', analysisTypeName: 'Glukoza', value: '5.4', unit: 'mmol/L', normalRange: '3.9-6.1', interpretation: null },
      { analysisTypeCode: 'BG', analysisTypeName: 'Grupi i gjakut', value: 'A+', unit: null, normalRange: null, interpretation: null },
    ],
  },
  2: {
    reportId: 2,
    reportNumber: 'RPT-2026-00002',
    issuedAt: '2026-12-10T08:00:00Z',
    results: [
      { analysisTypeCode: 'GLU', analysisTypeName: 'Glukoza', value: '5.8', unit: 'mmol/L', normalRange: '3.9-6.1', interpretation: 'Normale' },
    ],
  },
}

/** Answers by path: the list, then each detail; a missing detail id answers 500. */
function stubApi(overrides: Record<string, () => Response> = {}) {
  const fetchMock = vi.fn(async (path: string) => {
    if (overrides[path]) return overrides[path]()
    if (path === '/api/portal/reports') return json(200, list)
    const id = Number(path.split('/').pop())
    return details[id] ? json(200, details[id]) : new Response(null, { status: 500 })
  })
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

beforeEach(() => {
  m = mount()
  saveSession('patient.tok', inFifteenMinutes())
})

afterEach(() => {
  unmount(m)
  clearSession()
  vi.unstubAllGlobals()
})

const cards = () => [...m.container.querySelectorAll('article.history-card')]
const card = (code: string) => cards().find((c) => c.querySelector('h2 .code')?.textContent === code)!

describe('HistoryPage', () => {
  it('groups the results by analysis with the latest value, the change and a chart for numeric values', async () => {
    const fetchMock = stubApi()
    await renderRoutes(m, routes, '/portal/history')
    await vi.waitFor(() => expect(cards()).toHaveLength(2))

    expect(fetchMock.mock.calls.map((c) => c[0]).sort()).toEqual([
      '/api/portal/reports',
      '/api/portal/reports/1',
      '/api/portal/reports/2',
    ])
    expect(m.container.querySelector('.page-subtitle')?.textContent).toBe(
      'Krahasimi tregon vetëm ndryshimin e vlerave. Rezultatet duhet t’i interpretojë mjeku juaj.',
    )
    expect(document.title).toBe('Historiku i analizave · LabFlow')

    const glu = card('GLU')
    expect(glu.querySelector('h2')?.textContent).toBe('Glukoza GLU')
    expect(glu.querySelector('.history-latest-value')?.textContent).toBe('5.8 mmol/L')
    expect(glu.querySelector('.history-change')?.textContent).toBe('+0,4 nga 12.10.2026')
    expect(glu.querySelector('.badge')?.textContent).toBe('Brenda intervalit')
    const chart = glu.querySelector('svg[role=img]')!
    expect(chart.getAttribute('aria-label')).toMatch(/^Glukoza: 5\.4 mmol\/L më 12\.10\.2026, 5\.8 mmol\/L më 10\.12\.2026\. Intervali normal 3,9–6,1$/)
    expect(chart.querySelector('.history-band')).not.toBeNull()
    expect(glu.querySelectorAll('table.visually-hidden tbody tr')).toHaveLength(2)
    expect([...glu.querySelectorAll('.history-table tbody tr')].map((tr) => [...tr.querySelectorAll('td')].map((td) => td.textContent))).toEqual([
      ['10.12.2026', '5.8', 'mmol/L', '3.9-6.1'],
      ['12.10.2026', '5.4', 'mmol/L', '3.9-6.1'],
    ])
    expect(m.container.textContent).not.toContain('Normale') // the interpretation text is not part of the comparison

    const bg = card('BG')
    expect(bg.querySelector('svg')).toBeNull()
    expect(bg.querySelector('.history-change')).toBeNull()
    expect(bg.querySelector('.badge')).toBeNull()
    expect(bg.querySelectorAll('.history-table tbody tr')).toHaveLength(1)
  })

  it('searches by name or code and sorts by name', async () => {
    stubApi()
    await renderRoutes(m, routes, '/portal/history')
    await vi.waitFor(() => expect(cards()).toHaveLength(2))
    expect(cards().map((c) => c.querySelector('h2 .code')?.textContent)).toEqual(['GLU', 'BG'])

    await act(async () => typeInto(m.container.querySelector<HTMLInputElement>('#history-search')!, 'grupi'))
    expect(cards().map((c) => c.querySelector('h2 .code')?.textContent)).toEqual(['BG'])
    expect(m.container.querySelector('.list-summary')?.textContent).toBe('U shfaqën 1 nga 2 analiza')

    await act(async () => typeInto(m.container.querySelector<HTMLInputElement>('#history-search')!, 'zzz'))
    expect(m.container.textContent).toContain('Asnjë analizë nuk përputhet me kërkimin.')

    await act(async () => typeInto(m.container.querySelector<HTMLInputElement>('#history-search')!, ''))
    const select = m.container.querySelector<HTMLSelectElement>('#history-sort')!
    await act(async () => {
      select.value = 'name'
      select.dispatchEvent(new Event('change', { bubbles: true }))
    })
    expect(cards().map((c) => c.querySelector('h2 .code')?.textContent)).toEqual(['GLU', 'BG'])
    expect(m.container.querySelector('label[for=history-search]')?.textContent).toBe('Kërko analizën')
  })

  it('skips a report that does not load and says so', async () => {
    stubApi({ '/api/portal/reports/2': () => new Response(null, { status: 500 }) })
    await renderRoutes(m, routes, '/portal/history')
    await vi.waitFor(() => expect(cards()).toHaveLength(2))

    expect(m.container.textContent).toContain('Disa raporte s’u ngarkuan.')
    expect(card('GLU').querySelector('.history-latest-value')?.textContent).toBe('5.4 mmol/L')
    expect(card('GLU').querySelector('svg')).toBeNull()
  })

  it('shows the empty state when there are no reports', async () => {
    stubApi({ '/api/portal/reports': () => json(200, []) })
    await renderRoutes(m, routes, '/portal/history')
    await vi.waitFor(() => expect(m.container.textContent).toContain('Nuk ka ende rezultate për t’u krahasuar.'))
    expect(m.container.textContent).toContain('Historiku shfaqet pasi laboratori të lëshojë raporte.')
    expect(m.container.textContent).not.toContain('Disa raporte')
  })

  it('shows an error with "Provo përsëri" when the list fails, which loads again', async () => {
    let fail = true
    stubApi({ '/api/portal/reports': () => (fail ? new Response(null, { status: 500 }) : json(200, list)) })
    await renderRoutes(m, routes, '/portal/history')
    await vi.waitFor(() =>
      expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Gabim në lidhje me serverin. Provoni përsëri.'),
    )

    fail = false
    await act(async () => [...m.container.querySelectorAll('button')].find((b) => b.textContent === 'Provo përsëri')!.click())
    await vi.waitFor(() => expect(cards()).toHaveLength(2))
  })

  it('clears the session and redirects to the login as expired on 401', async () => {
    stubApi({ '/api/portal/reports': () => new Response(null, { status: 401 }) })
    await renderRoutes(m, routes, '/portal/history')
    await vi.waitFor(() => expect(m.container.textContent).toBe('/portal/login expired'))
    expect(getToken()).toBeNull()
  })

  it('loads at most the 20 newest issued reports', async () => {
    const many = Array.from({ length: 25 }, (_, i) => ({
      reportId: i + 1,
      reportNumber: `RPT-2026-${i + 1}`,
      status: 'Issued',
      issuedAt: new Date(Date.UTC(2026, 0, i + 1)).toISOString(),
    }))
    const fetchMock = stubApi({ '/api/portal/reports': () => json(200, many) })
    await renderRoutes(m, routes, '/portal/history')
    await vi.waitFor(() => expect(m.container.querySelector('.page-header')).not.toBeNull())
    await vi.waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(21))

    const ids = fetchMock.mock.calls.map((c) => c[0]).filter((p) => p !== '/api/portal/reports').map((p) => Number(p.split('/').pop()))
    expect(Math.min(...ids)).toBe(6)
  })
})
