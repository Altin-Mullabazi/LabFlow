import { act } from 'react'
import { createMemoryRouter, RouterProvider, useLocation } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { button, inFifteenMinutes, mount, typeInto, unmount, type Mounted } from '../../../portal/testUtils'
import { callsTo, routeFetch, status } from '../../samples/testRoutes'
import { clearSession, saveProfile, saveSession } from '../../session'
import { testProfile } from '../../testData'
import { RecordResultPage } from './RecordResultPage'

function Worklist() {
  const location = useLocation()
  return <p data-testid="worklist">{(location.state as { notice?: string } | null)?.notice}</p>
}

let m: Mounted
const routes = [
  { path: '/staff/processes/:id/result', element: <RecordResultPage /> },
  { path: '/staff/worklist', element: <Worklist /> },
]

async function open() {
  const router = createMemoryRouter(routes, {
    initialEntries: [
      { pathname: '/staff/processes/9/result', state: { analysisTypeCode: 'GLU', analysisTypeName: 'Glukoza', sampleId: 5 } },
    ],
  })
  await act(async () => m.root.render(<RouterProvider router={router} />))
}

beforeEach(() => {
  m = mount()
  saveSession('staff.tok', inFifteenMinutes())
  saveProfile(testProfile({ role: 'Technician', employeeId: 20 }))
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

const field = (id: string) => m.container.querySelector<HTMLInputElement>(`#${id}`)!

describe('RecordResultPage', () => {
  it('names the analysis and limits each field as the server does', async () => {
    routeFetch({})
    await open()

    expect(m.container.textContent).toContain('Glukoza (GLU) · Mostra 5')
    expect(field('result-value').maxLength).toBe(200)
    expect(field('result-unit').maxLength).toBe(50)
    expect(field('result-normal-range').maxLength).toBe(100)
    expect(field('result-interpretation').maxLength).toBe(1000)
    expect(m.container.querySelector('label[for=result-interpretation]')?.textContent).toBe('Interpretimi')
  })

  it('requires the value', async () => {
    const fetchMock = routeFetch({})
    await open()

    await act(async () => typeInto(field('result-value'), '   '))
    await act(async () => button(m.container, 'Ruaj rezultatin').click())

    expect(m.container.querySelector('[role=alert]')?.textContent).toBe('Vlera e rezultatit është e detyrueshme.')
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('confirms with value and unit, sends the result and goes back with the notice', async () => {
    const confirm = vi.spyOn(window, 'confirm').mockReturnValueOnce(false).mockReturnValue(true)
    const fetchMock = routeFetch({ 'POST /api/analysis-processes/9/result': status(201, { resultId: 900 }) })
    await open()

    await act(async () => typeInto(field('result-value'), ' 5.4 '))
    await act(async () => typeInto(field('result-unit'), 'mmol/L'))
    await act(async () => typeInto(field('result-normal-range'), '3.9-5.6'))

    await act(async () => button(m.container, 'Ruaj rezultatin').click())
    expect(confirm).toHaveBeenCalledWith('Ta ruaj rezultatin 5.4 mmol/L? Pas validimit rezultati nuk mund të ndryshohet.')
    expect(fetchMock).not.toHaveBeenCalled()

    await act(async () => button(m.container, 'Ruaj rezultatin').click())
    await vi.waitFor(() =>
      expect(m.container.querySelector('[data-testid=worklist]')?.textContent).toBe(
        'Rezultati u regjistrua. Pret validim nga një teknik tjetër.',
      ),
    )
    expect(JSON.parse(String(callsTo(fetchMock, 'POST /api/analysis-processes/9/result')[0][1]?.body))).toEqual({
      value: '5.4',
      unit: 'mmol/L',
      normalRange: '3.9-5.6',
      interpretation: null,
    })
  })

  it('shows the detail of a refused result', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true)
    routeFetch({
      'POST /api/analysis-processes/9/result': status(422, {
        status: 422,
        title: 'Domain rule',
        detail: 'The result of this analysis process has already been recorded.',
      }),
    })
    await open()

    await act(async () => typeInto(field('result-value'), '5.4'))
    await act(async () => button(m.container, 'Ruaj rezultatin').click())

    await vi.waitFor(() =>
      expect(m.container.querySelector('[role=alert]')?.textContent).toBe(
        'Veprimi nuk u krye: The result of this analysis process has already been recorded.',
      ),
    )
  })
})
