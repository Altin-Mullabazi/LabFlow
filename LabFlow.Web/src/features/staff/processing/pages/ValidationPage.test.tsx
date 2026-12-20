import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { button, inFifteenMinutes, mount, renderRoutes, unmount, Where, type Mounted } from '../../../portal/testUtils'
import { callsTo, ok, routeFetch, status } from '../../samples/testRoutes'
import { clearSession, saveProfile, saveSession } from '../../session'
import { testProfile } from '../../testData'
import type { PendingResultItem } from '../types'
import { ValidationPage } from './ValidationPage'

let m: Mounted
const routes = [
  { path: '/staff/validation', element: <ValidationPage /> },
  { path: '/staff/login', element: <Where /> },
]
const pending: PendingResultItem = {
  resultId: 900,
  processId: 70,
  requestedAnalysisId: 101,
  value: '5.4',
  unit: 'mmol/L',
  normalRange: '3.9-5.6',
  interpretation: 'Normal',
  analysisTypeCode: 'GLU',
  analysisTypeName: 'Glukoza',
}
const list = 'GET /api/results/pending-validation?page=1&pageSize=20'

beforeEach(() => {
  m = mount()
  saveSession('staff.tok', inFifteenMinutes())
  saveProfile(testProfile({ role: 'Technician', employeeId: 21 }))
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

const alertText = () => m.container.querySelector('[role=alert]')?.textContent

async function show(extra: Parameters<typeof routeFetch>[0] = {}) {
  const fetchMock = routeFetch({ [list]: ok([pending]), ...extra })
  await renderRoutes(m, routes, '/staff/validation')
  await vi.waitFor(() => expect(m.container.querySelector('tbody tr')).not.toBeNull())
  return fetchMock
}

describe('ValidationPage', () => {
  it('lists the results with value, unit, normal range and interpretation', async () => {
    await show()
    const cells = [...m.container.querySelectorAll('tbody td')].slice(0, 4).map((td) => td.textContent)
    expect(cells).toEqual(['Glukoza GLU', '5.4 mmol/L', '3.9-5.6', 'Normal'])
  })

  it('validates only after confirmation', async () => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValueOnce(false).mockReturnValue(true)
    const fetchMock = await show({ 'POST /api/results/900/validate': status(204) })

    await act(async () => button(m.container, 'Valido').click())
    expect(callsTo(fetchMock, 'POST /api/results/900/validate')).toHaveLength(0)
    expect(confirm.mock.calls[0][0]).toContain('5.4 mmol/L')

    await act(async () => button(m.container, 'Valido').click())
    await vi.waitFor(() => expect(m.container.textContent).toContain('Rezultati u validua.'))
    expect(callsTo(fetchMock, 'POST /api/results/900/validate')).toHaveLength(1)
    expect(callsTo(fetchMock, list).length).toBeGreaterThanOrEqual(2)
  })

  it('rejects after a confirmation that explains the reassignment', async () => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(true)
    const fetchMock = await show({ 'POST /api/results/900/reject': status(204) })

    await act(async () => button(m.container, 'Refuzo').click())

    expect(confirm.mock.calls[0][0]).toContain("do të duhet t'i caktohet përsëri")
    await vi.waitFor(() => expect(m.container.textContent).toContain('Rezultati u refuzua.'))
    expect(callsTo(fetchMock, 'POST /api/results/900/reject')).toHaveLength(1)
  })

  it('explains that one cannot validate a result one entered (403)', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    await show({
      'POST /api/results/900/validate': status(403, {
        status: 403,
        title: 'Forbidden',
        detail: 'The employee who entered the result cannot validate or reject it.',
      }),
    })

    await act(async () => button(m.container, 'Valido').click())

    await vi.waitFor(() =>
      expect(alertText()).toBe('Nuk mund ta validoni ose refuzoni rezultatin që e keni regjistruar vetë.'),
    )
  })

  it('shows the detail of a 422', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    await show({
      'POST /api/results/900/reject': status(422, {
        status: 422,
        title: 'Domain rule',
        detail: 'Only an entered result can be reviewed; this result is already Validated.',
      }),
    })

    await act(async () => button(m.container, 'Refuzo').click())

    await vi.waitFor(() =>
      expect(alertText()).toBe(
        'Serveri e refuzoi veprimin: Only an entered result can be reviewed; this result is already Validated.',
      ),
    )
  })

  it('shows the empty state and goes to the login page on 401', async () => {
    routeFetch({ [list]: ok([]) })
    await renderRoutes(m, routes, '/staff/validation')
    await vi.waitFor(() => expect(m.container.textContent).toContain('Nuk ka rezultate që presin validim.'))

    unmount(m)
    m = mount()
    routeFetch({ [list]: status(401, { status: 401, title: 'Unauthorized' }) })
    await renderRoutes(m, routes, '/staff/validation')
    await vi.waitFor(() => expect(m.container.textContent).toBe('/staff/login expired'))
  })
})
