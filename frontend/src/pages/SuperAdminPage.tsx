import { useState } from 'react'
import type { FormEvent } from 'react'
import type { Account } from '../features/auth/api'
import { readJsonResponse, writeWithCsrf } from '../shared/api'
import { WorkspaceLayout } from '../widgets/WorkspaceLayout'
import { WorkspaceNavButton } from '../widgets/WorkspaceNavButton'

export function SuperAdminPage({ account, onSignedOut }: { account: Account; onSignedOut: () => void }) {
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
    <WorkspaceLayout name={account.displayName} role="Super Admin" onSignedOut={onSignedOut}
      auditEndpoint="/api/super-admin/audit-log" navigation={
        <WorkspaceNavButton aria-current="page">Administrator invitation</WorkspaceNavButton>
      }>
      <section className="directory-card grievance-detail-section">
      <h1>Super Admin</h1>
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
      </section>
    </WorkspaceLayout>
  )
}
