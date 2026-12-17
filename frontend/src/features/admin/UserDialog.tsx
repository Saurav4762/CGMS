import { useState } from 'react'
import { FormDialog } from '../../shared/FormDialog'
import { assignRole, roleLabel, setUserDepartment } from './api'
import type { CatalogEntry, ManagedUser, RoleGrant } from './api'

type UserDialogProps = { onClose: () => void; departments: CatalogEntry[] } & (
  | { mode: 'assign'; user: ManagedUser; roles: CatalogEntry[];
      onAssigned: (user: ManagedUser, grant: RoleGrant) => void }
  | { mode: 'department'; user: ManagedUser; onDepartmentChanged: (userId: string, departmentId: string | null) => void }
)

export function UserDialog(props: UserDialogProps) {
  const [roleId, setRoleId] = useState('')
  const departmentOptions = props.departments.map((department) =>
    <option key={department.id} value={department.id}>{department.name}</option>)

  if (props.mode === 'assign') {
    const globalOnly = props.roles.some((role) => role.id === roleId && role.name === 'SystemAdministrator')
    return (
      <FormDialog title="Assign role" submitLabel="Assign role" description={`${props.user.displayName} · ${props.user.email}`} onClose={props.onClose}
        onSubmit={async (fields) => {
          const grant = await assignRole(props.user.id, roleId, String(fields.get('department') ?? '') || null)
          props.onAssigned(props.user, grant)
        }}>
        <div className="field">
          <label htmlFor="role-select">Role</label>
          <select id="role-select" value={roleId} onChange={(event) => setRoleId(event.target.value)} required>
            <option value="">Choose a role</option>
            {props.roles.map((role) => <option key={role.id} value={role.id}>{roleLabel(role.name)}</option>)}
          </select>
        </div>
        <div className="field">
          <label htmlFor="role-scope">Scope</label>
          <select key={String(globalOnly)} id="role-scope" name="department" disabled={globalOnly} aria-describedby="role-scope-help">
            <option value="">Organization-wide</option>
            {!globalOnly && departmentOptions}
          </select>
          <p className="field-hint" id="role-scope-help">{globalOnly
            ? 'System Administrators manage users and roles across the organization.'
            : 'Choose a department to limit this role’s access to that department.'}</p>
        </div>
      </FormDialog>
    )
  }

  return (
    <FormDialog title="Change department" submitLabel="Save department" description={`${props.user.displayName} · ${props.user.email}`} onClose={props.onClose}
      onSubmit={async (fields) => {
        const { userId, departmentId } = await setUserDepartment(
          props.user.id, String(fields.get('department') ?? '') || null,
        )
        props.onDepartmentChanged(userId, departmentId)
      }}>
      <div className="field">
        <label htmlFor="user-department">Department</label>
        <select id="user-department" name="department" defaultValue={props.user.departmentId ?? ''}>
          <option value="">Unassigned</option>
          {departmentOptions}
        </select>
        <p className="field-hint">Use Assign role to grant access within a department.</p>
      </div>
    </FormDialog>
  )
}
