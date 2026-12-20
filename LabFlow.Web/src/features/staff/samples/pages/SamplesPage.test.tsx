import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { button, inFifteenMinutes, mount, renderRoutes, typeInto, unmount, Where, type Mounted } from '../../../portal/testUtils'
import { clearSession, saveProfile, saveSession } from '../../session'
import { testProfile } from '../../testData'
import { callsTo, ok, routeFetch, status } from '../testRoutes'
import { SamplesPage } from './SamplesPage'

let m: Mounted
const routes = [
  { path: '/staff/samples', element: <SamplesPage /> },
  { path: '/staff/samples/:id', element: <Where /> },
  { path: '/staff/login', element: <Where /> },
]
const sample = { sampleId: 5, patientId: 12, sampleType: 'Blood', collectionDate: '2026-12-20T08:00:00Z', status: 'Received', barcode: 'S-AB12' }

function signIn(role: string) {
  saveSession('staff.tok', inFifteenMinutes())
  saveProfile(testProfile({ role }))
}

beforeEach(() => {
  m = mount()
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
})

const barcodeInput = () => m.container.querySelector<HTMLInputElement>('#barcode-search')!

describe('SamplesPage', () => {
  it('finds a sample by barcode with Enter and opens it', async () => {
    signIn('Technician')
    const fetchMock = routeFetch({ 'GET /api/samples/by-barcode/S-AB12': ok(sample) })
    await renderRoutes(m, routes, '/staff/samples')

    await act(async () => typeInto(barcodeInput(), '  S-AB12 '))
    // A scanner types the barcode and sends Enter: the form is submitted.
    await act(async () =>
      m.container.querySelector('form')!.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true })),
    )

    await vi.waitFor(() => expect(m.container.textContent).toBe('/staff/samples/5'))
    const [, init] = callsTo(fetchMock, 'GET /api/samples/by-barcode/S-AB12')[0]
    expect((init!.headers as Record<string, string>).Authorization).toBe('Bearer staff.tok')
  })

  it('says when no sample has the barcode', async () => {
    signIn('LabEmployee')
    routeFetch({ 'GET /api/samples/by-barcode/NOPE': status(404, { status: 404, title: 'Not found' }) })
    await renderRoutes(m, routes, '/staff/samples')

    await act(async () => typeInto(barcodeInput(), 'NOPE'))
    await act(async () => button(m.container, 'Gjej').click())

    expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Nuk u gjet mostër me këtë barkod.')
    expect(m.container.querySelector('label[for=barcode-search]')?.textContent).toBe('Barkodi')
  })

  it('goes to the login page when the session ended', async () => {
    signIn('LabEmployee')
    routeFetch({ 'GET /api/samples/by-barcode/X': status(401, { status: 401, title: 'Unauthorized' }) })
    await renderRoutes(m, routes, '/staff/samples')

    await act(async () => typeInto(barcodeInput(), 'X'))
    await act(async () => button(m.container, 'Gjej').click())

    expect(m.container.textContent).toBe('/staff/login expired')
  })

  it('shows "Regjistro mostër" only to lab employees and technicians', async () => {
    signIn('Technician')
    await renderRoutes(m, routes, '/staff/samples')
    expect(m.container.querySelector('a[href="/staff/samples/new"]')?.textContent).toBe('Regjistro mostër')

    unmount(m)
    m = mount()
    signIn('Administrator')
    await renderRoutes(m, routes, '/staff/samples')
    expect(m.container.querySelector('a[href="/staff/samples/new"]')).toBeNull()
  })
})
