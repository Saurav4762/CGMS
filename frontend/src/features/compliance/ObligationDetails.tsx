import type { Obligation } from './api'

const dateFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeZone: 'UTC' })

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
                <tr key={task.id}>
                  <th scope="row">{task.ownerName}</th>
                  <td><time dateTime={task.dueDate}>{dateFormat.format(new Date(`${task.dueDate}T00:00:00Z`))}</time></td>
                  <td><span className="user-status active">{task.status.replace(/([a-z])([A-Z])/g, '$1 $2')}</span></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
