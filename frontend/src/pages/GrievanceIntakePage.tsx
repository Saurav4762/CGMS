import { WorkspaceNavButton } from '../widgets/WorkspaceNavButton'
import { useEffect, useRef, useState } from 'react'
import type { Account } from '../features/auth/api'
import { IntakeCasePanel } from '../features/grievances/IntakeCasePanel'
import { CaseAuditHistory } from '../features/grievances/CaseAuditHistory'
import { getIntakeQueue } from '../features/grievances/intakeApi'
import type { IntakeQueue, IntakeStatus } from '../features/grievances/intakeApi'
import { WorkspaceLayout } from '../widgets/WorkspaceLayout'
import './grievances.css'
import { GrievanceCaseJump, GrievanceStatusBadge } from '../features/grievances/GrievanceCaseHeader'

type IntakePageProps = {
  account: Account
  onSignedOut: () => void
  onOpenAdmin?: () => void
  onOpenRegister?: () => void
  onOpenTasks?: () => void
  onOpenGrievances?: () => void
}

const submittedDate = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium' })
const activeStatuses = new Set<IntakeStatus>(['Submitted', 'Acknowledged', 'Assigned', 'Investigating'])

export function GrievanceIntakePage({
  account, onSignedOut, onOpenAdmin, onOpenRegister, onOpenTasks, onOpenGrievances,
}: IntakePageProps) {
  const heading = useRef<HTMLHeadingElement>(null)
  const [view, setView] = useState<'queue' | 'audit'>('queue')
  const [queue, setQueue] = useState<IntakeQueue | null>(null)
  const [loadError, setLoadError] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [notice, setNotice] = useState('')
  const [selectedReference, setSelectedReference] = useState('')
  const [status, setStatus] = useState<IntakeStatus | 'active' | ''>('active')

  useEffect(() => { heading.current?.focus() }, [view])

  useEffect(() => {
    const controller = new AbortController()
    getIntakeQueue(controller.signal).then(
      (result) => { if (!controller.signal.aborted) setQueue(result) },
      (failure: unknown) => {
        if (!controller.signal.aborted) {
          setLoadError(failure instanceof Error ? failure.message : 'Couldn’t load the intake queue.')
        }
      },
    )
    return () => controller.abort()
  }, [attempt])

  function refresh(message = '') {
    setNotice(message)
    setQueue(null)
    setLoadError('')
    setAttempt((current) => current + 1)
  }

  const cases = queue?.cases.filter((item) => !status ||
    (status === 'active' ? activeStatuses.has(item.status) : item.status === status)) ?? []
  const departmentNames = new Map(queue?.departments.map((department) => [department.id, department.name]))
  const selected = cases.find((item) => item.reference === selectedReference) ?? cases[0]

  return (
    <WorkspaceLayout name={account.displayName} role="Grievance Intake Officer" onSignedOut={onSignedOut}
      navigation={(
        <>
          {onOpenAdmin && <WorkspaceNavButton onClick={onOpenAdmin}>Administration</WorkspaceNavButton>}
          {onOpenRegister && <WorkspaceNavButton onClick={onOpenRegister}>Obligation register</WorkspaceNavButton>}
          {onOpenTasks && <WorkspaceNavButton onClick={onOpenTasks}>My Tasks</WorkspaceNavButton>}
          {onOpenGrievances && <WorkspaceNavButton onClick={onOpenGrievances}>My grievances</WorkspaceNavButton>}
          <WorkspaceNavButton aria-current={view === 'queue' ? 'page' : undefined} onClick={() => setView('queue')}>
            Intake queue
          </WorkspaceNavButton>
          <WorkspaceNavButton aria-current={view === 'audit' ? 'page' : undefined} onClick={() => setView('audit')}>
            Audit log
          </WorkspaceNavButton>
        </>
      )}>
      <header className="directory-heading">
        <div>
          <h1 ref={heading} tabIndex={-1}>{view === 'audit' ? 'Intake audit log' : 'Grievance intake queue'}</h1>
        </div>
        {view === 'queue' && <button className="secondary-button" type="button" onClick={() => refresh()} disabled={!queue && !loadError}>
          Refresh queue
        </button>}
      </header>
      {view === 'audit' ? <CaseAuditHistory endpoint="/api/grievance-intake/audit-log" /> : <>
      <div role="status">{notice && <p className="directory-success">{notice}</p>}</div>
      {loadError ? <p className="notice" role="alert">{loadError}</p>
        : !queue ? <p className="directory-state" role="status">Loading cases…</p> : (
          <div className="grievances-layout">
            <section className="directory-card" aria-labelledby="intake-list-title">
              <div className="directory-tools grievance-list-tools">
                <div>
                  <h2 id="intake-list-title">Grievance cases</h2>
                  <p>{cases.length} of {queue.cases.length} cases</p>
                </div>
                {queue.cases.length > 0 && (
                  <>
                    <label className="directory-department-filter">
                      <span className="sr-only">Filter by intake status</span>
                      <select value={status} onChange={(event) => setStatus(event.target.value as IntakeStatus | 'active' | '')}>
                        <option value="active">Active intake</option>
                        <option value="">All statuses</option>
                        <option value="Submitted">Submitted</option>
                        <option value="Acknowledged">Acknowledged</option>
                        <option value="Assigned">Assigned</option>
                        <option value="Investigating">Investigating</option>
                        <option value="AwaitingReview">Awaiting review</option>
                        <option value="Resolved">Resolved</option>
                        <option value="Closed">Closed</option>
                        <option value="Cancelled">Cancelled</option>
                      </select>
                    </label>
                  </>
                )}
              </div>
              {selected && <GrievanceCaseJump />}
              {cases.length === 0 ? (
                <p className="directory-state">{status ? 'No cases match this status.' : 'No grievances are available.'}</p>
              ) : (
                <ul className="case-list">
                  {cases.map((item) => (
                    <li key={item.reference}>
                      <button className="case-list-item" type="button" aria-pressed={selected?.reference === item.reference}
                        onClick={() => { setSelectedReference(item.reference); setNotice('') }}>
                        <span className="case-list-title">{item.subject}</span>
                        <span className="case-list-meta">{item.reference} · <time dateTime={item.submittedAt}>
                          {submittedDate.format(new Date(item.submittedAt))}
                        </time></span>
                        <GrievanceStatusBadge status={item.status} />
                        <span className="case-list-department">
                          {(item.departmentId && departmentNames.get(item.departmentId)) || 'Unassigned'}
                        </span>
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </section>
            {selected && <IntakeCasePanel key={`${selected.reference}:${attempt}`} reference={selected.reference}
              departments={queue.departments} categories={queue.categories} allowsUnassigned={queue.allowsUnassigned}
              onChanged={refresh} onCancelled={(reference) => {
                setSelectedReference(reference)
                setStatus('Cancelled')
                refresh(`Cancelled ${reference}.`)
              }} />}
          </div>
        )}
      </>}
    </WorkspaceLayout>
  )
}
