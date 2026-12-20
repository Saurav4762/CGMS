import { useState } from 'react'
import type { FormEvent } from 'react'
import { SignOutControl } from '../features/auth/SignOutControl'
import { readJsonResponse, writeWithCsrf } from '../shared/api'

export function SuperAdminPage({ onSignedOut }: { onSignedOut: () => void }) {
  const [email, setEmail] = useState('')
  const [notice, setNotice] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  async function invite(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    setBusy(true)
    setError('')
    setNotice('')
    try {
      const response = await writeWithCsrf('/api/super-admin/administrator-invitation', { email })
      const result = await readJsonResponse<{ email: string }>(response, 'Couldn’t send the invitation.')
      setNotice(`Invitation sent to ${result.email}. The link expires in 24 hours.`)
      setEmail('')
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Couldn’t send the invitation.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <h1 id="access-heading">Super Admin</h1>
      <p className="intro">Invite the System Administrator for Gomendra Multiple College.
        Accepting the invitation transfers administrator access to the new account.</p>
      <form className="sign-in-form" onSubmit={invite}>
        <div className="field">
          <label htmlFor="administrator-email">Administrator email</label>
          <input id="administrator-email" type="email" autoComplete="off" value={email}
            onChange={event => setEmail(event.target.value)} maxLength={254} required readOnly={busy} />
        </div>
        {notice && <p className="intro" role="status">{notice}</p>}
        {error && <p className="notice" role="alert">{error}</p>}
        <button className="primary-button" disabled={busy}>{busy ? 'Sending…' : 'Send invitation'}</button>
      </form>
      <SignOutControl onSignedOut={onSignedOut} />
    </>
  )
}
