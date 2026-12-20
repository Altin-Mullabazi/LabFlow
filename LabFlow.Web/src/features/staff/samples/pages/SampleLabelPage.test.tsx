import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { button, inFifteenMinutes, mount, renderRoutes, unmount, type Mounted } from '../../../portal/testUtils'
import { clearSession, saveProfile, saveSession } from '../../session'
import { testProfile } from '../../testData'
import { formatDateTime } from '../format'
import { ok, routeFetch, status } from '../testRoutes'
import { SampleLabelPage } from './SampleLabelPage'

let m: Mounted
const routes = [{ path: '/staff/samples/:id/label', element: <SampleLabelPage /> }]

beforeEach(() => {
  m = mount()
  saveSession('staff.tok', inFifteenMinutes())
  saveProfile(testProfile())
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('SampleLabelPage', () => {
  it('shows the barcode as large text with the sample data and prints', async () => {
    routeFetch({
      'GET /api/samples/5': ok({
        sampleId: 5,
        patientId: 12,
        sampleType: 'Blood',
        collectionDate: '2026-12-20T08:00:00Z',
        status: 'Received',
        barcode: 'S-AB12',
      }),
    })
    const print = vi.spyOn(window, 'print').mockImplementation(() => {})
    await renderRoutes(m, routes, '/staff/samples/5/label')

    await vi.waitFor(() => expect(m.container.querySelector('.sample-label-barcode')?.textContent).toBe('S-AB12'))
    const facts = [...m.container.querySelectorAll('.sample-label-facts div')].map((d) => d.textContent)
    expect(facts).toEqual(['PacientiID 12', 'LlojiBlood', `Mbledhur${formatDateTime('2026-12-20T08:00:00Z')}`])
    // No site header or footer on the label page.
    expect(m.container.querySelector('header, footer, nav')).toBeNull()

    await act(async () => button(m.container, 'Printo').click())
    expect(print).toHaveBeenCalledOnce()
  })

  it('says when the sample does not exist', async () => {
    routeFetch({ 'GET /api/samples/5': status(404, { status: 404, title: 'Not found' }) })
    await renderRoutes(m, routes, '/staff/samples/5/label')

    await vi.waitFor(() => expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Mostra nuk u gjet.'))
  })
})
