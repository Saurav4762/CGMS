import { WorkspaceNavButton } from '../widgets/WorkspaceNavButton'
import { useCallback, useEffect, useState } from 'react'
import type { ReactNode } from 'react'
import { getAccount } from '../features/auth/api'
import type { Account } from '../features/auth/api'
import { useSessionTimeout } from '../features/auth/useSessionTimeout'
import { AccountPage } from '../pages/AccountPage'
import { AdminDashboardPage } from '../pages/AdminDashboardPage'
import { CaseOfficerPage } from '../pages/CaseOfficerPage'
import { ComplianceRegisterPage } from '../pages/ComplianceRegisterPage'
import { ComplianceReviewQueuePage } from '../pages/ComplianceReviewQueuePage'
import { MyTasksPage } from '../pages/MyTasksPage'
import { MyGrievancesPage } from '../pages/MyGrievancesPage'
import { GrievanceIntakePage } from '../pages/GrievanceIntakePage'
import { GrievanceReviewPage } from '../pages/GrievanceReviewPage'
import { GrievanceClosurePage } from '../pages/GrievanceClosurePage'
import { SignInPage } from '../pages/SignInPage'
import { SuperAdminPage } from '../pages/SuperAdminPage'
import { AccessLayout } from '../widgets/AccessLayout'
import { WorkspaceAccountContext, WorkspaceNavigationContext } from '../widgets/WorkspaceNavigationContext'
import { clearTabNavigation, readTabSelection, rememberTabSelection } from '../shared/tabNavigation'

type Session = { status: 'loading' | 'unavailable' | 'signed-out' }
  | { status: 'signed-in'; account: Account }

const workspaces = ['admin', 'compliance', 'review', 'tasks', 'grievances', 'intake', 'cases', 'grievance-review', 'grievance-closure'] as const
type Workspace = typeof workspaces[number]

