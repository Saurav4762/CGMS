import { useEffect, useState } from 'react'
import { AcceptStaffInvitationPage } from '../pages/AcceptStaffInvitationPage'
import { StudentGrievancesPage } from '../pages/StudentGrievancesPage'
import { DemoStaffCredentialsPage } from '../pages/DemoStaffCredentialsPage'
import { SessionRoutes } from '../routes/SessionRoutes'

export function App() {
  const [hash, setHash] = useState(window.location.hash)
  useEffect(() => {
    const update = () => setHash(window.location.hash)
    window.addEventListener('hashchange', update)
    return () => window.removeEventListener('hashchange', update)
  }, [])

  function leavePublicPage() {
    window.history.replaceState(null, '', window.location.pathname + window.location.search)
    setHash('')
  }

  const invitation = new URLSearchParams(hash.slice(1)).get('staff-invite')
  if (invitation !== null) return <AcceptStaffInvitationPage token={invitation} onExit={leavePublicPage} />
  if (hash === '#student-grievances') return <StudentGrievancesPage onExit={leavePublicPage} />
  if (import.meta.env.DEV && hash === '#demo-staff') return <DemoStaffCredentialsPage />
  return <SessionRoutes />
}
