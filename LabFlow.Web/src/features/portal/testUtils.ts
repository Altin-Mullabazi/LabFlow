import { act, createElement } from 'react'
import { createRoot, type Root } from 'react-dom/client'
import { createMemoryRouter, RouterProvider, useLocation, type RouteObject } from 'react-router'
import { vi } from 'vitest'

declare global {
  var IS_REACT_ACT_ENVIRONMENT: boolean
}

/** Shows the current path and state, as the target of a redirect. */
export function Where() {
  const location = useLocation()
  const expired = (location.state as { expired?: boolean } | null)?.expired ? ' expired' : ''
  return createElement('p', { 'data-testid': 'where' }, location.pathname + expired)
}

export interface Mounted {
  container: HTMLDivElement
  root: Root
}

export function mount(): Mounted {
  globalThis.IS_REACT_ACT_ENVIRONMENT = true
  const container = document.createElement('div')
  document.body.appendChild(container)
  return { container, root: createRoot(container) }
}

export function unmount({ container, root }: Mounted) {
  act(() => root.unmount())
  container.remove()
}

export async function renderRoutes(m: Mounted, routes: RouteObject[], initialEntry: string) {
  const router = createMemoryRouter(routes, { initialEntries: [initialEntry] })
  await act(async () => m.root.render(createElement(RouterProvider, { router })))
  return router
}

export function json(status: number, body: unknown) {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } })
}

export function stubFetch(...responses: (Response | (() => Promise<Response>))[]) {
  const fetchMock = vi.fn(async (_path: string, _init?: RequestInit) => {
    const next = responses.shift()
    if (!next) throw new Error('unexpected fetch')
    return typeof next === 'function' ? next() : next
  })
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

/** Sets an input's value so React sees the change. */
export function typeInto(input: HTMLInputElement, value: string) {
  const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value')!.set!
  setter.call(input, value)
  input.dispatchEvent(new Event('input', { bubbles: true }))
}

export function button(container: HTMLElement, text: string): HTMLButtonElement {
  const found = [...container.querySelectorAll('button')].find((b) => b.textContent?.startsWith(text))
  if (!found) throw new Error(`no button ${text}`)
  return found
}

export const inFifteenMinutes = () => new Date(Date.now() + 15 * 60_000).toISOString()
