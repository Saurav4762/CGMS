import { useEffect, useRef, useState } from 'react'
import { signOut } from '../features/auth/api'
import type { Account } from '../features/auth/api'

type AccountPageProps = { account: Account; onSignedOut: () => void }

export function AccountPage({ account, onSignedOut }: AccountPageProps) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const heading = useRef<HTMLHeadingElement>(null)

  useEffect(() => {
    heading.current?.focus()
  }, [])

  async function handleSignOut() {
    if (busy) return
    setBusy(true)
    setError('')
    try {
      await signOut()
      onSignedOut()
    } catch (failure) {
      setError(failure instanceof Error ? failure.message : 'Sign-out failed. Try again.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <h1 id="access-heading" ref={heading} tabIndex={-1}>Your account</h1>
      <p className="intro">You’re signed in to CGMS.</p>
      <dl className="account-details">
        <div><dt>Name</dt><dd>{account.displayName}</dd></div>
        <div><dt>Email address</dt><dd>{account.email}</dd></div>
        <div>
          <dt>Roles</dt>
          <dd>
            {account.roles.length === 0 ? 'No roles assigned' : (
              <ul className="role-list">
                {account.roles.map(({ role, departmentId }) => (
                  <li key={`${role}:${departmentId ?? 'global'}`}>
                    {role.replace(/([a-z])([A-Z])/g, '$1 $2')}
                    {departmentId && ' (department)'}
                  </li>
                ))}
              </ul>
            )}
          </dd>
        </div>
      </dl>
      {error && <p className="notice" role="alert">{error}</p>}
      <button className="primary-button" type="button" onClick={handleSignOut} disabled={busy}>
        {busy ? 'Signing out…' : 'Sign out'}
      </button>
    </>
  )
}
