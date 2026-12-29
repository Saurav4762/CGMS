import { tabFetch } from './tabSession'
export async function writeWithCsrf(path: string, body?: object, method: 'POST' | 'PUT' = 'POST') {
  const csrfResponse = await tabFetch('/api/auth/csrf', { cache: 'no-store' })
  if (!csrfResponse.ok) throw new Error('Couldn’t start a request to CGMS.')
  const { token } = await csrfResponse.json() as { token: string }
  const headers = new Headers({ 'X-CSRF-TOKEN': token })
  const form = body instanceof FormData
  if (body && !form) headers.set('Content-Type', 'application/json')

  return tabFetch(path, {
    method,
    headers,
    body: form ? body : body ? JSON.stringify(body) : undefined,
  })
}

export async function readJsonResponse<T>(response: Response, accessDenied: string): Promise<T> {
  if (response.ok) return response.json() as Promise<T>
  if (response.status === 429) throw new Error('Too many requests. Please wait before trying again.')
  if (response.status === 401) throw new Error('Your session has expired. Sign out and sign in again.')
  if (response.status === 403) throw new Error(accessDenied)

  const problem = await response.json().catch(() => null) as { error?: string } | null
  throw new Error(problem?.error ?? 'The CGMS API couldn’t complete the request. Try again.')
}
