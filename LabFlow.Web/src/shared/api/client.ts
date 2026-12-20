/** An error response of LabFlow.Api, read from its ProblemDetails body (status, title, detail). */
export class ApiError extends Error {
  readonly status: number
  readonly title: string
  readonly detail: string | undefined

  constructor(status: number, title: string, detail?: string) {
    super(detail ? `${title}: ${detail}` : title)
    this.name = 'ApiError'
    this.status = status
    this.title = title
    this.detail = detail
  }
}

/** Gives the access token of the signed-in user, or null. The login code sets it later; for now there is none. */
export type TokenProvider = () => string | null

let getToken: TokenProvider = () => null

export function setTokenProvider(provider: TokenProvider): void {
  getToken = provider
}

export interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE'
  /** Sent as JSON. */
  body?: unknown
  signal?: AbortSignal
  /** Sent as the Bearer token instead of the one from the token provider. */
  token?: string
}

interface ProblemDetails {
  status?: number
  title?: string
  detail?: string
}

/**
 * Calls LabFlow.Api. Paths are relative (/api/..., /health): in development Vite forwards them to the API.
 * Returns the JSON body (or the text of a non-JSON body); a 204 or an empty body gives undefined.
 * Any other status than 2xx throws an {@link ApiError} with the fields of the ProblemDetails body.
 */
export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const headers: Record<string, string> = { Accept: 'application/json' }
  const token = options.token ?? getToken()
  if (token) headers.Authorization = `Bearer ${token}`
  if (options.body !== undefined) headers['Content-Type'] = 'application/json'

  const response = await fetch(path, {
    method: options.method ?? 'GET',
    headers,
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
    signal: options.signal,
  })

  if (!response.ok) {
    const problem = await readProblem(response)
    throw new ApiError(problem.status ?? response.status, problem.title ?? response.statusText, problem.detail)
  }

  return (await readBody(response)) as T
}

export const apiGet = <T>(path: string, signal?: AbortSignal) => apiRequest<T>(path, { signal })

async function readBody(response: Response): Promise<unknown> {
  if (response.status === 204) return undefined
  const text = await response.text()
  if (text === '') return undefined
  return isJson(response) ? JSON.parse(text) : text
}

async function readProblem(response: Response): Promise<ProblemDetails> {
  try {
    const body = await readBody(response)
    return typeof body === 'object' && body !== null ? (body as ProblemDetails) : {}
  } catch {
    return {}
  }
}

function isJson(response: Response): boolean {
  const type = response.headers.get('Content-Type') ?? ''
  return type.includes('application/json') || type.includes('+json')
}
