import { vi } from 'vitest'

/** Answers one request; called anew for every call, so each gets a fresh Response. */
export type Handler = (init?: RequestInit) => Response | Promise<Response>

/**
 * Stubs fetch with answers by "METHOD path" (e.g. "GET /api/samples/5"). A request without a route fails like a
 * network error, so a test sees calls it did not expect.
 */
export function routeFetch(routes: Record<string, Handler>) {
  const fetchMock = vi.fn(async (path: string, init?: RequestInit) => {
    const key = `${init?.method ?? 'GET'} ${path}`
    const handler = routes[key]
    if (!handler) throw new TypeError(`unexpected ${key}`)
    return handler(init)
  })
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

/** The calls of a route, as [path, init] pairs. */
export function callsTo(fetchMock: ReturnType<typeof routeFetch>, key: string) {
  return fetchMock.mock.calls.filter(([path, init]) => `${init?.method ?? 'GET'} ${path}` === key)
}

export const ok = (body: unknown) => () =>
  new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } })

export const status = (code: number, body?: unknown) => () =>
  body === undefined
    ? new Response(null, { status: code })
    : new Response(JSON.stringify(body), { status: code, headers: { 'Content-Type': 'application/problem+json' } })

/** Sets a select's value so React sees the change. */
export function choose(select: HTMLSelectElement, value: string) {
  const setter = Object.getOwnPropertyDescriptor(HTMLSelectElement.prototype, 'value')!.set!
  setter.call(select, value)
  select.dispatchEvent(new Event('change', { bubbles: true }))
}
