import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { mount, renderRoutes, unmount, type Mounted } from '../../features/portal/testUtils'
import { HomePage } from './HomePage'

// The API status moved from this page to the footer of the Layout (see Layout.test.tsx).

let m: Mounted

beforeEach(() => {
  m = mount()
})

afterEach(() => unmount(m))

describe('HomePage', () => {
  it('shows the hero with the two entry points and sets the tab title', async () => {
    await renderRoutes(m, [{ path: '/', element: <HomePage /> }], '/')

    expect(m.container.querySelector('h1')?.textContent).toBe('Laboratori juaj, i organizuar.')
    const links = [...m.container.querySelectorAll('a')].map((a) => [a.textContent, a.getAttribute('href')])
    expect(links).toEqual([
      ['Hyr në portalin e pacientit', '/portal'],
      ['Hyrja e stafit', '/staff'],
    ])
    expect(document.title).toBe('Kryefaqja · LabFlow')
  })

  it('explains the features and the four steps, without calling the API', async () => {
    await renderRoutes(m, [{ path: '/', element: <HomePage /> }], '/')

    const cards = [...m.container.querySelectorAll('.feature h3')].map((h) => h.textContent)
    expect(cards).toEqual(['Raportet e tua', 'Ndiq analizat', 'E sigurt'])
    const steps = [...m.container.querySelectorAll('.steps li h3')].map((h) => h.textContent)
    expect(steps).toEqual([
      'Hapi 1: Regjistrimi te laboratori',
      'Hapi 2: Marrja e mostrës',
      'Hapi 3: Analiza dhe validimi',
      'Hapi 4: Raporti i gatshëm me SMS',
    ])
  })
})
