import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { PortalShell } from './PortalShell'
import { clearSession, getToken, saveSession } from './session'
import { button, inFifteenMinutes, mount, renderRoutes, unmount, Where, type Mounted } from './testUtils'

let m: Mounted
const routes = [
  { path: '/portal', element: <Where /> },
  { path: '/portal/login', element: <Where /> },
  {
    path: '/portal',
    element: <PortalShell />,
    children: [
      { path: 'reports', element: <p>reports page</p> },
      { path: 'requests', element: <p>requests page</p> },
    ],
  },
]

beforeEach(() => {
  m = mount()
  saveSession('patient.tok', inFifteenMinutes())
})

afterEach(() => {
  unmount(m)
  clearSession()
})

describe('PortalShell', () => {
  it('shows the tabs with the current one active, and the page below', async () => {
    await renderRoutes(m, routes, '/portal/requests')

    const tabs = [...m.container.querySelectorAll('nav a')]
    expect(tabs.map((a) => [a.textContent, a.getAttribute('href')])).toEqual([
      ['Përmbledhje', '/portal'],
      ['Raportet e mia', '/portal/reports'],
      ['Analizat e mia', '/portal/requests'],
      ['Historiku i analizave', '/portal/history'],
    ])
    expect(m.container.querySelector('nav a[aria-current=page]')?.textContent).toBe('Analizat e mia')
    expect(m.container.textContent).toContain('requests page')
    expect(m.container.textContent).toContain('Portali i pacientit')

    await act(async () => (tabs[1] as HTMLAnchorElement).click())
    expect(m.container.textContent).toContain('reports page')
  })

  it('"Dil" clears the session and goes to /portal/login', async () => {
    await renderRoutes(m, routes, '/portal/reports')

    await act(async () => button(m.container, 'Dil').click())

    expect(getToken()).toBeNull()
    expect(m.container.textContent).toBe('/portal/login')
  })
})
