import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { inFifteenMinutes, mount, renderRoutes, typeInto, unmount, type Mounted } from '../../../portal/testUtils'
import { RequireStaff } from '../../RequireStaff'
import { choose, ok, routeFetch, status } from '../../samples/testRoutes'
import { clearSession, saveProfile, saveSession } from '../../session'
import { testProfile } from '../../testData'
import type { EmployeeDetail } from '../types'
import { EmployeesPage } from './EmployeesPage'

let m: Mounted
const routes = [
  {
    path: '/staff/employees',
    element: (
      <RequireStaff allowedRoles={['Administrator']}>
        <EmployeesPage />
      </RequireStaff>
    ),
  },
]

const employee = (id: number, overrides: Partial<EmployeeDetail>): EmployeeDetail => ({
  employeeId: id,
  personalNumber: `PN${id}`,
  fullName: `Employee ${id}`,
  email: `e${id}@labflow.test`,
  role: 'Technician',
  specialization: null,
  isActive: true,
  canReopenAnalysis: false,
  ...overrides,
})

const employees = [
  employee(1, { fullName: 'Arta Krasniqi', role: 'Administrator', email: 'arta@labflow.test' }),
  employee(2, { fullName: 'Driton Gashi', role: 'Technician', specialization: 'Hematologji' }),
  employee(3, { fullName: 'Besa Hoxha', role: 'LabEmployee', isActive: false, email: 'besa@lab.test' }),
]

function signIn(role: string) {
  saveSession('staff.tok', inFifteenMinutes())
  saveProfile(testProfile({ role, employeeId: 1 }))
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

const names = () => [...m.container.querySelectorAll('tbody tr td:first-child')].map((td) => td.textContent)

describe('EmployeesPage', () => {
  it('lists employees with Albanian roles and status, and filters by role, status and text', async () => {
    signIn('Administrator')
    routeFetch({ 'GET /api/employees': ok(employees) })
    await renderRoutes(m, routes, '/staff/employees')
    await vi.waitFor(() => expect(names()).toHaveLength(3))

    const rows = [...m.container.querySelectorAll('tbody tr')].map((r) => [...r.querySelectorAll('td')].map((td) => td.textContent))
    expect(rows[1]).toEqual(['Driton Gashi', 'Teknik', 'e2@labflow.test', 'Aktiv', 'Hematologji'])
    expect(rows[2].slice(1, 4)).toEqual(['Laborant', 'besa@lab.test', 'Joaktiv'])
    // The personal number is not shown in the list.
    expect(m.container.textContent).not.toContain('PN2')

    await act(async () => choose(m.container.querySelector<HTMLSelectElement>('#employee-role')!, 'LabEmployee'))
    expect(names()).toEqual(['Besa Hoxha'])

    await act(async () => m.container.querySelector<HTMLInputElement>('input[type=checkbox]')!.click())
    expect(m.container.textContent).toContain('Asnjë punonjës nuk përputhet me filtrat.')

    await act(async () => choose(m.container.querySelector<HTMLSelectElement>('#employee-role')!, ''))
    await act(async () => typeInto(m.container.querySelector<HTMLInputElement>('#employee-search')!, 'ARTA@'))
    expect(names()).toEqual(['Arta Krasniqi'])
    expect(m.container.querySelector('a[href="/staff/employees/new"]')?.textContent).toBe('Punonjës i ri')
  })

  it('shows "no permission" to anyone but an administrator', async () => {
    signIn('LabEmployee')
    const fetchMock = routeFetch({})
    await renderRoutes(m, routes, '/staff/employees')

    expect(m.container.querySelector('h1')?.textContent).toBe('Nuk keni leje për këtë faqe')
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('shows a 403 of the server and retries', async () => {
    signIn('Administrator')
    let calls = 0
    routeFetch({
      'GET /api/employees': () => (++calls === 1 ? status(403, { status: 403, title: 'Forbidden' })() : ok(employees)()),
    })
    await renderRoutes(m, routes, '/staff/employees')
    await vi.waitFor(() => expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Nuk keni leje për këtë veprim.'))

    await act(async () => [...m.container.querySelectorAll('button')].find((b) => b.textContent?.includes('Provo përsëri'))!.click())
    await vi.waitFor(() => expect(names()).toHaveLength(3))
  })
})
