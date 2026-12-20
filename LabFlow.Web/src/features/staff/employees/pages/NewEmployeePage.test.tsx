import { act } from 'react'
import { Link } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { button, inFifteenMinutes, mount, renderRoutes, typeInto, unmount, type Mounted } from '../../../portal/testUtils'
import { callsTo, choose, routeFetch, status } from '../../samples/testRoutes'
import { clearSession, saveProfile, saveSession } from '../../session'
import { testProfile } from '../../testData'
import { NewEmployeePage } from './NewEmployeePage'

let m: Mounted
const routes = [
  { path: '/staff/employees/new', element: <NewEmployeePage /> },
  {
    path: '/staff/employees',
    element: (
      <>
        <p>employees list</p>
        <Link to="/staff/employees/new">again</Link>
      </>
    ),
  },
]
const secret = 'Tmp-Pass-9x!Qz'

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

const input = (id: string) => m.container.querySelector<HTMLInputElement>(`#${id}`)!

async function fill() {
  await act(async () => typeInto(input('new-personal-number'), ' 1234567890 '))
  await act(async () => typeInto(input('new-full-name'), 'Drita Berisha'))
  await act(async () => typeInto(input('new-email'), 'drita@labflow.test'))
  await act(async () => choose(m.container.querySelector<HTMLSelectElement>('#new-role')!, 'LabEmployee'))
  await act(async () => button(m.container, 'Krijo punonjësin').click())
}

describe('NewEmployeePage', () => {
  it('creates the employee and shows the temporary password once, kept nowhere', async () => {
    const log = vi.spyOn(console, 'log')
    const fetchMock = routeFetch({ 'POST /api/employees': status(201, { employeeId: 40, temporaryPassword: secret }) })
    await renderRoutes(m, routes, '/staff/employees/new')

    await fill()

    await vi.waitFor(() => expect(m.container.querySelector('[data-testid=temporary-password]')).not.toBeNull())
    expect(m.container.textContent).toContain(`Fjalëkalimi i përkohshëm: ${secret}`)
    expect(m.container.textContent).toContain('Shfaqet vetëm një herë. Jepja punonjësit dhe kërkoji ta ndryshojë menjëherë.')
    expect(JSON.parse(String(callsTo(fetchMock, 'POST /api/employees')[0][1]?.body))).toEqual({
      personalNumber: '1234567890',
      fullName: 'Drita Berisha',
      email: 'drita@labflow.test',
      role: 'LabEmployee',
      specialization: null,
    })
    expect(JSON.stringify(window.sessionStorage)).not.toContain(secret)
    expect(JSON.stringify(window.localStorage)).not.toContain(secret)
    expect(window.location.href).not.toContain(secret)
    expect(log.mock.calls.flat().join(' ')).not.toContain(secret)

    // Leaving the page and coming back: the password is gone.
    await act(async () => m.container.querySelector<HTMLAnchorElement>('a[href="/staff/employees"]')!.click())
    expect(m.container.textContent).toContain('employees list')
    await act(async () => m.container.querySelector<HTMLAnchorElement>('a[href="/staff/employees/new"]')!.click())
    expect(m.container.textContent).not.toContain(secret)
    expect(input('new-full-name').value).toBe('')
  })

  it('copies the password', async () => {
    const writeText = vi.fn(async () => {})
    vi.stubGlobal('navigator', { ...navigator, clipboard: { writeText } })
    routeFetch({ 'POST /api/employees': status(201, { employeeId: 40, temporaryPassword: secret }) })
    await renderRoutes(m, routes, '/staff/employees/new')
    await fill()
    await vi.waitFor(() => expect(m.container.querySelector('[data-testid=temporary-password]')).not.toBeNull())

    await act(async () => button(m.container, 'Kopjo').click())

    expect(writeText).toHaveBeenCalledWith(secret)
    expect(m.container.textContent).toContain('Fjalëkalimi u kopjua.')
  })

  it('names a duplicate personal number (409) and a 403', async () => {
    routeFetch({
      'POST /api/employees': status(409, {
        status: 409,
        title: 'Conflict',
        detail: "An employee with personal number '1234567890' already exists.",
      }),
    })
    await renderRoutes(m, routes, '/staff/employees/new')
    await fill()
    await vi.waitFor(() =>
      expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Ekziston tashmë një punonjës me këtë numër personal.'),
    )

    unmount(m)
    m = mount()
    routeFetch({ 'POST /api/employees': status(403, { status: 403, title: 'Forbidden' }) })
    await renderRoutes(m, routes, '/staff/employees/new')
    await fill()
    await vi.waitFor(() => expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Nuk keni leje për këtë veprim.'))
  })
})
