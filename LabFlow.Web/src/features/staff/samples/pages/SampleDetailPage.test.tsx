import { act } from 'react'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { button, inFifteenMinutes, mount, renderRoutes, unmount, Where, type Mounted } from '../../../portal/testUtils'
import { clearSession, saveProfile, saveSession } from '../../session'
import { testProfile } from '../../testData'
import { callsTo, choose, ok, routeFetch, status, type Handler } from '../testRoutes'
import type { ProcessSummary, SampleDetail } from '../types'
import { SampleDetailPage } from './SampleDetailPage'

let m: Mounted
const routes = [
  { path: '/staff/samples/:id', element: <SampleDetailPage /> },
  { path: '/staff/login', element: <Where /> },
]

const sample = (overrides: Partial<SampleDetail> = {}): SampleDetail => ({
  sampleId: 5,
  patientId: 12,
  sampleType: 'Blood',
  collectionDate: '2026-12-20T08:00:00Z',
  status: 'Collected',
  barcode: 'S-AB12',
  ...overrides,
})

const process = (overrides: Partial<ProcessSummary> = {}): ProcessSummary => ({
  processId: 70,
  requestedAnalysisId: 101,
  employeeId: 20,
  status: 'Assigned',
  isOpen: true,
  resultId: null,
  resultStatus: null,
  analysisTypeCode: 'CBC',
  analysisTypeName: 'Hemogrami',
  ...overrides,
})

const technicians = [
  { employeeId: 20, fullName: 'Driton Gashi', specialization: 'Hematologji' },
  { employeeId: 21, fullName: 'Besa Hoxha', specialization: null },
]

function signIn(role: string) {
  saveSession('staff.tok', inFifteenMinutes())
  saveProfile(testProfile({ role }))
}

/** Routes of a sample page; the sample answers come from `samples` in turn (the last one repeats). */
function sampleRoutes(samples: SampleDetail[], processes: ProcessSummary[], extra: Record<string, Handler> = {}) {
  let i = 0
  return routeFetch({
    'GET /api/samples/5': () => ok(samples[Math.min(i++, samples.length - 1)])(),
    'GET /api/samples/5/processes': ok(processes),
    'GET /api/employees/technicians': ok(technicians),
    ...extra,
  })
}

