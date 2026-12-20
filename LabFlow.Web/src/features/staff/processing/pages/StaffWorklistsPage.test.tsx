import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { inFifteenMinutes, mount, renderRoutes, unmount, type Mounted } from '../../../portal/testUtils'
import { callsTo, choose, ok, routeFetch } from '../../samples/testRoutes'
import { clearSession, saveProfile, saveSession } from '../../session'
import { testProfile } from '../../testData'
import { StaffWorklistsPage } from './StaffWorklistsPage'

let m: Mounted
const routes = [{ path: '/staff/worklists', element: <StaffWorklistsPage /> }]

beforeEach(() => {
  m = mount()
  saveSession('staff.tok', inFifteenMinutes())
  saveProfile(testProfile({ role: 'LabEmployee', employeeId: 7 }))
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
})

describe('StaffWorklistsPage', () => {
  it('shows the worklist of the chosen technician, read only', async () => {
    const fetchMock = routeFetch({
      'GET /api/employees/technicians': ok([
        { employeeId: 20, fullName: 'Driton Gashi', specialization: 'Hematologji' },
        { employeeId: 21, fullName: 'Besa Hoxha', specialization: null },
      ]),
      'GET /api/employees/21/worklist?page=1&pageSize=20': ok([
        {
          processId: 70,
          sampleId: 5,
          requestedAnalysisId: 101,
          status: 'Assigned',
          priority: 'Urgent',
          analysisTypeCode: 'GLU',
          analysisTypeName: 'Glukoza',
        },
      ]),
    })
    await renderRoutes(m, routes, '/staff/worklists')
    const select = () => m.container.querySelector<HTMLSelectElement>('#worklist-technician')!
    await vi.waitFor(() => expect(select()).not.toBeNull())
    expect([...select().options].map((o) => o.textContent)).toEqual([
      'Zgjidhni teknikun',
      'Driton Gashi – Hematologji',
      'Besa Hoxha',
    ])

    await act(async () => choose(select(), '21'))

    await vi.waitFor(() => expect(m.container.querySelector('tbody tr')).not.toBeNull())
    expect(m.container.textContent).toContain('Urgjente')
    expect([...m.container.querySelectorAll('tbody button')]).toHaveLength(0)
    expect(m.container.textContent).not.toContain('Regjistro rezultatin')
    expect(callsTo(fetchMock, 'GET /api/employees/21/worklist?page=1&pageSize=20')).toHaveLength(1)
  })
})
