import { WorkspaceNavButton } from '../widgets/WorkspaceNavButton'
import { useEffect, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import type { Account } from '../features/auth/api'
import { GrievanceClosurePanel } from '../features/grievances/GrievanceClosurePanel'
import { getClosureQueue } from '../features/grievances/grievanceClosureApi'
import type { ClosureItem } from '../features/grievances/grievanceClosureApi'
import { WorkspaceLayout } from '../widgets/WorkspaceLayout'
import './grievances.css'
import { GrievanceCaseJump, GrievanceStatusBadge } from '../features/grievances/GrievanceCaseHeader'

export function GrievanceClosurePage({ account, navigation, onSignedOut }: {
  account: Account; navigation: ReactNode; onSignedOut: () => void
}) {
  const heading = useRef<HTMLHeadingElement>(null)
  const [queue, setQueue] = useState<ClosureItem[] | null>(null)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [reference, setReference] = useState('')

  useEffect(() => { heading.current?.focus() }, [])
  useEffect(() => {
    const controller = new AbortController()
    getClosureQueue(controller.signal).then(
      (items) => { if (!controller.signal.aborted) setQueue(items) },
      (failure: unknown) => {
        if (!controller.signal.aborted) setError(failure instanceof Error ? failure.message : 'Couldn’t load the closure queue.')
      },
    )
    return () => controller.abort()
  }, [attempt])

  function refresh(message = '') {
    setNotice(message)
    setError('')
    setQueue(null)
    setAttempt((value) => value + 1)
  }

  const selected = queue?.find((item) => item.reference === reference) ?? queue?.[0]
  return (
    <WorkspaceLayout name={account.displayName} role="Grievance Reviewer" onSignedOut={onSignedOut} navigation={<>
      {navigation}
      <WorkspaceNavButton aria-current="page" onClick={() => heading.current?.focus()}>
        Grievance closure
      </WorkspaceNavButton>
    </>}>
      <header className="directory-heading">
        <h1 ref={heading} tabIndex={-1}>Grievance closure</h1>
        <button className="secondary-button" type="button" onClick={() => refresh()} disabled={!queue && !error}>Refresh cases</button>
      </header>
      <div role="status">{notice && <p className="directory-success">{notice}</p>}</div>
      {error ? <p className="notice" role="alert">{error}</p>
        : !queue ? <p className="directory-state" role="status">Loading resolved cases…</p> : (
          <div className="grievances-layout">
            <section className="directory-card" aria-labelledby="grievance-closure-list-title">
              <div className="directory-tools"><div>
                <h2 id="grievance-closure-list-title">Resolved cases</h2>
                <p>{queue.length} {queue.length === 1 ? 'case' : 'cases'}</p>
              </div></div>
              {selected && <GrievanceCaseJump />}
              {queue.length === 0 ? <p className="directory-state">No grievances are waiting for closure.</p> : (
                <ul className="case-list">
                  {queue.map((item) => <li key={item.reference}>
                    <button className="case-list-item" type="button" aria-pressed={selected?.reference === item.reference}
                      onClick={() => { setReference(item.reference); setNotice('') }}>
                      <span className="case-list-title">{item.subject}</span>
                      <span className="case-list-meta">{item.reference}</span>
                      <GrievanceStatusBadge status={item.shared ? 'Ready to close' : 'Ready to share'} />
                      <span className="case-list-department">{item.department ?? 'Unassigned'}</span>
                    </button>
                  </li>)}
                </ul>
              )}
            </section>
            {selected && <GrievanceClosurePanel key={`${selected.reference}:${attempt}`} reference={selected.reference} onSaved={refresh} />}
          </div>
        )}
    </WorkspaceLayout>
  )
}
