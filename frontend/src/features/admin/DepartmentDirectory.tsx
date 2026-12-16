import { useState } from 'react'
import { FormDialog } from '../../shared/FormDialog'
import { setEscalationContact } from './api'
import type { ManagedDepartment, ManagedUser } from './api'

type DepartmentDirectoryProps = {
  departments: ManagedDepartment[]
  users: ManagedUser[]
  onViewUsers: (departmentId: string) => void
  onContactSaved: (department: ManagedDepartment) => void
}

export function DepartmentDirectory({ departments, users, onViewUsers, onContactSaved }: DepartmentDirectoryProps) {
  const [contactDepartment, setContactDepartment] = useState<ManagedDepartment | null>(null)
  const members = new Map<string, number>()
  for (const { departmentId } of users) {
    if (departmentId) members.set(departmentId, (members.get(departmentId) ?? 0) + 1)
  }

  return (
    <section className="directory-card admin-directory" aria-labelledby="department-list-title">
      <div className="directory-tools">
        <div>
          <h2 id="department-list-title">Department directory</h2>
          <p>{departments.length} {departments.length === 1 ? 'department' : 'departments'}</p>
        </div>
      </div>
      {departments.length === 0 ? (
        <p className="directory-state">Create a department to assign users and scope roles.</p>
      ) : (
        <ul className="admin-records" role="list">
          {departments.map((department) => {
            const memberCount = members.get(department.id) ?? 0
            return (
              <li key={department.id}>
                <article className="admin-record" aria-labelledby={`department-name-${department.id}`}>
                  <header className="admin-record-identity">
                    <h3 id={`department-name-${department.id}`}>{department.name}</h3>
                    <p className="directory-email">{memberCount} {memberCount === 1 ? 'user' : 'users'}</p>
                  </header>
                  <dl className="admin-record-info">
                    <div>
                      <dt>Escalation contact</dt>
                      <dd>
                        <span>{department.escalationContactName ?? 'No contact set'}</span>
                        {department.escalationContactEmail && <span className="directory-email">{department.escalationContactEmail}</span>}
                      </dd>
                    </div>
                  </dl>
                  <div className="directory-actions admin-record-actions">
                    <button className="secondary-button admin-action-emphasis" type="button" aria-label={`Edit escalation contact for ${department.name}`}
                      onClick={() => setContactDepartment(department)}>Edit escalation contact</button>
                    <button className="secondary-button" type="button" aria-label={`View users in ${department.name}`}
                      onClick={() => onViewUsers(department.id)}>View users</button>
                  </div>
                </article>
              </li>
            )
          })}
        </ul>
      )}
      {contactDepartment && <FormDialog title="Edit escalation contact" description={contactDepartment.name} submitLabel="Save contact"
        onClose={() => setContactDepartment(null)} onSubmit={async (fields) => {
          onContactSaved(await setEscalationContact(contactDepartment.id, String(fields.get('name') ?? ''), String(fields.get('email') ?? '')))
        }}>
        <div className="field">
          <label htmlFor="escalation-name">Contact name or team</label>
          <input id="escalation-name" name="name" maxLength={200} defaultValue={contactDepartment.escalationContactName ?? ''} />
        </div>
        <div className="field">
          <label htmlFor="escalation-email">Contact email</label>
          <input id="escalation-email" name="email" type="email" maxLength={254} defaultValue={contactDepartment.escalationContactEmail ?? ''} />
          <p className="field-hint">Leave both fields blank to clear the contact.</p>
        </div>
      </FormDialog>}
    </section>
  )
}
