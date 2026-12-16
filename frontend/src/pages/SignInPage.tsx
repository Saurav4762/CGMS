import { useEffect, useRef, useState } from 'react'
import type { FormEvent } from 'react'
import { signIn } from '../features/auth/api'

type SignInPageProps = { onSignedIn: () => void }

export function SignInPage({ onSignedIn }: SignInPageProps) {
  const [showPassword, setShowPassword] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [universitySso, setUniversitySso] = useState(false)
  const heading = useRef<HTMLHeadingElement>(null)

  useEffect(() => {
    heading.current?.focus()
    const controller = new AbortController()
    fetch('/api/auth/university', { cache: 'no-store', signal: controller.signal })
      .then(async (response) => {
        if (!response.ok) return
        const settings = await response.json() as { enabled: boolean }
        if (!controller.signal.aborted) setUniversitySso(settings.enabled)
      }).catch(() => { /* Keep the optional university sign-in link hidden. */ })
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

  const universityFailed = new URLSearchParams(window.location.search).get('universitySignIn') === 'failed'

  return (
    <>
      <h1 id="access-heading" ref={heading} tabIndex={-1}>Sign in</h1>
      <p className="intro">Sign in with your organization account.</p>
      {universityFailed && <p className="notice" role="alert">University sign-in could not be completed. Contact your university support team.</p>}
      {universitySso && <p className="access-help"><a href="/api/auth/university/sign-in">Sign in with your university account</a></p>}
      <form className="sign-in-form" onSubmit={handleSubmit}>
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
          <span className="button-arrow" aria-hidden="true">→</span>
        </button>
      </form>
      <p className="access-help">Need access? Contact your system administrator.</p>
    </>
  )
}
