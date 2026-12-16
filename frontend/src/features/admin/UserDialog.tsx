import { useState } from 'react'
import { FormDialog } from '../../shared/FormDialog'
import { assignRole, createUser, roleLabel, setUserDepartment } from './api'
import type { CatalogEntry, ManagedUser, RoleGrant } from './api'

type UserDialogProps = { onClose: () => void; departments: CatalogEntry[] } & (
  | { mode: 'create'; onCreated: (user: ManagedUser) => void }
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

  if (props.mode === 'department') {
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

  return (
    <FormDialog title="Create user" submitLabel="Create user" onClose={props.onClose}
      onSubmit={async (fields) => {
        const user = await createUser({
          displayName: String(fields.get('displayName') ?? ''),
          email: String(fields.get('email') ?? ''),
          password: String(fields.get('password') ?? ''),
          departmentId: String(fields.get('department') ?? '') || null,
        })
        props.onCreated(user)
      }}>
      <div className="field">
        <label htmlFor="new-user-name">Full name</label>
        <input id="new-user-name" name="displayName" autoComplete="off" maxLength={200} required />
      </div>
      <div className="field">
        <label htmlFor="new-user-email">Email address</label>
        <input id="new-user-email" name="email" type="email" autoComplete="off" maxLength={254} required />
      </div>
      <div className="field">
        <label htmlFor="new-user-department">Department</label>
        <select id="new-user-department" name="department">
          <option value="">Unassigned</option>
          {departmentOptions}
        </select>
      </div>
      <div className="field">
        <label htmlFor="new-user-password">Initial password</label>
        <input id="new-user-password" name="password" type="password" autoComplete="new-password"
          minLength={12} maxLength={1024} required aria-describedby="password-guide" />
        <p id="password-guide" className="field-hint">Use at least 12 characters.</p>
      </div>
    </FormDialog>
  )
}
