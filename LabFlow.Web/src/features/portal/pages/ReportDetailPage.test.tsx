import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { clearSession, saveSession } from '../session'
import { inFifteenMinutes, json, mount, renderRoutes, stubFetch, unmount, Where, type Mounted } from '../testUtils'
import { ReportDetailPage } from './ReportDetailPage'

let m: Mounted
const routes = [{ path: '/portal', element: <Where /> }, { path: '/portal/login', element: <Where /> }, { path: '/portal/reports/:id', element: <ReportDetailPage /> }]
beforeEach(() => { m = mount(); saveSession('patient.tok', inFifteenMinutes()) })
afterEach(() => { unmount(m); clearSession(); vi.unstubAllGlobals() })

describe('ReportDetailPage', () => {
  it('shows a laboratory report, values with their unit, and history column', async () => {
    const fetchMock = stubFetch(json(200, { reportId: 5, reportNumber: 'RPT-2026-0005', issuedAt: '2026-03-15T12:00:00Z', results: [{ analysisTypeCode: 'GLU', analysisTypeName: 'Glukoza', value: '5.4', unit: 'mmol/L', normalRange: '3.9–5.6', interpretation: 'Normal' }] }), json(200, []))
    await renderRoutes(m, routes, '/portal/reports/5')
    await vi.waitFor(() => expect(m.container.textContent).toContain('RPT-2026-0005'))
    expect(fetchMock.mock.calls[0][0]).toBe('/api/portal/reports/5')
    expect(m.container.textContent).toContain('Historiku')
    expect(m.container.querySelector('.report-value')?.textContent).toContain('mmol/L')
  })
  it('shows a not found clinical record on 404', async () => { stubFetch(new Response(null, { status: 404 })); await renderRoutes(m, routes, '/portal/reports/99'); await vi.waitFor(() => expect(m.container.querySelector('[role=alert]')?.textContent).toContain('Raporti nuk u gjet')) })
  it('redirects expired access to the login route', async () => { stubFetch(new Response(null, { status: 401 })); await renderRoutes(m, routes, '/portal/reports/5'); await vi.waitFor(() => expect(m.container.textContent).toBe('/portal/login expired')) })
})
