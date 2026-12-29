import { tabFetch } from '../../shared/tabSession'
import { writeWithCsrf } from '../../shared/api'

export type Account = {
  id: string
  navigationSessionId: string
  displayName: string
  email: string
  roles: { role: string; departmentId: string | null }[]
}

const authPath = '/api/auth'

export async function getAccount(signal: AbortSignal): Promise<Account | null> {
  const response = await tabFetch(`${authPath}/me`, { cache: 'no-store', signal })
  if (response.status === 401) return null
  if (!response.ok) throw new Error('Couldn’t check your CGMS session.')
  return response.json() as Promise<Account>
}

export async function signIn(email: string, password: string) {
  const response = await writeWithCsrf(`${authPath}/sign-in`, { email, password }).catch(() => null)
  if (response?.status === 204) return
  if (response?.status === 401) throw new Error('The email or password is incorrect.')
  if (response?.status === 429) throw new Error('Too many sign-in attempts. Wait a minute and try again.')
  throw new Error('CGMS couldn’t sign you in. Try again.')
}

export async function signOut() {
  const response = await writeWithCsrf(`${authPath}/sign-out`).catch(() => null)
  if (response?.status === 204 || response?.status === 401) return
  throw new Error('CGMS couldn’t sign you out. Try again.')
}

