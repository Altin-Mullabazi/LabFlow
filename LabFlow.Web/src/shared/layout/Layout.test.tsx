import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mount, renderRoutes, unmount, type Mounted } from '../../features/portal/testUtils'
import { Layout } from './Layout'

let m: Mounted

beforeEach(() => {
  m = mount()
})

afterEach(() => {
  unmount(m)
  vi.unstubAllGlobals()
})

const routes = [
  {
    path: '/',
    element: <Layout />,
    children: [
      { index: true, element: <p>home</p> },
      { path: 'portal', element: <p>portal</p> },
    ],
  },
]

function healthy() {
  const fetchMock = vi.fn(async () => new Response('Healthy', { status: 200, headers: { 'Content-Type': 'text/plain' } }))
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

const menuButton = () => m.container.querySelector<HTMLButtonElement>('.menu-button')!
const nav = () => m.container.querySelector('nav')!

describe('Layout', () => {
  it('starts with a skip link to the main content', async () => {
    healthy()
    await renderRoutes(m, routes, '/')

    const first = m.container.querySelector('a')!
    expect(first.textContent).toBe('Kalo te përmbajtja')
    expect(first.getAttribute('href')).toBe('#content')
    expect(m.container.querySelector('main')?.id).toBe('content')
  })

  it('shows the navigation with the active page marked', async () => {
    healthy()
    await renderRoutes(m, routes, '/portal')

    expect([...nav().querySelectorAll('a')].map((a) => a.textContent)).toEqual(['Kryefaqja', 'Portali i pacientit', 'Stafi'])
    expect(nav().querySelector('a.active')?.textContent).toBe('Portali i pacientit')
    expect(nav().querySelector('a.active')?.getAttribute('aria-current')).toBe('page')
  })

  it('shows the caption under the logo and keeps "Stafi" secondary to the patient portal', async () => {
    healthy()
    await renderRoutes(m, routes, '/')

    expect(m.container.querySelector('.brand')?.textContent).toBe('LabFlowPortali i laboratorit')
    expect(m.container.querySelector('.brand small')?.textContent).toBe('Portali i laboratorit')
    expect(nav().querySelector('.patient-nav-link')?.textContent).toBe('Portali i pacientit')
    expect(nav().querySelector('.staff-nav-link')?.textContent).toBe('Stafi')
  })

  it('opens the mobile menu, closes it with Escape and after navigating', async () => {
    healthy()
    await renderRoutes(m, routes, '/')

    expect(menuButton().getAttribute('aria-expanded')).toBe('false')
    expect(menuButton().getAttribute('aria-controls')).toBe(nav().id)

    await act(async () => menuButton().click())
    expect(menuButton().getAttribute('aria-expanded')).toBe('true')
    expect(nav().classList.contains('open')).toBe(true)

    await act(async () => document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' })))
    expect(menuButton().getAttribute('aria-expanded')).toBe('false')
    expect(nav().classList.contains('open')).toBe(false)

    await act(async () => menuButton().click())
    await act(async () => [...nav().querySelectorAll('a')].find((a) => a.textContent === 'Portali i pacientit')!.click())
    expect(m.container.querySelector('main')?.textContent).toBe('portal')
    expect(menuButton().getAttribute('aria-expanded')).toBe('false')
  })

  it('shows "API gati" in the footer when /health returns 200', async () => {
    const fetchMock = healthy()
    await renderRoutes(m, routes, '/')

    await vi.waitFor(() => expect(m.container.querySelector('footer')?.textContent).toContain('API gati'))
    expect(m.container.querySelector('footer')?.textContent).toContain('Kolegji UBT')
    expect(fetchMock).toHaveBeenCalledWith('/health', expect.anything())
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('shows "API nuk përgjigjet" when /health fails, and checks again on "Provo përsëri"', async () => {
    const fetchMock = vi
      .fn()
      .mockRejectedValueOnce(new TypeError('Failed to fetch'))
      .mockResolvedValueOnce(new Response('Healthy', { status: 200 }))
    vi.stubGlobal('fetch', fetchMock)

    await renderRoutes(m, routes, '/')
    await vi.waitFor(() => expect(m.container.textContent).toContain('API nuk përgjigjet'))

    await act(async () => m.container.querySelector<HTMLButtonElement>('footer button')!.click())

    await vi.waitFor(() => expect(m.container.textContent).toContain('API gati'))
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it('shows "API nuk përgjigjet" when /health returns an error status', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(null, { status: 503 })))

    await renderRoutes(m, routes, '/')

    await vi.waitFor(() => expect(m.container.textContent).toContain('API nuk përgjigjet'))
  })
})
