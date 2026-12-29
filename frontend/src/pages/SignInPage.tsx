import { tabFetch, tabSessionUrl } from '../shared/tabSession'
import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { signIn } from '../features/auth/api'
import { readJsonResponse, writeWithCsrf } from '../shared/api'

type SignInPageProps = { onSignedIn: () => void; expired?: boolean }
type DemoAccounts = {
  accounts: { label: string; email: string }[]
  student: { studentId: string; email: string }
}

export function SignInPage({ onSignedIn, expired = false }: SignInPageProps) {
  const [showPassword, setShowPassword] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [universitySso, setUniversitySso] = useState(false)
  const [demo, setDemo] = useState<DemoAccounts | null>(null)
  const heading = useRef<HTMLHeadingElement>(null)

  useEffect(() => {
    heading.current?.focus()
    const controller = new AbortController()
    tabFetch('/api/auth/university', { cache: 'no-store', signal: controller.signal })
      .then(async (response) => {
        if (!response.ok) return
        const settings = await response.json() as { enabled: boolean }
        if (!controller.signal.aborted) setUniversitySso(settings.enabled)
      }).catch(() => { /* Keep the optional university sign-in link hidden. */ })
    if (import.meta.env.DEV) {
      tabFetch('/api/demo/accounts', { cache: 'no-store', signal: controller.signal })
        .then(async (response) => {
          if (response.ok && !controller.signal.aborted) setDemo(await response.json() as DemoAccounts)
        }).catch(() => { /* Normal sign-in is still available. */ })
    }
    return () => controller.abort()
  }, [])

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const form = event.currentTarget
    const fields = new FormData(form)
    setBusy(true)
    setError('')
    try {
      await signIn(String(fields.get('email') ?? '').trim(), String(fields.get('password') ?? ''))
      form.reset()
      onSignedIn()
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Sign-in failed. Try again.')
    } finally {
      setBusy(false)
    }
  }

  async function openDemo(email: string) {
    if (busy) return
    setBusy(true)
    setError('')
    try {
      const response = await writeWithCsrf('/api/demo/sign-in', { email })
      if (!response.ok) await readJsonResponse(response, 'Couldn’t sign in to the demo.')
      onSignedIn()
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Couldn’t sign in to the demo.')
    } finally {
      setBusy(false)
    }
  }

  const universityFailed = new URLSearchParams(window.location.search).get('universitySignIn') === 'failed'

  return (
    <>
      <h1 id="access-heading" ref={heading} tabIndex={-1}>Sign in</h1>
      {expired && <p className="intro" role="status">Your session ended. Sign in again to continue.</p>}
      {universityFailed && <p className="notice" role="alert">University sign-in could not be completed. Contact your university support team.</p>}
      <form className="sign-in-form sign-in-card" onSubmit={handleSubmit}>
        <div className="field">
          <label htmlFor="email">Email address</label>
          <input id="email" name="email" type="email" autoComplete="username"
            placeholder="name@organization.com" maxLength={254} required readOnly={busy} />
        </div>
        <div className="field">
          <label htmlFor="password">Password</label>
          <div className="password-field">
            <input id="password" name="password" type={showPassword ? 'text' : 'password'}
              autoComplete="current-password" maxLength={1024} required readOnly={busy} />
            <button type="button" className="password-toggle" aria-controls="password"
              aria-label={showPassword ? 'Hide password' : 'Show password'}
              onClick={() => setShowPassword((visible) => !visible)}>
              {showPassword ? 'Hide' : 'Show'}
            </button>
          </div>
        </div>
        {error && <p className="notice" role="alert">{error}</p>}
        <button className="primary-button" type="submit" disabled={busy}>
          {busy ? 'Signing in…' : 'Sign in'}
        </button>
      </form>
      {universitySso && <p className="access-assistance"><a href={tabSessionUrl('/api/auth/university/sign-in')}>Sign in with your university account</a></p>}
      <p className="access-assistance"><a href="#student-grievances">Submit or track a student grievance</a></p>
      {demo ? <section className="demo-accounts" aria-labelledby="demo-accounts-heading">
        <h2 id="demo-accounts-heading">Demo accounts</h2>
        <p className="field-hint">Choose a role to open its workspace with sample college records.</p>
        <ul>{demo.accounts.map(({ label, email }) => <li key={email}>
          <button type="button" className="demo-account" disabled={busy} onClick={() => void openDemo(email)}>
            <strong>{label}</strong>
          </button>
        </li>)}</ul>
        <p className="demo-student"><a href="#demo-staff">Copy demo staff credentials</a></p>
        <p className="demo-student"><a href="#student-grievances">Demo student</a>
          <span>{demo.student.studentId} · {demo.student.email}</span>
        </p>
      </section> : <p className="access-help">Need access? Contact your system administrator.</p>}
    </>
  )
}
