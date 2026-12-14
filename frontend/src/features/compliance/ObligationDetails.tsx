import { Fragment } from 'react'
import type { Obligation } from './api'
import { EvidenceList } from './EvidenceList'
import { formatDueDate, taskStatusLabels } from './taskPresentation'

type ObligationDetailsProps = {
  obligation: Obligation
  canAssign: boolean
  onAssign: () => void
}

export function ObligationDetails({ obligation, canAssign, onAssign }: ObligationDetailsProps) {
  return (
    <section className="directory-card obligation-details" aria-labelledby="obligation-details-title">
      <div className="obligation-summary">
        <h2 id="obligation-details-title">{obligation.title}</h2>
        <p className="obligation-description">{obligation.description}</p>
        {obligation.sourceReference && (
          <dl className="obligation-source">
            <div><dt>Source reference</dt><dd>{obligation.sourceReference}</dd></div>
          </dl>
        )}
      </div>
      <div className="obligation-task-heading">
        <h3>Tasks</h3>
        <button className="secondary-button" type="button" onClick={onAssign} disabled={!canAssign}>Assign task</button>
      </div>
      {!canAssign && <p className="obligation-task-note">Add an active user to this department to assign tasks.</p>}
      {obligation.tasks.length === 0 ? <p className="obligation-task-note">No tasks assigned yet.</p> : (
        <div className="directory-table-wrap" role="region" aria-label="Assigned tasks" tabIndex={0}>
          <table className="directory-table obligation-task-table">
            <thead><tr><th scope="col">Assignee</th><th scope="col">Due date</th><th scope="col">Status</th></tr></thead>
            <tbody>
              {obligation.tasks.map((task) => (
                <Fragment key={task.id}>
                  <tr>
                    <th scope="row">{task.ownerName}</th>
                    <td><time dateTime={task.dueDate}>{formatDueDate(task.dueDate)}</time></td>
                    <td><span className="user-status active">{taskStatusLabels[task.status]}</span></td>
                  </tr>
                  {(task.progressNote || task.evidence.length > 0) && (
                    <tr>
                      <td className="register-task-evidence" colSpan={3}>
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
    </section>
  )
}
