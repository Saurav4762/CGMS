import { useEffect, useRef, useState } from 'react'
import type { Account } from '../features/auth/api'
import type { ReviewDecision } from '../features/compliance/api'
import { EvidenceList } from '../features/compliance/EvidenceList'
import { getReviewQueue, reviewEvidenceUrl } from '../features/compliance/reviewApi'
import type { QueuedReview } from '../features/compliance/reviewApi'
import { ReviewDecisionDialog } from '../features/compliance/ReviewDecisionDialog'
import { ComplianceDetailJump, ComplianceNextAction, TaskDueDate, TaskOverview } from '../features/compliance/TaskOverview'
import { ComplianceNavigation } from '../widgets/ComplianceNavigation'
import { WorkspaceLayout } from '../widgets/WorkspaceLayout'
import './compliance-register.css'

type ComplianceReviewQueueProps = {
  account: Account
  onSignedOut: () => void
  onOpenAdmin?: () => void
  onOpenRegister: () => void
  onOpenTasks?: () => void
  onOpenGrievances?: () => void
  onOpenIntake?: () => void
}

export function ComplianceReviewQueuePage({
  account, onSignedOut, onOpenAdmin, onOpenRegister, onOpenTasks, onOpenGrievances, onOpenIntake,
}: ComplianceReviewQueueProps) {
  const heading = useRef<HTMLHeadingElement>(null)
  const [queue, setQueue] = useState<QueuedReview[] | null>(null)
  const [loadError, setLoadError] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [selectedId, setSelectedId] = useState('')
  const [decision, setDecision] = useState<ReviewDecision | null>(null)
  const [notice, setNotice] = useState('')

  useEffect(() => { heading.current?.focus() }, [])

  useEffect(() => {
    const controller = new AbortController()
    getReviewQueue(controller.signal).then(
      (items) => { if (!controller.signal.aborted) setQueue(items) },
      (failure: unknown) => {
        if (!controller.signal.aborted) {
          setLoadError(failure instanceof Error ? failure.message : 'Couldn’t load the review queue.')
        }
      },
    )
    return () => controller.abort()
  }, [attempt])

  function refresh() {
    setQueue(null)
    setNotice('')
    setLoadError('')
    setAttempt((current) => current + 1)
  }

  function finishReview(item: QueuedReview, saved: ReviewDecision) {
    setQueue((current) => current?.filter((entry) => entry.taskId !== item.taskId) ?? null)
    setSelectedId('')
    setNotice(saved === 'Approved' ? `Approved “${item.title}”.` : `Requested changes from ${item.ownerName}.`)
    requestAnimationFrame(() => heading.current?.focus())
  }

  const selected = queue?.find((item) => item.taskId === selectedId) ?? queue?.[0]

  return (
    <WorkspaceLayout auditEndpoint="/api/compliance/audit-log" name={account.displayName} role="Compliance Manager" onSignedOut={onSignedOut}
      navigation={
        <ComplianceNavigation current="review" onOpenAdmin={onOpenAdmin} onOpenRegister={onOpenRegister}
          onOpenReviewQueue={() => heading.current?.focus()} onOpenTasks={onOpenTasks} onOpenGrievances={onOpenGrievances}
          onOpenIntake={onOpenIntake} />
      }>
      <header className="directory-heading">
        <div>
          <h1 ref={heading} tabIndex={-1}>Review queue</h1>
        </div>
        <button className="secondary-button" type="button" onClick={refresh} disabled={!queue && !loadError}>Refresh queue</button>
      </header>
      <div role="status">{notice && <p className="directory-success">{notice}</p>}</div>
      {loadError ? <p className="notice" role="alert">{loadError}</p>
        : !queue ? <p className="directory-state" role="status">Loading submissions…</p> : (
          <div className="compliance-register">
            <section className="directory-card obligation-register-list" aria-labelledby="review-queue-title">
              <div className="directory-tools">
                <div>
                  <h2 id="review-queue-title">Awaiting review</h2>
                  <p>{queue.length} {queue.length === 1 ? 'submission' : 'submissions'}</p>
                </div>
              </div>
              {selected && <ComplianceDetailJump target="selected-review-task">Go to selected task</ComplianceDetailJump>}
              {queue.length === 0 ? (
                <p className="directory-state">No evidence is waiting for review.</p>
              ) : (
                <ul className="obligation-list">
                  {queue.map((item) => (
                    <li key={item.taskId}>
                      <button className="obligation-list-item review-list-item" type="button"
                        aria-pressed={selected?.taskId === item.taskId}
                        onClick={() => { setSelectedId(item.taskId); setNotice('') }}>
                        <span className="obligation-list-title">{item.title}</span>
                        <span className="obligation-list-department">{item.ownerName} · {item.departmentName}</span>
                        <span className="obligation-list-due"><TaskDueDate date={item.dueDate} status="AwaitingReview" showLabel /></span>
                      </button>
                    </li>
                  ))}
                </ul>
              )}
            </section>
            {selected && (
              <section id="selected-review-task" tabIndex={-1} className="directory-card obligation-details" aria-labelledby="review-detail-title">
                <TaskOverview headingId="review-detail-title" title={selected.title} status="AwaitingReview" dueDate={selected.dueDate} />
                <ComplianceNextAction hint="Check the submitted evidence below, then approve the task or request changes.">
                  <button className="secondary-button" type="button" onClick={() => setDecision('ChangesRequested')}>Request changes</button>
                  <button className="primary-button" type="button" onClick={() => setDecision('Approved')}>Approve task</button>
                </ComplianceNextAction>
                <div className="owner-task-section">
                  <h3>Submitted evidence</h3>
                  <EvidenceList files={[selected.evidence]} downloadUrl={() => reviewEvidenceUrl(selected)} />
                </div>
                <div className="owner-task-section">
                  <h3>Task details</h3>
                  <p className="obligation-description">{selected.description}</p>
                  <dl className="obligation-source task-metadata">
                    <div><dt>Assignee</dt><dd>{selected.ownerName}</dd></div>
                    <div><dt>Department</dt><dd>{selected.departmentName}</dd></div>
                    {selected.sourceReference && <div><dt>Source reference</dt><dd>{selected.sourceReference}</dd></div>}
                  </dl>
                </div>
                {selected.progressNote && (
                  <div className="owner-task-section">
                    <h3>Progress note</h3>
                    <p className="obligation-description">{selected.progressNote}</p>
                  </div>
                )}
              </section>
            )}
          </div>
        )}
      {decision && selected && <ReviewDecisionDialog item={selected} decision={decision}
        onSaved={() => finishReview(selected, decision)} onClose={() => setDecision(null)} />}
    </WorkspaceLayout>
  )
}
