import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError, apiRequest, setTokenProvider } from './client'

function respond(status: number, body?: unknown, contentType = 'application/json') {
  const fetchMock = vi.fn(async (_path: string, _init?: RequestInit) =>
    new Response(body === undefined ? null : typeof body === 'string' ? body : JSON.stringify(body), {
      status,
      headers: body === undefined ? {} : { 'Content-Type': contentType },
    }),
  )
  vi.stubGlobal('fetch', fetchMock)
  return fetchMock
}

function sentHeaders(fetchMock: ReturnType<typeof respond>): Record<string, string> {
  return fetchMock.mock.calls[0][1]?.headers as Record<string, string>
}

afterEach(() => {
  vi.unstubAllGlobals()
  setTokenProvider(() => null)
})

describe('apiRequest', () => {
  it('returns the typed JSON body', async () => {
    const fetchMock = respond(200, { sampleId: 7, status: 'Received' })

    const sample = await apiRequest<{ sampleId: number; status: string }>('/api/samples/7')

    expect(sample).toEqual({ sampleId: 7, status: 'Received' })
    expect(fetchMock.mock.calls[0][0]).toBe('/api/samples/7')
  })

  it('sends the body as JSON with the method', async () => {
    const fetchMock = respond(201, { sampleId: 8 })

    await apiRequest('/api/samples', { method: 'POST', body: { patientId: 1 } })

    const init = fetchMock.mock.calls[0][1]
    expect(init?.method).toBe('POST')
    expect(init?.body).toBe('{"patientId":1}')
    expect(sentHeaders(fetchMock)['Content-Type']).toBe('application/json')
  })

  it('sends Authorization only when there is a token', async () => {
    let fetchMock = respond(200, [])
    await apiRequest('/api/employees')
    expect(sentHeaders(fetchMock)).not.toHaveProperty('Authorization')

    setTokenProvider(() => 'abc.def.ghi')
    fetchMock = respond(200, [])
    await apiRequest('/api/employees')
    expect(sentHeaders(fetchMock).Authorization).toBe('Bearer abc.def.ghi')
  })

  it('sends the token option instead of the provider token', async () => {
    setTokenProvider(() => 'staff.token')
    const fetchMock = respond(200, [])

    await apiRequest('/api/portal/reports', { token: 'patient.token' })

    expect(sentHeaders(fetchMock).Authorization).toBe('Bearer patient.token')
  })

  it('handles 204 without a body', async () => {
    respond(204)

    await expect(apiRequest('/api/samples/7/receive', { method: 'POST' })).resolves.toBeUndefined()
  })

  it('returns the text of a non-JSON body', async () => {
    respond(200, 'Healthy', 'text/plain')

    await expect(apiRequest('/health')).resolves.toBe('Healthy')
  })

  it('throws an ApiError with status, title and detail from a ProblemDetails body', async () => {
    respond(404, { status: 404, title: 'Not found', detail: 'Sample 7 does not exist.' }, 'application/problem+json')

    const error = await apiRequest('/api/samples/7').catch((e: unknown) => e)

    expect(error).toBeInstanceOf(ApiError)
    expect(error).toMatchObject({ status: 404, title: 'Not found', detail: 'Sample 7 does not exist.' })
  })

  it('throws an ApiError with the HTTP status when the body is not a ProblemDetails', async () => {
    respond(502, 'Bad Gateway', 'text/plain')

    await expect(apiRequest('/api/samples/7')).rejects.toMatchObject({ status: 502, detail: undefined })
  })
})
