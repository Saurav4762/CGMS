import { useState } from 'react'
import type { FormEvent } from 'react'
import { readJsonResponse, writeWithCsrf } from '../shared/api'
import { AccessLayout } from '../widgets/AccessLayout'

export function AcceptStaffInvitationPage({ token, onExit }: { token: string; onExit: () => void }) {
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [accepted, setAccepted] = useState(false)

  async function accept(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    setError('')
    const fields = new FormData(event.currentTarget)
    const password = String(fields.get('password') ?? '')
    if (password !== fields.get('confirmPassword')) {
      setError('The passwords do not match.')
      return
    }
    setBusy(true)
    try {
      const response = await writeWithCsrf('/api/auth/staff-invitations/accept', {
        token, displayName: String(fields.get('displayName') ?? ''), password,
      })
      await readJsonResponse<{ message: string }>(response, 'Couldn’t accept this invitation.')
      window.history.replaceState(null, '', window.location.pathname + window.location.search)
      setAccepted(true)
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Couldn’t accept this invitation.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <AccessLayout>
      <h1 id="access-heading">{accepted ? 'Account created' : 'Accept staff invitation'}</h1>
      {accepted ? <>
        <p className="intro" role="status">Sign in with the invited email and the password you just set.</p>
        <button className="primary-button sign-in-form" type="button" onClick={onExit}>Continue to sign in</button>
      </> : (
        <form className="sign-in-form" onSubmit={accept}>
          <div className="field">
            <label htmlFor="invite-name">Full name</label>
            <input id="invite-name" name="displayName" autoComplete="name" maxLength={200} required readOnly={busy} />
          </div>
          <div className="field">
            <label htmlFor="invite-password">Password</label>
            <input id="invite-password" name="password" type="password" autoComplete="new-password" minLength={8} maxLength={1024}
              aria-describedby="invite-password-hint" required readOnly={busy} />
            <p id="invite-password-hint" className="field-hint">Use at least 8 characters.</p>
          </div>
          <div className="field">
            <label htmlFor="invite-confirm">Confirm password</label>
            <input id="invite-confirm" name="confirmPassword" type="password" autoComplete="new-password" minLength={8} maxLength={1024}
              required readOnly={busy} />
          </div>
          {error && <p className="notice" role="alert">{error}</p>}
          <button className="primary-button" type="submit" disabled={busy}>{busy ? 'Creating account…' : 'Set password'}</button>
          <button className="secondary-button" type="button" onClick={onExit} disabled={busy}>Back to sign in</button>
        </form>
      )}
    </AccessLayout>
  )
}
