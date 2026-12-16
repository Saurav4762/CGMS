import { useState } from 'react'
import { Ellipsis } from 'lucide-react'
import { ActionMenu } from '../../shared/ActionMenu'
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
        <div className="directory-table-wrap" role="region" aria-label="Department directory table" tabIndex={0}>
          <table className="directory-table admin-department-table">
            <thead><tr><th scope="col">Name</th><th scope="col">Users</th><th scope="col">Escalation contact</th>
              <th scope="col" className="admin-actions-column"><span className="sr-only">Actions</span></th></tr></thead>
            <tbody>
              {departments.map((department) => (
                <tr key={department.id}>
                  <th scope="row">{department.name}</th>
                  <td>{members.get(department.id) ?? 0}</td>
                  <td>
                    <span>{department.escalationContactName ?? 'No contact set'}</span>
                    {department.escalationContactEmail && <span className="directory-email">{department.escalationContactEmail}</span>}
                  </td>
                  <td className="admin-actions-column">
                    <ActionMenu label={`Row actions for ${department.name}`} trigger={<Ellipsis aria-hidden="true" size={20} />}
                      actions={[
                        { label: 'Edit escalation contact', onSelect: () => setContactDepartment(department) },
                        { label: 'View users', onSelect: () => onViewUsers(department.id) },
                      ]} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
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
