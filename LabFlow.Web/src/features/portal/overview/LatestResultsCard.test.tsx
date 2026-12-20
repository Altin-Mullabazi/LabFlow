import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { clearSession, saveSession } from '../session'
import { inFifteenMinutes, json, mount, renderRoutes, stubFetch, unmount, type Mounted } from '../testUtils'
import type { ReportSummary } from '../types'
import { LatestResultsCard } from './LatestResultsCard'

let m: Mounted
const reports: ReportSummary[] = [
  { reportId: 1, reportNumber: 'RPT-2026-00001', status: 'Issued', issuedAt: '2026-10-12T08:00:00Z' },
  { reportId: 4, reportNumber: 'RPT-2026-00004', status: 'Issued', issuedAt: '2026-12-10T08:00:00Z' },
  { reportId: 5, reportNumber: 'RPT-2026-00005', status: 'Revoked', issuedAt: '2026-12-15T08:00:00Z' },
]
const detail = {
  reportId: 4,
  reportNumber: 'RPT-2026-00004',
  issuedAt: '2026-12-10T08:00:00Z',
  results: [{ analysisTypeCode: 'GLU', analysisTypeName: 'Glukoza', value: '5.4', unit: 'mmol/L', normalRange: '3.9-6.1', interpretation: 'Normale' }],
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

const render = (list: ReportSummary[]) =>
  renderRoutes(m, [{ path: '/portal', element: <><LatestResultsCard reports={list} /><p>rest of the overview</p></> }], '/portal')

describe('LatestResultsCard', () => {
  it('shows the results of the newest issued report with links', async () => {
    const fetchMock = stubFetch(json(200, detail))
    await render(reports)
    await vi.waitFor(() => expect(m.container.querySelector('tbody tr')).not.toBeNull())

    expect(fetchMock.mock.calls[0][0]).toBe('/api/portal/reports/4')
    expect(m.container.querySelector('h2')?.textContent).toBe('Rezultatet e fundit')
    expect([...m.container.querySelectorAll('th')].map((th) => th.textContent)).toEqual(['Analiza', 'Vlera', 'Intervali normal'])
    expect([...m.container.querySelectorAll('tbody td')].map((td) => td.textContent)).toEqual(['Glukoza GLU', '5.4 mmol/L', '3.9-6.1'])
    const links = [...m.container.querySelectorAll('a')].map((a) => [a.textContent, a.getAttribute('href')])
    expect(links).toEqual([
      ['Historiku i analizave', '/portal/history'],
      ['Hap raportin e plotë', '/portal/reports/4'],
    ])
  })

  it('is not shown when there is no issued report', async () => {
    const fetchMock = stubFetch()
    await render([reports[2]])
    expect(m.container.querySelector('.latest-results')).toBeNull()
    expect(m.container.textContent).toBe('rest of the overview')
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('shows its own error without breaking the rest, and retries', async () => {
    const fetchMock = stubFetch(new Response(null, { status: 500 }), json(200, detail))
    await render(reports)
    await vi.waitFor(() => expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Rezultatet e fundit nuk u ngarkuan.'))
    expect(m.container.textContent).toContain('rest of the overview')

    await act(async () => [...m.container.querySelectorAll('button')].find((b) => b.textContent === 'Provo përsëri')!.click())
    await vi.waitFor(() => expect(m.container.querySelector('tbody tr')).not.toBeNull())
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it('shows a loading status first', async () => {
    let release!: (r: Response) => void
    stubFetch(() => new Promise<Response>((resolve) => (release = resolve)))
    await render(reports)
    expect(m.container.querySelector('[role=status]')?.textContent).toBe('Duke ngarkuar rezultatet e fundit…')
    await act(async () => release(json(200, detail)))
  })
})
