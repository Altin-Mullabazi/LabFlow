import { act } from 'react'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { button, inFifteenMinutes, mount, renderRoutes, unmount, Where, type Mounted } from '../../../portal/testUtils'
import { callsTo, ok, routeFetch, status } from '../../samples/testRoutes'
import { clearSession, saveProfile, saveSession } from '../../session'
import { testProfile } from '../../testData'
import type { WorklistItem } from '../types'
import { MyWorklistPage } from './MyWorklistPage'

let m: Mounted
const routes = [
  { path: '/staff/worklist', element: <MyWorklistPage /> },
  { path: '/staff/login', element: <Where /> },
  { path: '/staff/processes/:id/result', element: <Where /> },
]

const item = (processId: number, overrides: Partial<WorklistItem> = {}): WorklistItem => ({
  processId,
  sampleId: 5,
  requestedAnalysisId: processId + 100,
  status: 'Assigned',
  priority: 'Routine',
  analysisTypeCode: `A${processId}`,
  analysisTypeName: `Analiza ${processId}`,
  ...overrides,
})

const page = (n: number, from = 1) => Array.from({ length: n }, (_, i) => item(from + i))
const url = (p: number) => `GET /api/employees/20/worklist?page=${p}&pageSize=20`

beforeEach(() => {
  m = mount()
  saveSession('staff.tok', inFifteenMinutes())
  // The employee id comes from the profile (20), not from the token.
  saveProfile(testProfile({ role: 'Technician', employeeId: 20 }))
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
})

const rows = () =>
  [...m.container.querySelectorAll('tbody tr')].map((r) => [...r.querySelectorAll('td')].map((td) => td.textContent))

describe('MyWorklistPage', () => {
  it('keeps the order of the server, marks urgent work with text and asks with the own id', async () => {
    const fetchMock = routeFetch({
      [url(1)]: ok([
        item(9, { priority: 'Urgent', status: 'Processing' }),
        item(3, { priority: 'Routine' }),
      ]),
    })
    await renderRoutes(m, routes, '/staff/worklist')
    await vi.waitFor(() => expect(rows()).toHaveLength(2))

    expect(rows()).toEqual([
      ['Analiza 9 A9', 'Mostra 5', 'Urgjente', 'Në procesim', 'Regjistro rezultatin'],
      ['Analiza 3 A3', 'Mostra 5', 'Rutinë', 'I caktuar', 'Fillo'],
    ])
    expect(m.container.querySelector('.priority-urgent')?.textContent).toBe('Urgjente')
    expect(m.container.querySelector('a[href="/staff/samples/5"]')).not.toBeNull()
    expect(callsTo(fetchMock, url(1))).toHaveLength(1)
    // Only one page: no paging.
    expect(m.container.textContent).not.toContain('Faqja 1')
  })

  it('pages with Para and Pas', async () => {
    routeFetch({ [url(1)]: ok(page(20)), [url(2)]: ok(page(3, 21)) })
    await renderRoutes(m, routes, '/staff/worklist')
    await vi.waitFor(() => expect(rows()).toHaveLength(20))
    expect(button(m.container, 'Para').disabled).toBe(true)

    await act(async () => button(m.container, 'Pas').click())
    await vi.waitFor(() => expect(rows()).toHaveLength(3))
    expect(m.container.textContent).toContain('Faqja 2')
    expect(button(m.container, 'Pas').disabled).toBe(true)

    await act(async () => button(m.container, 'Para').click())
    await vi.waitFor(() => expect(rows()).toHaveLength(20))
  })

  it('starts an assigned process and reloads the list', async () => {
    let started = false
    const fetchMock = routeFetch({
      [url(1)]: () => ok([item(3, { status: started ? 'Processing' : 'Assigned' })])(),
      'POST /api/analysis-processes/3/start': () => {
        started = true
        return status(204)()
      },
    })
    await renderRoutes(m, routes, '/staff/worklist')
    await vi.waitFor(() => expect(rows()).toHaveLength(1))

    await act(async () => button(m.container, 'Fillo').click())

    await vi.waitFor(() => expect(rows()[0][3]).toBe('Në procesim'))
    expect(m.container.textContent).toContain('Analiza A3 u fillua.')
    expect(callsTo(fetchMock, 'POST /api/analysis-processes/3/start')).toHaveLength(1)
  })

  it('opens the result form of a running process', async () => {
    routeFetch({ [url(1)]: ok([item(9, { status: 'Processing' })]) })
    await renderRoutes(m, routes, '/staff/worklist')
    await vi.waitFor(() => expect(rows()).toHaveLength(1))

    await act(async () => m.container.querySelector<HTMLAnchorElement>('a[href="/staff/processes/9/result"]')!.click())

    expect(m.container.textContent).toBe('/staff/processes/9/result')
  })

  it('shows the empty state, and the notice given back by the result form', async () => {
    routeFetch({ [url(1)]: ok([]) })
    const router = createMemoryRouter(routes, {
      initialEntries: [{ pathname: '/staff/worklist', state: { notice: 'Rezultati u regjistrua. Pret validim nga një teknik tjetër.' } }],
    })
    await act(async () => m.root.render(<RouterProvider router={router} />))

    await vi.waitFor(() => expect(m.container.textContent).toContain("Nuk keni analiza për t'u kryer."))
    expect(m.container.textContent).toContain('Rezultati u regjistrua. Pret validim nga një teknik tjetër.')
  })

  it('goes to the login page with the expired state on 401', async () => {
    routeFetch({ [url(1)]: status(401, { status: 401, title: 'Unauthorized' }) })
    await renderRoutes(m, routes, '/staff/worklist')

    await vi.waitFor(() => expect(m.container.textContent).toBe('/staff/login expired'))
  })
})
