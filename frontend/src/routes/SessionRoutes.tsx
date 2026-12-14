import { useEffect, useState } from 'react'
import { getAccount } from '../features/auth/api'
import type { Account } from '../features/auth/api'
import { AccountPage } from '../pages/AccountPage'
import { AdminDashboardPage } from '../pages/AdminDashboardPage'
import { ComplianceRegisterPage } from '../pages/ComplianceRegisterPage'
import { SignInPage } from '../pages/SignInPage'
import { AccessLayout } from '../widgets/AccessLayout'

type Session = { status: 'loading' | 'unavailable' | 'signed-out' }
  | { status: 'signed-in'; account: Account }

export function SessionRoutes() {
  const [session, setSession] = useState<Session>({ status: 'loading' })
  const [attempt, setAttempt] = useState(0)
  const [workspace, setWorkspace] = useState<'admin' | 'compliance'>('admin')

  useEffect(() => {
    const controller = new AbortController()
    getAccount(controller.signal).then(
      (account) => {
        if (!controller.signal.aborted) {
          setSession(account ? { status: 'signed-in', account } : { status: 'signed-out' })
        }
      },
      () => {
        if (!controller.signal.aborted) setSession({ status: 'unavailable' })
      },
    )
    return () => controller.abort()
  }, [attempt])

  function refreshSession() {
    setSession({ status: 'loading' })
    setAttempt((current) => current + 1)
  }

  if (session.status === 'signed-in') {
    const { account } = session
    const onSignedOut = () => {
      setWorkspace('admin')
      setSession({ status: 'signed-out' })
    }
    const isAdmin = account.roles.some((grant) => grant.role === 'SystemAdministrator' && grant.departmentId === null)
    const managesCompliance = account.roles.some((grant) => grant.role === 'ComplianceManager')
    if (managesCompliance && (!isAdmin || workspace === 'compliance')) {
      return <ComplianceRegisterPage account={account} onSignedOut={onSignedOut}
        onOpenAdmin={isAdmin ? () => setWorkspace('admin') : undefined} />
    }
    if (isAdmin) {
      return <AdminDashboardPage account={account} onSignedOut={onSignedOut}
        onOpenCompliance={managesCompliance ? () => setWorkspace('compliance') : undefined} />
    }
    return <AccessLayout><AccountPage account={account} onSignedOut={onSignedOut} /></AccessLayout>
  }
  if (session.status === 'signed-out') {
    return <AccessLayout><SignInPage onSignedIn={refreshSession} /></AccessLayout>
  }

  return (
    <AccessLayout>
      <h1 id="access-heading">Sign in</h1>
      {session.status === 'loading' ? (
        <p className="intro" role="status">Checking your session…</p>
      ) : (
        <>
          <p className="notice" role="alert">Couldn’t connect to CGMS. Check that the API is running and try again.</p>
          <button className="primary-button" type="button" onClick={refreshSession}>Try again</button>
        </>
      )}
    </AccessLayout>
  )
}
