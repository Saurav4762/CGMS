import { useEffect, useRef } from 'react'
import { SignOutControl } from '../features/auth/SignOutControl'
import type { Account } from '../features/auth/api'

type AccountPageProps = { account: Account; onSignedOut?: () => void }

export function AccountPage({ account, onSignedOut }: AccountPageProps) {
  const heading = useRef<HTMLHeadingElement>(null)

  useEffect(() => {
    heading.current?.focus()
  }, [])

  return (
    <>
      <h1 id="access-heading" ref={heading} tabIndex={-1}>Your account</h1>
      {account.roles.length === 0 && <p className="intro">Awaiting role assignment. Ask your administrator for workspace access.</p>}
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
      {onSignedOut && <SignOutControl onSignedOut={onSignedOut} />}
    </>
  )
}
