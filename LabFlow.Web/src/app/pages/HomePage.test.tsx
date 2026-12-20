import { act } from 'react'
import { createRoot, type Root } from 'react-dom/client'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { HomePage } from './HomePage'

declare global {
  var IS_REACT_ACT_ENVIRONMENT: boolean
}

let container: HTMLDivElement
let root: Root

beforeEach(() => {
  globalThis.IS_REACT_ACT_ENVIRONMENT = true
  container = document.createElement('div')
  document.body.appendChild(container)
  root = createRoot(container)
})

afterEach(() => {
  act(() => root.unmount())
  container.remove()
  vi.unstubAllGlobals()
})

async function renderHome() {
  await act(async () => root.render(<HomePage />))
}

describe('HomePage', () => {
  it('shows "API gati" when /health returns 200', async () => {
    const fetchMock = vi.fn(async () => new Response('Healthy', { status: 200, headers: { 'Content-Type': 'text/plain' } }))
    vi.stubGlobal('fetch', fetchMock)

    await renderHome()

    await vi.waitFor(() => expect(container.textContent).toContain('API gati'))
    expect(container.querySelector('h1')?.textContent).toBe('LabFlow')
    expect(fetchMock).toHaveBeenCalledWith('/health', expect.anything())
  })

  it('shows "API nuk përgjigjet" when /health fails, and checks again on "Provo përsëri"', async () => {
    const fetchMock = vi
      .fn()
      .mockRejectedValueOnce(new TypeError('Failed to fetch'))
      .mockResolvedValueOnce(new Response('Healthy', { status: 200 }))
    vi.stubGlobal('fetch', fetchMock)

    await renderHome()
    await vi.waitFor(() => expect(container.textContent).toContain('API nuk përgjigjet'))

    await act(async () => container.querySelector('button')!.click())

    await vi.waitFor(() => expect(container.textContent).toContain('API gati'))
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it('shows "API nuk përgjigjet" when /health returns an error status', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(null, { status: 503 })))

    await renderHome()

    await vi.waitFor(() => expect(container.textContent).toContain('API nuk përgjigjet'))
  })
})
