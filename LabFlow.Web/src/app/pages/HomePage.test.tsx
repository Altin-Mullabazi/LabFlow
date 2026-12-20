import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { mount, renderRoutes, unmount, type Mounted } from '../../features/portal/testUtils'
import { HomePage } from './HomePage'

let m: Mounted
beforeEach(() => { m = mount() })
afterEach(() => unmount(m))

describe('HomePage', () => {
  it('shows the clinical patient and staff entry points', async () => {
    await renderRoutes(m, [{ path: '/', element: <HomePage /> }], '/')
    expect(m.container.querySelector('h1')?.textContent).toBe('Portali i laboratorit')
    expect([...m.container.querySelectorAll('a')].map((a) => a.getAttribute('href'))).toEqual(['/portal', '/staff'])
    expect(document.title).toBe('Kryefaqja · LabFlow')
  })
  it('shows all four laboratory steps without calling the API', async () => {
    await renderRoutes(m, [{ path: '/', element: <HomePage /> }], '/')
    expect(m.container.querySelectorAll('.how-it-works li')).toHaveLength(4)
    expect(m.container.textContent).toContain('Privatësia')
  })
})