beforeEach(() => {
  m = mount()
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

const text = () => m.container.textContent ?? ''
const buttons = () => [...m.container.querySelectorAll('button')].map((b) => b.textContent)
const alertText = () => m.container.querySelector('[role=alert]')?.textContent

describe('SampleDetailPage', () => {
  it('shows the sample with Albanian labels, the processes and the registered notice', async () => {
    signIn('LabEmployee')
    sampleRoutes(
      [sample()],
      [
        process(),
        process({ processId: 71, requestedAnalysisId: 102, employeeId: 99, status: 'Completed', resultId: 900, resultStatus: 'Entered', analysisTypeCode: 'GLU', analysisTypeName: 'Glukoza' }),
      ],
    )
    const router = createMemoryRouter(routes, {
      initialEntries: [{ pathname: '/staff/samples/5', state: { registered: true, patientName: 'Arta Krasniqi' } }],
    })
    await act(async () => m.root.render(<RouterProvider router={router} />))

    await vi.waitFor(() => expect(text()).toContain('Driton Gashi'))
    expect(m.container.querySelector('.sample-barcode')?.textContent).toBe('S-AB12')
    expect(text()).toContain('Mostra u regjistrua. Barkodi: S-AB12')
    expect(text()).toContain('Arta Krasniqi (ID 12)')
    expect(m.container.querySelector('.sample-facts .badge')?.textContent).toBe('E mbledhur')
    const rows = [...m.container.querySelectorAll('tbody tr')].map((r) =>
      [...r.querySelectorAll('td')].slice(0, 4).map((td) => td.textContent),
    )
    expect(rows).toEqual([
      ['CBC Hemogrami', 'Driton Gashi', 'I caktuar', '—'],
      ['GLU Glukoza', 'ID 99', 'I përfunduar', 'I regjistruar'],
    ])
    expect(m.container.querySelector('a[href="/staff/samples/5/label"]')?.textContent).toBe('Printo etiketën')
    // Collected: receive and cancel, but not complete; assigning waits for the sample to be received.
    expect(buttons()).toEqual(expect.arrayContaining(['Prano mostrën', 'Anulo', 'Anulo procesin']))
    expect(buttons()).not.toContain('Përfundo')
    expect(text()).toContain('Analizat caktohen vetëm kur mostra është e pranuar ose në procesim.')
  })

  it('shows a technician only the actions of a technician', async () => {
    signIn('Technician')
    const fetchMock = sampleRoutes([sample({ status: 'Collected' })], [process()])
    await renderRoutes(m, routes, '/staff/samples/5')
    await vi.waitFor(() => expect(text()).toContain('S-AB12'))

    expect(buttons()).toContain('Prano mostrën')
    expect(buttons()).not.toContain('Anulo')
    expect(buttons()).not.toContain('Anulo procesin')
    expect(text()).not.toContain('Cakto analizë')
    expect(text()).toContain('ID 20')
    expect(callsTo(fetchMock, 'GET /api/employees/technicians')).toHaveLength(0)
  })

  it('shows an administrator process cancellation and assignment but no sample actions', async () => {
    signIn('Administrator')
    sampleRoutes([sample({ status: 'Processing' })], [process()], {
      'GET /api/patients/12/requests?onlyOpen=true&pageSize=100': ok([]),
    })
    await renderRoutes(m, routes, '/staff/samples/5')
    await vi.waitFor(() => expect(text()).toContain('Nuk ka analiza për t’u caktuar'))

    expect(buttons()).toContain('Anulo procesin')
    expect(buttons()).not.toContain('Prano mostrën')
    expect(buttons()).not.toContain('Përfundo')
    expect(buttons()).not.toContain('Anulo')
  })

  it('receives the sample and reloads it', async () => {
    signIn('LabEmployee')
    const fetchMock = sampleRoutes([sample(), sample({ status: 'Received' })], [], {
      'POST /api/samples/5/receive': status(204),
      'GET /api/patients/12/requests?onlyOpen=true&pageSize=100': ok([]),
    })
    await renderRoutes(m, routes, '/staff/samples/5')
    await vi.waitFor(() => expect(buttons()).toContain('Prano mostrën'))

    await act(async () => button(m.container, 'Prano mostrën').click())

    await vi.waitFor(() => expect(m.container.querySelector('.sample-facts .badge')?.textContent).toBe('E pranuar'))
    expect(text()).toContain('Mostra u pranua.')
    expect(callsTo(fetchMock, 'POST /api/samples/5/receive')).toHaveLength(1)
    expect(callsTo(fetchMock, 'GET /api/samples/5')).toHaveLength(2)
  })

  it('completes and cancels only after confirmation', async () => {
    signIn('LabEmployee')
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false)
    const fetchMock = sampleRoutes([sample({ status: 'Processing' })], [], {
      'POST /api/samples/5/complete': status(204),
      'POST /api/samples/5/cancel': status(204),
      'GET /api/patients/12/requests?onlyOpen=true&pageSize=100': ok([]),
    })
    await renderRoutes(m, routes, '/staff/samples/5')
    await vi.waitFor(() => expect(buttons()).toContain('Përfundo'))

    await act(async () => button(m.container, 'Përfundo').click())
    expect(confirm).toHaveBeenCalledWith('Ta përfundoj mostrën?')
    expect(callsTo(fetchMock, 'POST /api/samples/5/complete')).toHaveLength(0)

    confirm.mockReturnValue(true)
    await act(async () => button(m.container, 'Përfundo').click())
    await vi.waitFor(() => expect(text()).toContain('Mostra u përfundua.'))
    expect(callsTo(fetchMock, 'POST /api/samples/5/complete')).toHaveLength(1)

    await act(async () => button(m.container, 'Anulo').click())
    await vi.waitFor(() => expect(text()).toContain('Mostra u anulua.'))
    expect(callsTo(fetchMock, 'POST /api/samples/5/cancel')).toHaveLength(1)
  })

  it('cancels a process after confirmation', async () => {
    signIn('LabEmployee')
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    const fetchMock = sampleRoutes([sample({ status: 'Received' })], [process()], {
      'POST /api/analysis-processes/70/cancel': status(204),
      'GET /api/patients/12/requests?onlyOpen=true&pageSize=100': ok([]),
    })
    await renderRoutes(m, routes, '/staff/samples/5')
    await vi.waitFor(() => expect(buttons()).toContain('Anulo procesin'))

    await act(async () => button(m.container, 'Anulo procesin').click())

    await vi.waitFor(() => expect(text()).toContain('Procesi u anulua.'))
    expect(callsTo(fetchMock, 'POST /api/analysis-processes/70/cancel')).toHaveLength(1)
    expect(window.confirm).toHaveBeenCalledWith('Ta anuloj procesin e analizës CBC?')
  })

  it('shows a 403 of an action as a missing permission', async () => {
    signIn('LabEmployee')
    sampleRoutes([sample()], [], { 'POST /api/samples/5/receive': status(403, { status: 403, title: 'Forbidden' }) })
    await renderRoutes(m, routes, '/staff/samples/5')
    await vi.waitFor(() => expect(buttons()).toContain('Prano mostrën'))

    await act(async () => button(m.container, 'Prano mostrën').click())

    await vi.waitFor(() => expect(alertText()).toBe('Nuk keni leje për këtë veprim.'))
  })

  it('shows a 403 or 404 of the sample, and goes to the login page on 401', async () => {
    signIn('LabEmployee')
    routeFetch({
      'GET /api/samples/5': status(403, { status: 403, title: 'Forbidden' }),
      'GET /api/samples/5/processes': ok([]),
      'GET /api/employees/technicians': ok([]),
    })
    await renderRoutes(m, routes, '/staff/samples/5')
    await vi.waitFor(() => expect(alertText()).toBe('Nuk keni leje për këtë veprim.'))

    unmount(m)
    m = mount()
    routeFetch({
      'GET /api/samples/5': status(404, { status: 404, title: 'Not found' }),
      'GET /api/samples/5/processes': ok([]),
      'GET /api/employees/technicians': ok([]),
    })
    await renderRoutes(m, routes, '/staff/samples/5')
    await vi.waitFor(() => expect(alertText()).toBe('Mostra nuk u gjet.'))

    unmount(m)
    m = mount()
    routeFetch({
      'GET /api/samples/5': status(401, { status: 401, title: 'Unauthorized' }),
      'GET /api/samples/5/processes': status(401, { status: 401, title: 'Unauthorized' }),
      'GET /api/employees/technicians': ok([]),
    })
    await renderRoutes(m, routes, '/staff/samples/5')
    await vi.waitFor(() => expect(text()).toBe('/staff/login expired'))
  })
})

describe('assigning an analysis', () => {
  const openRequests = [
    {
      requestId: 1,
      requestDate: '2026-12-20T07:00:00Z',
      status: 'SampleReceived',
      analyses: [
        { requestedAnalysisId: 101, status: 'SampleReceived' },
        { requestedAnalysisId: 102, status: 'Requested' },
        { requestedAnalysisId: 103, status: 'Requested' },
        { requestedAnalysisId: 104, status: 'Completed' },
      ],
    },
    { requestId: 2, requestDate: '2026-12-19T07:00:00Z', status: 'InProgress', analyses: [{ requestedAnalysisId: 201, status: 'InProgress' }] },
  ]
  const requestOne = {
    requestId: 1,
    patientId: 12,
    requestDate: '2026-12-20T07:00:00Z',
    status: 'SampleReceived',
    clinicalNotes: '',
    analyses: [
      { requestedAnalysisId: 101, code: 'CBC', name: 'Hemogrami', requiredSampleType: 'Blood', priority: 'Routine', status: 'SampleReceived' },
      { requestedAnalysisId: 102, code: 'GLU', name: 'Glukoza', requiredSampleType: 'blood', priority: 'Urgent', status: 'Requested' },
      { requestedAnalysisId: 103, code: 'URI', name: 'Urina', requiredSampleType: 'Urine', priority: 'Routine', status: 'Requested' },
      { requestedAnalysisId: 104, code: 'CRP', name: 'CRP', requiredSampleType: 'Blood', priority: 'Routine', status: 'Completed' },
    ],
  }

  async function openPanel(assign: Handler) {
    signIn('LabEmployee')
    const fetchMock = sampleRoutes([sample({ status: 'Received' })], [process()], {
      'GET /api/patients/12/requests?onlyOpen=true&pageSize=100': ok(openRequests),
      'GET /api/requests/1': ok(requestOne),
      'POST /api/analysis-processes': assign,
    })
    await renderRoutes(m, routes, '/staff/samples/5')
    await vi.waitFor(() => expect(m.container.querySelector('#assign-analysis')).not.toBeNull())
    return fetchMock
  }

  const select = (id: string) => m.container.querySelector<HTMLSelectElement>(`#${id}`)!
  const options = (id: string) => [...select(id).options].slice(1).map((o) => [o.value, o.textContent])

  async function assign(analysis = '102', technician = '21') {
    await act(async () => choose(select('assign-analysis'), analysis))
    await act(async () => choose(select('assign-technician'), technician))
    await act(async () => button(m.container, 'Cakto').click())
  }

  it('lists only open analyses of the sample type, explains the others and assigns to the chosen technician', async () => {
    const fetchMock = await openPanel(status(201, { processId: 80 }))

    expect(options('assign-analysis')).toEqual([['102', 'GLU – Glukoza (Urgjente, E kërkuar)']])
    expect(options('assign-technician')).toEqual([
      ['20', 'Driton Gashi – Hematologji'],
      ['21', 'Besa Hoxha'],
    ])
    const explanation = m.container.querySelector('[data-testid=assign-explanation]')?.textContent
    expect(explanation).toContain('“Blood”')
    expect(explanation).toContain('1 analiza të tjera kërkojnë lloj tjetër mostre.')
    expect(explanation).toContain('1 kanë tashmë proces të hapur në këtë mostër.')
    // Request 2 has nothing to assign, so its details are not read.
    expect(callsTo(fetchMock, 'GET /api/requests/2')).toHaveLength(0)

    await assign()

    await vi.waitFor(() => expect(text()).toContain('Analiza u caktua.'))
    expect(JSON.parse(String(callsTo(fetchMock, 'POST /api/analysis-processes')[0][1]?.body))).toEqual({
      sampleId: 5,
      requestedAnalysisId: 102,
      employeeId: 21,
    })
  })

  it('explains a 409 for an analysis that already has an open process', async () => {
    await openPanel(
      status(409, { status: 409, title: 'Conflict', detail: 'Requested analysis 102 already has an open process.' }),
    )
    await assign()
    await vi.waitFor(() => expect(alertText()).toBe('Kjo analizë tashmë ka proces të hapur.'))
  })

  it('asks to reload on a concurrent change', async () => {
    await openPanel(
      status(409, { status: 409, title: 'Concurrent change', detail: 'The data was changed by someone else.' }),
    )
    await assign()
    await vi.waitFor(() => expect(alertText()).toBe('Të dhënat ndryshuan. Rifreskoni faqen dhe provoni përsëri.'))
  })

  it('shows the detail of a 422', async () => {
    await openPanel(
      status(422, { status: 422, title: 'Domain rule', detail: 'Analyses are assigned only to technicians.' }),
    )
    await assign()
    await vi.waitFor(() =>
      expect(alertText()).toBe('Analiza nuk mund të caktohet: Analyses are assigned only to technicians.'),
    )
  })

  it('asks for both choices before sending', async () => {
    const fetchMock = await openPanel(status(201, { processId: 80 }))
    await act(async () => button(m.container, 'Cakto').click())
    expect(alertText()).toBe('Zgjidhni analizën dhe teknikun.')
    expect(callsTo(fetchMock, 'POST /api/analysis-processes')).toHaveLength(0)
  })
})
