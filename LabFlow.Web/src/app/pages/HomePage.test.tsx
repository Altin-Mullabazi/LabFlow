import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mount, renderRoutes, unmount, type Mounted } from '../../features/portal/testUtils'
import { HomePage } from './HomePage'

let m: Mounted
beforeEach(() => {
  m = mount()
})
afterEach(() => {
  unmount(m)
  vi.unstubAllGlobals()
})

const render = () => renderRoutes(m, [{ path: '/', element: <HomePage /> }], '/')

describe('HomePage', () => {
  it('shows the clinical patient and staff entry points', async () => {
    await render()
    expect(m.container.querySelector('h1')?.textContent).toBe('Portali i laboratorit')
    expect([...m.container.querySelectorAll('a')].map((a) => a.getAttribute('href'))).toEqual(['/portal', '/staff'])
    expect(document.title).toBe('Kryefaqja · LabFlow')
  })

  it('states what the patient can do and when the information appears', async () => {
    await render()
    expect(m.container.querySelector('.home-lead')?.textContent).toBe(
      'Shikoni raportet, ndiqni ecurinë e analizave dhe printoni raportet tuaja.',
    )
    expect(m.container.querySelector('.home-supporting')?.textContent).toBe(
      'Informacioni shfaqet pasi laboratori e regjistron dhe e përpunon kërkesën.',
    )
  })

  it('makes the patient entry the primary action, with the verified number note', async () => {
    await render()
    const entry = m.container.querySelector('.patient-entry')!
    expect(entry.querySelector('h2')?.textContent).toBe('Hyrje për pacientët')
    const login = entry.querySelector('a')!
    expect([login.textContent, login.getAttribute('href'), login.className]).toEqual([
      'Hyr në portal',
      '/portal',
      'btn btn-primary btn-block',
    ])
    expect(entry.querySelector('.patient-entry-note')?.textContent).toBe('Kodi dërgohet vetëm në numrin e verifikuar.')
    expect(entry.textContent).not.toMatch(/minut/)
  })

  it('keeps the staff entry secondary, with an outline button', async () => {
    await render()
    const staff = m.container.querySelector('.staff-entry')!
    expect(staff.querySelector('h2')?.textContent).toBe('Për stafin e laboratorit')
    const button = staff.querySelector('a')!
    expect([button.textContent, button.getAttribute('href'), button.className]).toEqual([
      'Hyrja e stafit',
      '/staff',
      'btn btn-secondary',
    ])
  })

  it('shows the four laboratory steps in order, without calling the API', async () => {
    const fetchMock = vi.fn()
    vi.stubGlobal('fetch', fetchMock)
    await render()
    expect([...m.container.querySelectorAll('.how-it-works li p')].map((p) => p.textContent)).toEqual([
      'Regjistrimi në laborator',
      'Marrja e mostrës',
      'Analiza dhe validimi',
      'Raporti i gatshëm, njoftim me SMS',
    ])
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('orders the sections for one column: intro, patient entry, steps, staff entry', async () => {
    await render()
    const order = [...m.container.querySelector('.home-intro')!.children].map((el) => el.className)
    expect(order).toEqual(['home-copy', 'card patient-entry', 'how-it-works', 'staff-entry'])
  })

  it('no longer has a privacy block', async () => {
    await render()
    expect(m.container.textContent).not.toContain('Privatësia')
    expect(m.container.textContent).not.toContain('Nuk ruhet fjalëkalim')
    expect(m.container.querySelector('.privacy-notice')).toBeNull()
  })
})
