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
      { path: 'extra-admin', element: <p>admin extra page</p> },
      { path: 'extra-shared', element: <p>shared extra page</p> },
    ],
  },
]
const extraItems: StaffNavItem[] = [
  { to: '/staff/extra-admin', label: 'Vetëm admin', roles: ['Administrator'] },
  { to: '/staff/extra-shared', label: 'Teknik dhe admin', roles: ['Technician', 'Administrator'] },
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

    await renderRoutes(m, routes, '/staff/extra-shared')

    expect(m.container.textContent).toContain('Driton Gashi')
    expect(m.container.textContent).toContain('Teknik')
    expect(links()).toEqual([
      ['Ballina', '/staff'],
      ['Mostrat', '/staff/samples'],
      ['Lista ime e punës', '/staff/worklist'],
      ['Validimi', '/staff/validation'],
      ['Teknik dhe admin', '/staff/extra-shared'],
    ])
    expect(m.container.querySelector('nav a[aria-current=page]')?.textContent).toBe('Teknik dhe admin')
    expect(m.container.textContent).toContain('shared extra page')
  })

  it('shows every item to an administrator and only the open ones to a lab employee', async () => {
    saveProfile(testProfile({ role: 'Administrator' }))
    await renderRoutes(m, routes, '/staff')
    expect(links().map(([label]) => label)).toEqual([
      'Ballina',
      'Mostrat',
      'Lista e punës e punonjësit',
      'Punonjësit',
      'Vetëm admin',
      'Teknik dhe admin',
    ])
    expect(m.container.textContent).toContain('Administrator')
    expect(m.container.querySelector('nav a[aria-current=page]')?.textContent).toBe('Ballina')

    expect(navItemsFor('LabEmployee').map((i) => i.label)).toEqual(['Ballina', 'Mostrat', 'Lista e punës e punonjësit'])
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
