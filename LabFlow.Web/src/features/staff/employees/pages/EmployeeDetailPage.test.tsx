import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { button, inFifteenMinutes, mount, renderRoutes, typeInto, unmount, type Mounted } from '../../../portal/testUtils'
import { callsTo, choose, ok, routeFetch, status, type Handler } from '../../samples/testRoutes'
import { clearSession, saveProfile, saveSession } from '../../session'
import { testProfile } from '../../testData'
import type { EmployeeDetail } from '../types'
import { EmployeeDetailPage } from './EmployeeDetailPage'

let m: Mounted
const routes = [{ path: '/staff/employees/:id', element: <EmployeeDetailPage /> }]
const base: EmployeeDetail = {
  employeeId: 20,
  personalNumber: '1234567890',
  fullName: 'Driton Gashi',
  email: 'driton@labflow.test',
  role: 'Technician',
  specialization: 'Hematologji',
  isActive: true,
  canReopenAnalysis: false,
}

beforeEach(() => {
  m = mount()
  saveSession('staff.tok', inFifteenMinutes())
  saveProfile(testProfile({ role: 'Administrator', employeeId: 1 }))
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

/** The employee answers come from `states` in turn (the last one repeats). */
async function open(states: EmployeeDetail[], extra: Record<string, Handler> = {}) {
  let i = 0
  const fetchMock = routeFetch({
    'GET /api/employees/20': () => ok(states[Math.min(i++, states.length - 1)])(),
    ...extra,
  })
  await renderRoutes(m, routes, '/staff/employees/20')
  await vi.waitFor(() => expect(m.container.querySelector('h1')?.textContent).toBe('Driton Gashi'))
  return fetchMock
}

const alertText = () => m.container.querySelector('[role=alert]')?.textContent
const body = (fetchMock: ReturnType<typeof routeFetch>, key: string) => JSON.parse(String(callsTo(fetchMock, key)[0][1]?.body))

describe('EmployeeDetailPage', () => {
  it('saves the edited profile', async () => {
    const fetchMock = await open([base], { 'PUT /api/employees/20': status(204) })

    await act(async () => typeInto(m.container.querySelector<HTMLInputElement>('#edit-specialization')!, '  '))
    await act(async () => button(m.container, 'Ruaj ndryshimet').click())

    await vi.waitFor(() => expect(m.container.textContent).toContain('Profili u ruajt.'))
    expect(body(fetchMock, 'PUT /api/employees/20')).toEqual({
      fullName: 'Driton Gashi',
      email: 'driton@labflow.test',
      specialization: null,
    })
  })

  it('changes the role after confirmation', async () => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValueOnce(false).mockReturnValue(true)
    const fetchMock = await open([base, { ...base, role: 'LabEmployee' }], { 'POST /api/employees/20/role': status(204) })

    await act(async () => choose(m.container.querySelector<HTMLSelectElement>('#edit-role')!, 'LabEmployee'))
    await act(async () => button(m.container, 'Ndrysho rolin').click())
    expect(confirm.mock.calls[0][0]).toContain('Laborant')
    expect(callsTo(fetchMock, 'POST /api/employees/20/role')).toHaveLength(0)

    await act(async () => button(m.container, 'Ndrysho rolin').click())
    await vi.waitFor(() => expect(m.container.textContent).toContain('Roli u ndryshua.'))
    expect(body(fetchMock, 'POST /api/employees/20/role')).toEqual({ role: 'LabEmployee' })
    expect(m.container.querySelector('.page-subtitle')?.textContent).toContain('Laborant')
  })

  it('grants the reopen permission after confirmation', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    const fetchMock = await open([base, { ...base, canReopenAnalysis: true }], {
      'POST /api/employees/20/permissions': status(204),
    })

    const toggle = () => m.container.querySelector<HTMLInputElement>('input[role=switch]')!
    expect(toggle().checked).toBe(false)
    await act(async () => toggle().click())

    await vi.waitFor(() => expect(m.container.textContent).toContain('Leja u dha.'))
    expect(body(fetchMock, 'POST /api/employees/20/permissions')).toEqual({ permission: 'CanReopenAnalysis', granted: true })
    expect(toggle().checked).toBe(true)
  })

  it('deactivates after a confirmation that explains the consequence', async () => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValueOnce(false).mockReturnValue(true)
    const fetchMock = await open([base, { ...base, isActive: false }], { 'POST /api/employees/20/deactivate': status(204) })

    await act(async () => button(m.container, 'Çaktivizo').click())
    expect(confirm.mock.calls[0][0]).toContain('Nuk do të mund të hyjë më')
    expect(callsTo(fetchMock, 'POST /api/employees/20/deactivate')).toHaveLength(0)

    await act(async () => button(m.container, 'Çaktivizo').click())
    await vi.waitFor(() => expect(m.container.textContent).toContain('Llogaria u çaktivizua.'))
    expect(m.container.textContent).toContain('Joaktiv')
    expect(button(m.container, 'Aktivizo')).toBeTruthy()
  })

  it('explains the refusal to change oneself, a conflict and a 403', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    await open([base], {
      'POST /api/employees/20/deactivate': status(422, {
        status: 422,
        title: 'Business rule violated',
        detail: 'An administrator cannot deactivate their own account.',
      }),
      'POST /api/employees/20/role': status(422, {
        status: 422,
        title: 'Business rule violated',
        detail: 'An administrator cannot change their own role.',
      }),
      'PUT /api/employees/20': status(409, {
        status: 409,
        title: 'Conflict',
        detail: "An employee with email 'x@labflow.test' already exists.",
      }),
      'POST /api/employees/20/permissions': status(403, { status: 403, title: 'Forbidden' }),
    })

    await act(async () => button(m.container, 'Çaktivizo').click())
    await vi.waitFor(() => expect(alertText()).toBe('Nuk mund ta çaktivizoni llogarinë tuaj.'))

    await act(async () => choose(m.container.querySelector<HTMLSelectElement>('#edit-role')!, 'Administrator'))
    await act(async () => button(m.container, 'Ndrysho rolin').click())
    await vi.waitFor(() => expect(alertText()).toBe('Nuk mund ta ndryshoni rolin tuaj.'))

    await act(async () => button(m.container, 'Ruaj ndryshimet').click())
    await vi.waitFor(() => expect(alertText()).toBe('Ekziston tashmë një punonjës me këtë email.'))

    await act(async () => m.container.querySelector<HTMLInputElement>('input[role=switch]')!.click())
    await vi.waitFor(() => expect(alertText()).toBe('Nuk keni leje për këtë veprim.'))
  })
})
