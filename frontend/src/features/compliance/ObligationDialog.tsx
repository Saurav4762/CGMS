import { FormDialog } from '../../shared/FormDialog'
import { assignTask, createObligation } from './api'
import type { Assignee, ComplianceTask, Department, Obligation } from './api'

type ObligationDialogProps = { onClose: () => void } & (
  | { mode: 'create'; departments: Department[]; selectedDepartment: string; onCreated: (obligation: Obligation) => void }
  | { mode: 'assign'; obligation: Obligation; assignees: Assignee[]; onAssigned: (obligationId: string, task: ComplianceTask) => void }
)

export function ObligationDialog(props: ObligationDialogProps) {
  if (props.mode === 'assign') {
    return (
      <FormDialog title="Assign task" submitLabel="Assign task" description={props.obligation.title} onClose={props.onClose}
        onSubmit={async (fields) => {
          const task = await assignTask(
            props.obligation.id, String(fields.get('ownerId') ?? ''), String(fields.get('dueDate') ?? ''),
          )
          props.onAssigned(props.obligation.id, task)
        }}>
        <div className="field">
          <label htmlFor="task-assignee">Assign to</label>
          <select id="task-assignee" name="ownerId" required>
            <option value="">Choose a user</option>
            {props.assignees.map((user) => <option key={user.id} value={user.id}>{user.displayName} · {user.email}</option>)}
          </select>
        </div>
        <div className="field">
          <label htmlFor="task-due-date">Due date</label>
          <input id="task-due-date" name="dueDate" type="date" min={new Date().toISOString().slice(0, 10)} required />
        </div>
      </FormDialog>
    )
  }

  return (
    <FormDialog title="Create obligation" submitLabel="Create obligation" onClose={props.onClose}
      onSubmit={async (fields) => {
        props.onCreated(await createObligation({
          departmentId: String(fields.get('departmentId') ?? ''),
          title: String(fields.get('title') ?? ''),
          description: String(fields.get('description') ?? ''),
          sourceReference: String(fields.get('sourceReference') ?? '') || null,
        }))
      }}>
      <div className="field">
        <label htmlFor="obligation-title">Obligation title</label>
        <input id="obligation-title" name="title" maxLength={250} required />
      </div>
      <div className="field">
        <label htmlFor="obligation-department">Department</label>
        <select id="obligation-department" name="departmentId"
          defaultValue={props.selectedDepartment || (props.departments.length === 1 ? props.departments[0].id : '')} required>
          <option value="">Choose a department</option>
          {props.departments.map((department) => <option key={department.id} value={department.id}>{department.name}</option>)}
        </select>
      </div>
      <div className="field">
        <label htmlFor="obligation-description">Description</label>
        <textarea id="obligation-description" name="description" rows={4} maxLength={4000} required />
      </div>
      <div className="field">
        <label htmlFor="obligation-source">Source reference <span className="field-hint">(optional)</span></label>
        <input id="obligation-source" name="sourceReference" maxLength={500} />
      </div>
    </FormDialog>
  )
}
