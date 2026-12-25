import { Fragment } from 'react'
import type { ComplianceTask, Obligation } from './api'
import { EvidenceList } from './EvidenceList'
import { ComplianceNextAction, TaskDueDate, TaskStatusBadge } from './TaskOverview'

type ObligationDetailsProps = {
  obligation: Obligation
  canAssign: boolean
  onAssign: () => void
  onReassign: (task: ComplianceTask) => void
  onOpenReviewQueue: () => void
}

export function ObligationDetails({ obligation, canAssign, onAssign, onReassign, onOpenReviewQueue }: ObligationDetailsProps) {
  const awaitsReview = obligation.tasks.some((task) => task.status === 'AwaitingReview')
  const nextAction = awaitsReview ? 'Evidence is ready to review.' : canAssign ? 'Assign a task to set its owner and due date.'
    : 'Grant an active user Compliance Owner access to assign tasks in this department.'

  return (
    <section id="selected-obligation" tabIndex={-1} className="directory-card obligation-details" aria-labelledby="obligation-details-title">
      <header className="obligation-summary">
        <h2 id="obligation-details-title">{obligation.title}</h2>
      </header>
      <ComplianceNextAction hint={nextAction}>
        <button className={awaitsReview ? 'secondary-button' : 'primary-button'} type="button" onClick={onAssign} disabled={!canAssign}>Assign task</button>
        {awaitsReview && <button className="primary-button" type="button" onClick={onOpenReviewQueue}>Open review queue</button>}
      </ComplianceNextAction>
      <div className="obligation-task-heading">
        <h3>Tasks</h3>
      </div>
      {obligation.tasks.length === 0 ? <p className="obligation-task-note">No tasks assigned yet.</p> : (
        <div className="directory-table-wrap" role="region" aria-label="Assigned tasks" tabIndex={0}>
          <table className="directory-table obligation-task-table">
            <thead><tr><th scope="col">Assignee</th><th scope="col">Due date</th><th scope="col">Status</th><th scope="col">Actions</th></tr></thead>
            <tbody>
              {obligation.tasks.map((task) => (
                <Fragment key={task.id}>
                  <tr>
                    <th scope="row">{task.ownerName}</th>
                    <td><TaskDueDate date={task.dueDate} status={task.status} /></td>
                    <td><TaskStatusBadge status={task.status} /></td>
                    <td>{task.status !== 'Completed' && <button type="button" className="secondary-button"
                      disabled={!canAssign} onClick={() => onReassign(task)}>Reassign</button>}</td>
                  </tr>
                  {(task.progressNote || task.evidence.length > 0) && (
                    <tr>
                      <td className="register-task-evidence" colSpan={4}>
                        <details>
                          <summary>Progress and evidence for {task.ownerName}</summary>
                          {task.progressNote && <p className="obligation-description">{task.progressNote}</p>}
                          <EvidenceList files={task.evidence} downloadUrl={(id) =>
                            `/api/compliance/obligations/${obligation.id}/tasks/${task.id}/evidence/${id}`} />
                        </details>
                      </td>
                    </tr>
                  )}
                </Fragment>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <div className="owner-task-section">
        <h3>Obligation details</h3>
        <p className="obligation-description">{obligation.description}</p>
        {obligation.sourceReference && (
          <dl className="obligation-source">
            <div><dt>Source reference</dt><dd>{obligation.sourceReference}</dd></div>
          </dl>
        )}
      </div>
    </section>
  )
}
