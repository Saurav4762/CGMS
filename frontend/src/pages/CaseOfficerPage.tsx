import { WorkspaceNavButton } from '../widgets/WorkspaceNavButton'
import { useEffect, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import type { Account } from '../features/auth/api'
import { CaseInvestigationPanel } from '../features/grievances/CaseInvestigationPanel'
import { getAssignedCases, investigationStatus } from '../features/grievances/caseOfficerApi'
import type { AssignedCase } from '../features/grievances/caseOfficerApi'
import { WorkspaceLayout } from '../widgets/WorkspaceLayout'
import './grievances.css'
import { GrievanceCaseJump, GrievanceStatusBadge } from '../features/grievances/GrievanceCaseHeader'

type CaseOfficerPageProps = { account: Account; onSignedOut: () => void; navigation: ReactNode }

export function CaseOfficerPage({ account, onSignedOut, navigation }: CaseOfficerPageProps) {
  const heading = useRef<HTMLHeadingElement>(null)
  const [cases, setCases] = useState<AssignedCase[] | null>(null)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [reference, setReference] = useState('')
  const [search, setSearch] = useState('')

  useEffect(() => { heading.current?.focus() }, [])

  useEffect(() => {
    const controller = new AbortController()
    getAssignedCases(controller.signal).then(
      (result) => { if (!controller.signal.aborted) setCases(result) },
      (failure: unknown) => {
        if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Couldn’t load assigned cases.')
      },
    )
    return () => controller.abort()
  }, [attempt])

  function refresh(message = '') {
    setNotice(message)
    setError('')
    setCases(null)
    setAttempt((current) => current + 1)
  }

  const query = search.trim().toLowerCase()
  const shown = cases?.filter((item) => item.reference.toLowerCase().includes(query) || item.subject.toLowerCase().includes(query)) ?? []
  const selected = shown.find((item) => item.reference === reference) ?? shown[0]

  return (
    <WorkspaceLayout auditEndpoint="/api/grievance-cases/audit-log" name={account.displayName} role="Case Officer" onSignedOut={onSignedOut} navigation={<>
      {navigation}
      <WorkspaceNavButton aria-current="page" onClick={() => heading.current?.focus()}>Assigned cases</WorkspaceNavButton>
    </>}>
      <header className="directory-heading">
        <h1 ref={heading} tabIndex={-1}>Assigned cases</h1>
        <button className="secondary-button" type="button" onClick={() => refresh()} disabled={!cases && !error}>Refresh cases</button>
      </header>
      <div role="status">{notice && <p className="directory-success">{notice}</p>}</div>
      {error ? <p className="notice" role="alert">{error}</p>
        : !cases ? <p className="directory-state" role="status">Loading assigned cases…</p> : (
          <div className="grievances-layout">
            <section className="directory-card" aria-labelledby="assigned-case-list-title">
              <div className="directory-tools grievance-list-tools">
                <div>
                  <h2 id="assigned-case-list-title">Grievances</h2>
                  <p>{shown.length} of {cases.length} cases</p>
                </div>
                {cases.length > 0 && <label className="directory-search">
                  <span className="sr-only">Search assigned cases</span>
                  <input type="search" value={search} placeholder="Search reference or subject"
                    onChange={(event) => setSearch(event.target.value)} />
                </label>}
              </div>
              {selected && <GrievanceCaseJump />}
              {shown.length === 0 ? <p className="directory-state">{query ? 'No cases match your search.' : 'You have no assigned cases.'}</p> : (
                <ul className="case-list">
                  {shown.map((item) => <li key={item.reference}>
                    <button className="case-list-item" type="button" aria-pressed={selected?.reference === item.reference}
                      onClick={() => { setReference(item.reference); setNotice('') }}>
                      <span className="case-list-title">{item.subject}</span>
                      <span className="case-list-meta">{item.reference}</span>
                      <GrievanceStatusBadge status={investigationStatus[item.status]} />
                      <span className="case-list-department">{item.department ?? 'Unassigned'}</span>
                    </button>
                  </li>)}
                </ul>
              )}
            </section>
            {selected && <CaseInvestigationPanel key={`${selected.reference}:${attempt}`} reference={selected.reference} onSaved={refresh} />}
          </div>
        )}
    </WorkspaceLayout>
  )
}
