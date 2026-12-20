import { act } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { useLocation } from 'react-router'
import { button, inFifteenMinutes, mount, renderRoutes, typeInto, unmount, type Mounted } from '../../../portal/testUtils'
import { clearSession, saveProfile, saveSession } from '../../session'
import { testProfile } from '../../testData'
import { callsTo, ok, routeFetch, status } from '../testRoutes'
import { NewSamplePage } from './NewSamplePage'

function Detail() {
  const location = useLocation()
  return <p data-testid="detail">{`${location.pathname} ${JSON.stringify(location.state)}`}</p>
}

let m: Mounted
const routes = [
  { path: '/staff/samples/new', element: <NewSamplePage /> },
  { path: '/staff/samples/:id', element: <Detail /> },
]
const types = [
  { analysisTypeId: 1, code: 'CBC', name: 'Hemogrami', requiredSampleType: 'Blood' },
  { analysisTypeId: 2, code: 'GLU', name: 'Glukoza', requiredSampleType: 'Blood' },
  { analysisTypeId: 3, code: 'URI', name: 'Urina', requiredSampleType: 'Urine' },
]
const patient = {
  patientId: 12,
  personalNumber: '1234567890',
  firstName: 'Arta',
  lastName: 'Krasniqi',
  dateOfBirth: '1990-05-01',
  gender: 'Female',
}

beforeEach(() => {
  m = mount()
  saveSession('staff.tok', inFifteenMinutes())
  saveProfile(testProfile({ role: 'LabEmployee' }))
})

afterEach(() => {
  unmount(m)
  clearSession()
  window.sessionStorage.clear()
  vi.unstubAllGlobals()
})

const input = (id: string) => m.container.querySelector<HTMLInputElement>(`#${id}`)!
const alertText = () => m.container.querySelector('[role=alert]')?.textContent

async function findPatientBy(number = '1234567890') {
  await act(async () => typeInto(input('patient-personal-number'), number))
  await act(async () => button(m.container, 'Kërko').click())
}

describe('NewSamplePage', () => {
  it('registers a sample with the found patient and the collection time in UTC', async () => {
    const fetchMock = routeFetch({
      'GET /api/analysis-types': ok(types),
      'POST /api/patients/search': ok(patient),
      'POST /api/samples': status(201, { sampleId: 55 }),
    })
    await renderRoutes(m, routes, '/staff/samples/new')

    expect([...m.container.querySelectorAll('#sample-type-options option')].map((o) => o.getAttribute('value'))).toEqual([
      'Blood',
      'Urine',
    ])
    expect(input('collection-date').value).toMatch(/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/)

    await findPatientBy(' 1234567890 ')
    expect(m.container.querySelector('[data-testid=chosen-patient]')?.textContent).toBe('Pacienti: Arta Krasniqi (ID 12)')
    expect(callsTo(fetchMock, 'POST /api/patients/search')[0][1]?.body).toBe('{"personalNumber":"1234567890"}')

    await act(async () => typeInto(input('sample-type'), ' Blood '))
    await act(async () => typeInto(input('collection-date'), '2026-12-20T09:30'))
    await act(async () => button(m.container, 'Regjistro').click())

    await vi.waitFor(() =>
      expect(m.container.querySelector('[data-testid=detail]')?.textContent).toBe(
        '/staff/samples/55 {"registered":true,"patientName":"Arta Krasniqi"}',
      ),
    )
    const body = JSON.parse(String(callsTo(fetchMock, 'POST /api/samples')[0][1]?.body))
    expect(body).toEqual({
      patientId: 12,
      sampleType: 'Blood',
      collectionDate: new Date(2026, 11, 20, 9, 30).toISOString(),
    })
    expect(body.collectionDate).toMatch(/Z$/)
  })

  it('requires a patient before registering', async () => {
    const fetchMock = routeFetch({ 'GET /api/analysis-types': ok(types) })
    await renderRoutes(m, routes, '/staff/samples/new')

    await act(async () => typeInto(input('sample-type'), 'Blood'))
    await act(async () => button(m.container, 'Regjistro').click())

    expect(alertText()).toBe('Zgjidhni pacientin para regjistrimit.')
    expect(callsTo(fetchMock, 'POST /api/samples')).toHaveLength(0)
  })

  it('takes the patient from ?patientId= and refuses a collection time in the future', async () => {
    const fetchMock = routeFetch({ 'GET /api/analysis-types': ok(types), 'POST /api/samples': status(201, { sampleId: 56 }) })
    await renderRoutes(m, routes, '/staff/samples/new?patientId=12')
    expect(m.container.querySelector('[data-testid=chosen-patient]')?.textContent).toBe('Pacienti: ID 12')

    await act(async () => typeInto(input('sample-type'), 'Urine'))
    await act(async () => typeInto(input('collection-date'), '2099-01-01T10:00'))
    await act(async () => button(m.container, 'Regjistro').click())
    expect(alertText()).toBe('Data e mbledhjes nuk mund të jetë në të ardhmen.')
    expect(callsTo(fetchMock, 'POST /api/samples')).toHaveLength(0)

    await act(async () => typeInto(input('collection-date'), '2026-12-01T10:00'))
    await act(async () => button(m.container, 'Regjistro').click())
    await vi.waitFor(() => expect(m.container.querySelector('[data-testid=detail]')?.textContent).toContain('/staff/samples/56'))
    expect(JSON.parse(String(callsTo(fetchMock, 'POST /api/samples')[0][1]?.body)).patientId).toBe(12)
  })

  it('says when no patient has the personal number', async () => {
    routeFetch({
      'GET /api/analysis-types': ok(types),
      'POST /api/patients/search': status(404, { status: 404, title: 'Not found' }),
    })
    await renderRoutes(m, routes, '/staff/samples/new')

    await findPatientBy('0000000000')

    expect(alertText()).toBe('Nuk u gjet pacient me këtë numër personal.')
    expect(m.container.querySelector('[data-testid=chosen-patient]')).toBeNull()
  })

  it('shows the 403 of the server as a missing permission', async () => {
    routeFetch({
      'GET /api/analysis-types': ok(types),
      'POST /api/samples': status(403, { status: 403, title: 'Forbidden' }),
    })
    await renderRoutes(m, routes, '/staff/samples/new?patientId=12')

    await act(async () => typeInto(input('sample-type'), 'Blood'))
    await act(async () => button(m.container, 'Regjistro').click())

    expect(alertText()).toBe('Nuk keni leje për këtë veprim.')
  })
})
