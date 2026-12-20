import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { button, inFifteenMinutes, mount, renderRoutes, unmount, Where, type Mounted } from '../portal/testUtils'
import { navItemsFor, staffNavItems, type StaffNavItem } from './nav'
import { clearSession, getProfile, getToken, saveProfile, saveSession } from './session'
import { StaffLayout } from './StaffLayout'
import { testProfile } from './testData'

let m: Mounted
const routes = [
  { path: '/staff/login', element: <Where /> },
  {
    path: '/staff',
    element: <StaffLayout />,
    children: [
      { index: true, element: <p>home page</p> },
      { path: 'employees', element: <p>employees page</p> },
      { path: 'worklist', element: <p>worklist page</p> },
    ],
  },
]
const extraItems: StaffNavItem[] = [
  { to: '/staff/employees', label: 'Punonjësit', roles: ['Administrator'] },
  { to: '/staff/worklist', label: 'Lista e punës', roles: ['Technician', 'Administrator'] },
]

beforeEach(() => {
  m = mount()
  saveSession('staff.tok', inFifteenMinutes())
  staffNavItems.push(...extraItems)
})

afterEach(() => {
  unmount(m)
  staffNavItems.splice(staffNavItems.length - extraItems.length, extraItems.length)
  clearSession()
  window.sessionStorage.clear()
})

const links = () => [...m.container.querySelectorAll('nav a')].map((a) => [a.textContent, a.getAttribute('href')])

describe('StaffLayout', () => {
  it('shows the name, the Albanian role label and the items of the role', async () => {
    saveProfile(testProfile({ role: 'Technician', fullName: 'Driton Gashi' }))

    await renderRoutes(m, routes, '/staff/worklist')

    expect(m.container.textContent).toContain('Driton Gashi')
    expect(m.container.textContent).toContain('Teknik')
    expect(links()).toEqual([
      ['Ballina', '/staff'],
      ['Mostrat', '/staff/samples'],
      ['Lista e punës', '/staff/worklist'],
    ])
    expect(m.container.querySelector('nav a[aria-current=page]')?.textContent).toBe('Lista e punës')
    expect(m.container.textContent).toContain('worklist page')
  })

  it('shows every item to an administrator and only the open ones to a lab employee', async () => {
    saveProfile(testProfile({ role: 'Administrator' }))
    await renderRoutes(m, routes, '/staff')
    expect(links().map(([label]) => label)).toEqual(['Ballina', 'Mostrat', 'Punonjësit', 'Lista e punës'])
    expect(m.container.textContent).toContain('Administrator')
    expect(m.container.querySelector('nav a[aria-current=page]')?.textContent).toBe('Ballina')

    expect(navItemsFor('LabEmployee').map((i) => i.label)).toEqual(['Ballina', 'Mostrat'])
    expect(navItemsFor(null).map((i) => i.label)).toEqual(['Ballina'])
  })

  it('logs out with "Dil"', async () => {
    saveProfile(testProfile())
    await renderRoutes(m, routes, '/staff')
    expect(m.container.textContent).toContain('Laborant')

    await act(async () => button(m.container, 'Dil').click())

    expect(m.container.textContent).toBe('/staff/login')
    expect(getToken()).toBeNull()
    expect(getProfile()).toBeNull()
  })
})
