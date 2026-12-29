import { WorkspaceNavButton } from '../widgets/WorkspaceNavButton'
import { useEffect, useRef, useState } from 'react'
import type { Account } from '../features/auth/api'
import { getFilerWorkspace } from '../features/grievances/api'
import type { CaseDetails, FilerWorkspace } from '../features/grievances/api'
import { GrievanceCaseDetails } from '../features/grievances/GrievanceCaseDetails'
import { WorkspaceLayout } from '../widgets/WorkspaceLayout'
import { GrievanceSubmissionPage } from './GrievanceSubmissionPage'
import './grievances.css'
import { GrievanceCaseJump, GrievanceStatusBadge } from '../features/grievances/GrievanceCaseHeader'

type MyGrievancesProps = {
  account: Account
  onSignedOut: () => void
  onOpenAdmin?: () => void
  onOpenRegister?: () => void
  onOpenTasks?: () => void
  onOpenIntake?: () => void
}

const submittedDate = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' })

export function MyGrievancesPage({
  account, onSignedOut, onOpenAdmin, onOpenRegister, onOpenTasks, onOpenIntake,
}: MyGrievancesProps) {
  const heading = useRef<HTMLHeadingElement>(null)
  const [workspace, setWorkspace] = useState<FilerWorkspace | null>(null)
  const [loadError, setLoadError] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [view, setView] = useState<'cases' | 'submit'>('cases')
  const [selectedReference, setSelectedReference] = useState('')
  const [search, setSearch] = useState('')
  const [receipt, setReceipt] = useState('')

  useEffect(() => { if (view === 'cases') heading.current?.focus() }, [view])

  useEffect(() => {
    const controller = new AbortController()
    getFilerWorkspace(controller.signal).then(
      (result) => { if (!controller.signal.aborted) setWorkspace(result) },
      (failure: unknown) => {
        if (!controller.signal.aborted) {
          setLoadError(failure instanceof Error ? failure.message : 'Couldn’t load your grievances.')
        }
      },
    )
    return () => controller.abort()
  }, [attempt])

  function refresh() {
    setWorkspace(null)
    setLoadError('')
    setAttempt((current) => current + 1)
  }

  function trackSubmission(result: CaseDetails) {
    const { reference, subject, status, submittedAt } = result
    setWorkspace((current) => current && {
      ...current,
      cases: [{ reference, subject, status, submittedAt }, ...current.cases.filter((item) => item.reference !== reference)],
    })
    setSelectedReference(reference)
    setReceipt(reference)
    setSearch('')
    setView('cases')
  }

  const query = search.trim().toLowerCase()
  const cases = workspace?.cases.filter((item) =>
    item.reference.toLowerCase().includes(query) || item.subject.toLowerCase().includes(query)) ?? []
  const selected = cases.find((item) => item.reference === selectedReference) ?? cases[0]

  return (
    <WorkspaceLayout auditEndpoint="/api/grievances/audit-log" name={account.displayName} role="Filer" onSignedOut={onSignedOut}
      navigation={(
        <>
          {onOpenAdmin && <WorkspaceNavButton onClick={onOpenAdmin}>Administration</WorkspaceNavButton>}
          {onOpenRegister && <WorkspaceNavButton onClick={onOpenRegister}>Obligation register</WorkspaceNavButton>}
          {onOpenTasks && <WorkspaceNavButton onClick={onOpenTasks}>My Tasks</WorkspaceNavButton>}
          {onOpenIntake && <WorkspaceNavButton onClick={onOpenIntake}>Intake queue</WorkspaceNavButton>}
          <WorkspaceNavButton aria-current={view === 'cases' ? 'page' : undefined}
            onClick={() => setView('cases')}>My grievances</WorkspaceNavButton>
          <WorkspaceNavButton aria-current={view === 'submit' ? 'page' : undefined}
            disabled={!workspace} onClick={() => { setReceipt(''); setView('submit') }}>Submit grievance</WorkspaceNavButton>
        </>
      )}>
      {view === 'submit' && workspace ? (
        <GrievanceSubmissionPage categoryRoutes={workspace.categoryRoutes} departments={workspace.departments} allowsUnassigned={workspace.allowsUnassigned}
          onSubmitted={trackSubmission} onCancel={() => setView('cases')} />
      ) : (
        <>
          <header className="directory-heading">
            <div>
              <h1 ref={heading} tabIndex={-1}>My grievances</h1>
            </div>
            <div className="directory-actions">
              <button className="secondary-button" type="button" onClick={refresh} disabled={!workspace && !loadError}>Refresh status</button>
              <button className="primary-button" type="button" disabled={!workspace}
                onClick={() => { setReceipt(''); setView('submit') }}>Submit grievance</button>
            </div>
          </header>
          <div role="status">
            {receipt && <p className="directory-success">Grievance submitted. Your case reference is <strong>{receipt}</strong>.</p>}
          </div>
          {loadError ? <p className="notice" role="alert">{loadError}</p>
            : !workspace ? <p className="directory-state" role="status">Loading grievances…</p>
              : (
                <div className="grievances-layout">
                  <section className="directory-card" aria-labelledby="grievance-list-title">
                    <div className="directory-tools grievance-list-tools">
                      <div>
                        <h2 id="grievance-list-title">Cases</h2>
                        <p>{cases.length} of {workspace.cases.length} cases</p>
                      </div>
                      {workspace.cases.length > 0 && (
                        <label className="directory-search">
                          <span className="sr-only">Search grievances</span>
                          <input type="search" placeholder="Search reference or subject" value={search}
                            onChange={(event) => setSearch(event.target.value)} />
                        </label>
                      )}
                    </div>
                    {selected && <GrievanceCaseJump />}
                    {cases.length > 0 ? (
                      <ul className="case-list">
                        {cases.map((item) => (
                          <li key={item.reference}>
                            <button className="case-list-item" type="button" aria-pressed={selected?.reference === item.reference}
                              onClick={() => setSelectedReference(item.reference)}>
                              <span className="case-list-title">{item.subject}</span>
                              <span className="case-list-meta">{item.reference} · <time dateTime={item.submittedAt}>
                                {submittedDate.format(new Date(item.submittedAt))}
                              </time></span>
                              <GrievanceStatusBadge status={item.status} />
                            </button>
                          </li>
                        ))}
                      </ul>
                    ) : (
                      <p className="directory-state">{query ? 'No cases match your search.' : 'You haven’t submitted a grievance yet.'}</p>
                    )}
                  </section>
                  {selected && <GrievanceCaseDetails key={`${selected.reference}:${attempt}`} reference={selected.reference} />}
                </div>
              )}
        </>
      )}
    </WorkspaceLayout>
  )
}
