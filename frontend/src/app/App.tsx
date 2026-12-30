import { useEffect, useState } from 'react'
import { AcceptStaffInvitationPage } from '../pages/AcceptStaffInvitationPage'
import { StudentGrievancesPage } from '../pages/StudentGrievancesPage'
import { DemoStaffCredentialsPage } from '../pages/DemoStaffCredentialsPage'
import { SessionRoutes } from '../routes/SessionRoutes'
import { organizationSlug, tabFetch } from '../shared/tabSession'
import { OrganizationContext } from '../shared/organizationContext'
import { AccessLayout } from '../widgets/AccessLayout'

export function App() {
  const [hash, setHash] = useState(window.location.hash)
  const [organization, setOrganization] = useState<string | null>(null)
  const [organizationError, setOrganizationError] = useState('')
  useEffect(() => {
    const update = () => setHash(window.location.hash)
    window.addEventListener('hashchange', update)
    return () => window.removeEventListener('hashchange', update)
  }, [])

  useEffect(() => {
    if (!organizationSlug) return
    const controller = new AbortController()
    tabFetch('/api/organization', { signal: controller.signal, cache: 'no-store' }).then(async (response) => {
      if (response.status === 404) throw new Error('This organization is unavailable. Check the link with your administrator.')
      if (!response.ok) throw new Error('Could not load this organization. Refresh to try again.')
      const data = await response.json() as { name: string }
      if (!controller.signal.aborted) setOrganization(data.name)
    }).catch((failure: unknown) => {
      if (!controller.signal.aborted)
        setOrganizationError(failure instanceof Error ? failure.message : 'Could not load this organization.')
    })
    return () => controller.abort()
  }, [])

  function leavePublicPage() {
    window.history.replaceState(null, '', window.location.pathname + window.location.search)
    setHash('')
  }

  function renderPage() {
    if (organizationError || (/^\/org(?:\/|$)/i.test(window.location.pathname) && !organizationSlug))
      return <AccessLayout><h1 id="access-heading">Organization unavailable</h1>
        <p className="notice" role="alert">{organizationError || 'Check the organization link with your administrator.'}</p></AccessLayout>
    if (organizationSlug && !organization)
      return <AccessLayout><h1 id="access-heading">CGMS</h1><p role="status">Loading organization…</p></AccessLayout>

    const invitation = new URLSearchParams(hash.slice(1)).get('staff-invite')
    if (invitation !== null) return <AcceptStaffInvitationPage token={invitation} onExit={leavePublicPage} />
    if (hash === '#student-grievances') return <StudentGrievancesPage onExit={leavePublicPage} />
    if (!organizationSlug && import.meta.env.DEV && hash === '#demo-staff') return <DemoStaffCredentialsPage />
    return <SessionRoutes />
  }

  return <OrganizationContext.Provider value={organization}>{renderPage()}</OrganizationContext.Provider>
}
