import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { inFifteenMinutes, mount, renderRoutes, unmount, type Mounted } from '../../portal/testUtils'
import { ok, routeFetch, status } from '../samples/testRoutes'
import { clearSession, saveProfile, saveSession } from '../session'
import { testProfile } from '../testData'
import { StaffPage } from './StaffPage'

let m: Mounted
const routes = [{ path: '/staff', element: <StaffPage /> }]

function signIn(role: string, employeeId = 20) {
  saveSession('staff.tok', inFifteenMinutes())
  saveProfile(testProfile({ role, employeeId, fullName: 'Driton Gashi' }))
}

beforeEach(() => {
  m = mount()
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
})

const stats = () =>
  [...m.container.querySelectorAll('[data-testid=stat]')].map((s) => [...s.querySelectorAll('p')].map((p) => p.textContent))
const links = () => [...m.container.querySelectorAll('nav a')].map((a) => a.textContent)

const work = (priority: string) => ({
  processId: Math.random(),
  sampleId: 5,
  requestedAnalysisId: 1,
  status: 'Assigned',
  priority,
  analysisTypeCode: 'X',
  analysisTypeName: 'X',
})

describe('StaffPage', () => {
  it('shows a technician the pending work with urgent count and the results to validate', async () => {
    signIn('Technician')
    routeFetch({
      'GET /api/employees/20/worklist?page=1&pageSize=100': ok([work('Urgent'), work('Routine'), work('Urgent')]),
      'GET /api/results/pending-validation?page=1&pageSize=100': ok([]),
    })
    await renderRoutes(m, routes, '/staff')

    await vi.waitFor(() => expect(stats()).toHaveLength(2))
    expect(stats()).toEqual([
      ['Analiza në pritje', '3', 'urgjente: 2'],
      ['Rezultate për validim', '0'],
    ])
    expect(m.container.textContent).toContain('Mirë se vini, Driton Gashi')
    expect(m.container.textContent).toContain('Teknik')
    expect(links()).toEqual(['Lista ime e punës', 'Validimi', 'Gjej mostër me barkod'])
    expect(m.container.querySelector('a[href="/staff/account"]')?.textContent).toBe('Ndrysho fjalëkalimin')
  })

  it('shows a lab employee links and guidance, without invented numbers or calls', async () => {
    signIn('LabEmployee')
    const fetchMock = routeFetch({})
    await renderRoutes(m, routes, '/staff')

    expect(stats()).toHaveLength(0)
    expect(m.container.querySelector('[role=status]')).toBeNull()
    expect(links()).toEqual(['Regjistro mostër', 'Gjej mostër me barkod', 'Lista e punës e punonjësve'])
    expect(m.container.textContent).toContain('Nisni nga regjistrimi i mostrës')
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('shows an administrator the active employees by role, with zeros', async () => {
    signIn('Administrator', 1)
    routeFetch({
      'GET /api/employees': ok([
        { employeeId: 1, role: 'Administrator', isActive: true },
        { employeeId: 2, role: 'Technician', isActive: true },
        { employeeId: 3, role: 'Technician', isActive: true },
        { employeeId: 4, role: 'Technician', isActive: false },
      ]),
    })
    await renderRoutes(m, routes, '/staff')

    await vi.waitFor(() => expect(stats()).toHaveLength(3))
    expect(stats()).toEqual([
      ['Administrator aktivë', '1'],
      ['Laborant aktivë', '0'],
      ['Teknik aktivë', '2'],
    ])
    expect(links()[0]).toBe('Punonjësit')
  })

  it('shows the error with "Provo përsëri" and loads again', async () => {
    signIn('Administrator', 1)
    let calls = 0
    routeFetch({
      'GET /api/employees': () => (++calls === 1 ? status(500, { status: 500, title: 'Error' })() : ok([])()),
    })
    await renderRoutes(m, routes, '/staff')
    await vi.waitFor(() => expect(m.container.querySelector('[role=alert]')).not.toBeNull())

    await act(async () => [...m.container.querySelectorAll('button')].find((b) => b.textContent?.includes('Provo përsëri'))!.click())

    await vi.waitFor(() => expect(stats().map((s) => s[1])).toEqual(['0', '0', '0']))
  })
})