export function SessionRoutes() {
  const [session, setSession] = useState<Session>({ status: 'loading' })
  const [attempt, setAttempt] = useState(0)
  const [expired, setExpired] = useState(false)
  const [workspace, setWorkspace] = useState<Workspace>('admin')
  const navigationSessionId = session.status === 'signed-in' ? session.account.navigationSessionId : null

  useEffect(() => {
    const controller = new AbortController()
    getAccount(controller.signal).then(
      (account) => {
        if (!controller.signal.aborted) {
          if (account) setWorkspace(readTabSelection(account.navigationSessionId, 'workspace', workspaces, 'admin'))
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
    setExpired(false)
    setSession({ status: 'loading' })
    setAttempt((current) => current + 1)
  }

  const expireSession = useCallback(() => {
    if (navigationSessionId) clearTabNavigation(navigationSessionId)
    setWorkspace('admin')
    setExpired(true)
    setSession({ status: 'signed-out' })
  }, [navigationSessionId])
  useSessionTimeout(session.status === 'signed-in', expireSession)

  if (session.status === 'signed-in') {
    const { account } = session
    const withAccount = (content: ReactNode) => <WorkspaceAccountContext.Provider value={account}>{content}</WorkspaceAccountContext.Provider>
    const selectWorkspace = (next: Workspace) => {
      rememberTabSelection(account.navigationSessionId, 'workspace', next)
      setWorkspace(next)
    }
    const onSignedOut = () => {
      clearTabNavigation(account.navigationSessionId)
      setWorkspace('admin')
      setSession({ status: 'signed-out' })
    }
    const isAdmin = account.roles.some((grant) => grant.role === 'SystemAdministrator' && grant.departmentId === null)
    if (account.roles.some((grant) => grant.role === 'SuperAdmin' && grant.departmentId === null)) {
      return withAccount(<AccessLayout><SuperAdminPage onSignedOut={onSignedOut} /></AccessLayout>)
    }
    const managesCompliance = account.roles.some((grant) => grant.role === 'ComplianceManager')
    const ownsTasks = account.roles.some((grant) => grant.role === 'ComplianceOwner')
    const canFile = account.roles.some((grant) => grant.role === 'Filer')
    const canTriage = account.roles.some((grant) => grant.role === 'GrievanceIntakeOfficer')
    const investigatesCases = account.roles.some((grant) => grant.role === 'CaseOfficer')
    const reviewsGrievances = account.roles.some((grant) => grant.role === 'GrievanceReviewer')
    const openAdmin = isAdmin ? () => selectWorkspace('admin') : undefined
    const openRegister = () => selectWorkspace('compliance')
    const openTasks = ownsTasks ? () => selectWorkspace('tasks') : undefined
    const openGrievances = canFile ? () => selectWorkspace('grievances') : undefined
    const openIntake = canTriage ? () => selectWorkspace('intake') : undefined
    const staffNavigation = <>
        {openAdmin && <WorkspaceNavButton onClick={openAdmin}>Administration</WorkspaceNavButton>}
        {managesCompliance && <WorkspaceNavButton onClick={openRegister}>Obligation register</WorkspaceNavButton>}
        {openTasks && <WorkspaceNavButton onClick={openTasks}>My Tasks</WorkspaceNavButton>}
        {openGrievances && <WorkspaceNavButton onClick={openGrievances}>My grievances</WorkspaceNavButton>}
        {openIntake && <WorkspaceNavButton onClick={openIntake}>Intake queue</WorkspaceNavButton>}
    </>
    const assignedCasesLink = investigatesCases
      ? <WorkspaceNavButton onClick={() => selectWorkspace('cases')}>Assigned cases</WorkspaceNavButton> : null
    const grievanceReviewLink = reviewsGrievances
      ? <WorkspaceNavButton onClick={() => selectWorkspace('grievance-review')}>Grievance review queue</WorkspaceNavButton> : null
    const grievanceClosureLink = reviewsGrievances
      ? <WorkspaceNavButton onClick={() => selectWorkspace('grievance-closure')}>Grievance closure</WorkspaceNavButton> : null
    const reviewerNavigation = (active: 'review' | 'closure') => <>
      {staffNavigation}{assignedCasesLink}
      <WorkspaceNavButton aria-current={active === 'review' ? 'page' : undefined}
        onClick={() => selectWorkspace('grievance-review')}>Grievance review queue</WorkspaceNavButton>
      <WorkspaceNavButton aria-current={active === 'closure' ? 'page' : undefined}
        onClick={() => selectWorkspace('grievance-closure')}>Grievance closure</WorkspaceNavButton>
    </>
    const hasOtherWorkspace = isAdmin || managesCompliance || ownsTasks || canFile || canTriage
    if (reviewsGrievances && workspace === 'grievance-closure') {
      return withAccount(<GrievanceClosurePage account={account} onSignedOut={onSignedOut}
        navigation={reviewerNavigation('closure')} />)
    }
    if (reviewsGrievances && (workspace === 'grievance-review' || (!hasOtherWorkspace && !investigatesCases))) {
      return withAccount(<GrievanceReviewPage account={account} onSignedOut={onSignedOut}
        navigation={reviewerNavigation('review')} />)
    }
    if (investigatesCases && (workspace === 'cases' || !hasOtherWorkspace)) {
      return withAccount(<CaseOfficerPage account={account} onSignedOut={onSignedOut}
        navigation={<>{staffNavigation}{grievanceReviewLink}{grievanceClosureLink}</>} />)
    }

    function renderWorkspace() {
      if (canTriage && (workspace === 'intake' || (!isAdmin && !managesCompliance && !ownsTasks && !canFile))) {
        return <GrievanceIntakePage account={account} onSignedOut={onSignedOut} onOpenAdmin={openAdmin}
          onOpenRegister={managesCompliance ? openRegister : undefined} onOpenTasks={openTasks} onOpenGrievances={openGrievances} />
      }
      if (canFile && (workspace === 'grievances' || (!isAdmin && !managesCompliance && !ownsTasks))) {
        return <MyGrievancesPage account={account} onSignedOut={onSignedOut}
          onOpenAdmin={openAdmin} onOpenRegister={managesCompliance ? openRegister : undefined}
          onOpenTasks={openTasks} onOpenIntake={openIntake} />
      }
      if (managesCompliance && workspace === 'review') {
        return <ComplianceReviewQueuePage account={account} onSignedOut={onSignedOut}
          onOpenAdmin={openAdmin} onOpenRegister={openRegister} onOpenTasks={openTasks}
          onOpenGrievances={openGrievances} onOpenIntake={openIntake} />
      }
      if (ownsTasks && (workspace === 'tasks' || (!isAdmin && !managesCompliance))) {
        return <MyTasksPage account={account} onSignedOut={onSignedOut}
          onOpenAdmin={openAdmin} onOpenRegister={managesCompliance ? openRegister : undefined}
          onOpenGrievances={openGrievances} onOpenIntake={openIntake} />
      }
      if (managesCompliance && (!isAdmin || workspace === 'compliance')) {
        return <ComplianceRegisterPage account={account} onSignedOut={onSignedOut}
          onOpenAdmin={openAdmin} onOpenTasks={openTasks} onOpenReviewQueue={() => selectWorkspace('review')}
          onOpenGrievances={openGrievances} onOpenIntake={openIntake} />
      }
      if (isAdmin) {
        return <AdminDashboardPage account={account} onSignedOut={onSignedOut}
          onOpenCompliance={managesCompliance ? openRegister : undefined} onOpenTasks={openTasks}
          onOpenGrievances={openGrievances} onOpenIntake={openIntake} />
      }
      return <AccessLayout><AccountPage account={account} onSignedOut={onSignedOut} /></AccessLayout>
    }

    return withAccount(<WorkspaceNavigationContext.Provider value={<>{assignedCasesLink}{grievanceReviewLink}{grievanceClosureLink}</>}>
      {renderWorkspace()}
    </WorkspaceNavigationContext.Provider>)
  }
  if (session.status === 'signed-out') {
    return <AccessLayout signIn><SignInPage onSignedIn={refreshSession} expired={expired} /></AccessLayout>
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
