import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { clearSession, getToken, saveSession } from '../session'
import { button, inFifteenMinutes, json, mount, renderRoutes, stubFetch, unmount, Where, type Mounted } from '../testUtils'
import { RequestsPage } from './RequestsPage'

let m: Mounted
const routes = [
  { path: '/portal', element: <Where /> },
  { path: '/portal/login', element: <Where /> },
  { path: '/portal/requests', element: <RequestsPage /> },
]

const requests = [
  {
    requestId: 12,
    requestDate: '2026-12-19T09:30:00Z',
    status: 'Registered',
    analyses: [
      { analysisTypeCode: 'GLU', analysisTypeName: 'Glukoza', status: 'SampleReceived' },
      { analysisTypeCode: 'URI', analysisTypeName: 'Analiza e urinës', status: 'Cancelled' },
    ],
  },
  {
    requestId: 7,
    requestDate: '2026-12-17T08:00:00Z',
    status: 'Completed',
    analyses: [
      { analysisTypeCode: 'CBC', analysisTypeName: 'Hemogram i plotë', status: 'Completed' },
      { analysisTypeCode: 'GLU', analysisTypeName: 'Glukoza', status: 'Completed' },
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
  vi.unstubAllGlobals()
})

const cards = () => [...m.container.querySelectorAll('article')]
const analyses = (card: Element) => [...card.querySelectorAll('.analysis-item')]

describe('RequestsPage', () => {
  it('lists the requests in the API order with Albanian labels, sending the patient token', async () => {
    const fetchMock = stubFetch(json(200, requests))

    await renderRoutes(m, routes, '/portal/requests')
    await vi.waitFor(() => expect(cards()).toHaveLength(2))

    expect(fetchMock.mock.calls[0][0]).toBe('/api/portal/requests')
    expect((fetchMock.mock.calls[0][1]!.headers as Record<string, string>).Authorization).toBe('Bearer patient.tok')
    expect(m.container.querySelector('h1')?.textContent).toBe('Analizat e mia')
    expect(document.title).toBe('Analizat e mia · LabFlow')
    expect(cards().map((c) => c.querySelector('h2')?.textContent)).toEqual(['Kërkesa nr. 12', 'Kërkesa nr. 7'])
    expect(cards()[0].querySelector('.request-date')?.textContent).toMatch(/^19\.12\.2026 \d{2}:\d{2}$/)
    expect(cards()[0].querySelector('.card-header .badge')?.textContent).toBe('E regjistruar')
    expect(cards()[1].querySelector('.card-header .badge')?.className).toBe('badge badge-success')
    expect(cards()[1].querySelector('.card-header .badge')?.textContent).toBe('E përfunduar')

    const [glucose] = analyses(cards()[0])
    expect(glucose.querySelector('.analysis-name')?.textContent).toBe('Glukoza GLU')
    expect(glucose.querySelector('.badge')?.textContent).toBe('Mostra u pranua')
  })

  it('shows the stepper at the right step, and only the badge for a cancelled analysis', async () => {
    stubFetch(json(200, requests))
    await renderRoutes(m, routes, '/portal/requests')
    await vi.waitFor(() => expect(cards()).toHaveLength(2))

    const [glucose, urine] = analyses(cards()[0])
    expect(glucose.querySelector('[aria-current=step]')?.textContent).toBe('2Hapi 2 nga 4 (aktual): Mostra u pranua')
    expect(glucose.querySelectorAll('.stepper-done')).toHaveLength(1)

    expect(urine.querySelector('.stepper')).toBeNull()
    expect(urine.querySelector('.badge')?.textContent).toBe('E anuluar')
  })

  it('marks every step of a completed analysis done and points to the reports when the whole request is completed', async () => {
    stubFetch(json(200, requests))
    await renderRoutes(m, routes, '/portal/requests')
    await vi.waitFor(() => expect(cards()).toHaveLength(2))

    const completed = cards()[1]
    expect(analyses(completed).every((a) => a.querySelectorAll('.stepper-done').length === 4)).toBe(true)
    const note = completed.querySelector('.request-note')
    expect(note?.textContent).toBe('Raporti do të shfaqet te Raportet e mia sapo ta lëshojë laboratori.')
    expect(note?.querySelector('a')?.getAttribute('href')).toBe('/portal/reports')
    expect(cards()[0].querySelector('.request-note')).toBeNull()
  })

  it('shows an unknown status as raw text without breaking the page', async () => {
    stubFetch(
      json(200, [
        {
          requestId: 3,
          requestDate: '2026-12-18T08:00:00Z',
          status: 'OnHold',
          analyses: [{ analysisTypeCode: 'X', analysisTypeName: 'E re', status: 'Paused' }],
        },
      ]),
    )
    await renderRoutes(m, routes, '/portal/requests')
    await vi.waitFor(() => expect(cards()).toHaveLength(1))

    expect(cards()[0].querySelector('.card-header .badge')?.textContent).toBe('OnHold')
    expect(cards()[0].querySelector('.analysis-item .badge')?.textContent).toBe('Paused')
    expect(cards()[0].querySelector('.stepper')).toBeNull()
  })

  it('shows the empty state', async () => {
    stubFetch(json(200, []))
    await renderRoutes(m, routes, '/portal/requests')
    await vi.waitFor(() => expect(m.container.textContent).toContain('Nuk keni kërkesa për analiza.'))
    expect(cards()).toHaveLength(0)
  })

  it('shows a loading status while the request runs', async () => {
    let release!: (r: Response) => void
    stubFetch(() => new Promise<Response>((resolve) => (release = resolve)))
    await renderRoutes(m, routes, '/portal/requests')

    expect(m.container.querySelector('[role=status]')?.textContent).toBe('Duke ngarkuar analizat…')
    await act(async () => release(json(200, [])))
  })

  it('shows an error with "Provo përsëri", which loads again', async () => {
    const fetchMock = stubFetch(new Response(null, { status: 500 }), json(200, requests))
    await renderRoutes(m, routes, '/portal/requests')
    await vi.waitFor(() =>
      expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Gabim në lidhje me serverin. Provoni përsëri.'),
    )

    await act(async () => button(m.container, 'Provo përsëri').click())

    await vi.waitFor(() => expect(cards()).toHaveLength(2))
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it('"Rifresko" calls the API again', async () => {
    const fetchMock = stubFetch(json(200, []), json(200, requests))
    await renderRoutes(m, routes, '/portal/requests')
    await vi.waitFor(() => expect(m.container.textContent).toContain('Nuk keni kërkesa për analiza.'))

    await act(async () => button(m.container, 'Rifresko').click())

    await vi.waitFor(() => expect(cards()).toHaveLength(2))
    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(fetchMock.mock.calls[1][0]).toBe('/api/portal/requests')
  })

  it('clears the session and redirects to /portal/login as expired on 401', async () => {
    stubFetch(new Response(null, { status: 401 }))
    await renderRoutes(m, routes, '/portal/requests')
    await vi.waitFor(() => expect(m.container.textContent).toBe('/portal/login expired'))
    expect(getToken()).toBeNull()
  })

  it('redirects to /portal/login without a token, without calling the API', async () => {
    clearSession()
    const fetchMock = stubFetch()
    await renderRoutes(m, routes, '/portal/requests')
    await vi.waitFor(() => expect(m.container.textContent).toBe('/portal/login expired'))
    expect(fetchMock).not.toHaveBeenCalled()
  })
})
