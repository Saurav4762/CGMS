import { useEffect, useState } from 'react'
import { getAccount } from '../features/auth/api'
import type { Account } from '../features/auth/api'
import { AccountPage } from '../pages/AccountPage'
import { AdminDashboardPage } from '../pages/AdminDashboardPage'
import { ComplianceRegisterPage } from '../pages/ComplianceRegisterPage'
import { ComplianceReviewQueuePage } from '../pages/ComplianceReviewQueuePage'
import { MyTasksPage } from '../pages/MyTasksPage'
import { SignInPage } from '../pages/SignInPage'
import { AccessLayout } from '../widgets/AccessLayout'

type Session = { status: 'loading' | 'unavailable' | 'signed-out' }
  | { status: 'signed-in'; account: Account }

export function SessionRoutes() {
  const [session, setSession] = useState<Session>({ status: 'loading' })
  const [attempt, setAttempt] = useState(0)
  const [workspace, setWorkspace] = useState<'admin' | 'compliance' | 'review' | 'tasks'>('admin')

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
    const ownsTasks = account.roles.some((grant) => grant.role === 'ComplianceOwner')
    const openAdmin = isAdmin ? () => setWorkspace('admin') : undefined
    const openRegister = () => setWorkspace('compliance')
    const openTasks = ownsTasks ? () => setWorkspace('tasks') : undefined
    if (managesCompliance && workspace === 'review') {
      return <ComplianceReviewQueuePage account={account} onSignedOut={onSignedOut}
        onOpenAdmin={openAdmin} onOpenRegister={openRegister} onOpenTasks={openTasks} />
    }
    if (ownsTasks && (workspace === 'tasks' || (!isAdmin && !managesCompliance))) {
      return <MyTasksPage account={account} onSignedOut={onSignedOut}
        onOpenAdmin={openAdmin} onOpenRegister={managesCompliance ? openRegister : undefined} />
    }
    if (managesCompliance && (!isAdmin || workspace === 'compliance')) {
      return <ComplianceRegisterPage account={account} onSignedOut={onSignedOut}
        onOpenAdmin={openAdmin} onOpenTasks={openTasks} onOpenReviewQueue={() => setWorkspace('review')} />
    }
    if (isAdmin) {
      return <AdminDashboardPage account={account} onSignedOut={onSignedOut}
        onOpenCompliance={managesCompliance ? openRegister : undefined} onOpenTasks={openTasks} />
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
