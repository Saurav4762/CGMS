import { useState } from 'react'
import { AcceptStaffInvitationPage } from '../pages/AcceptStaffInvitationPage'
import { SessionRoutes } from '../routes/SessionRoutes'

export function App() {
  const [invitation, setInvitation] = useState(() => new URLSearchParams(window.location.hash.slice(1)).get('staff-invite'))
  if (invitation !== null) {
    return <AcceptStaffInvitationPage token={invitation} onExit={() => {
      window.history.replaceState(null, '', window.location.pathname + window.location.search)
      setInvitation(null)
    }} />
  }
  return <SessionRoutes />
}
