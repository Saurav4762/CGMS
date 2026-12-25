import { Ellipsis } from 'lucide-react'
import { useEffect, useId, useRef, useState } from 'react'
import { ActionMenu } from '../../shared/ActionMenu'
import { roleLabel } from './api'
import type { CatalogEntry, ManagedUser, RoleGrant } from './api'

type UserDirectoryProps = {
  users: ManagedUser[]
  total: number
  departments: CatalogEntry[]
  search: string
  departmentFilter: string
  onSearch: (value: string) => void
  onDepartmentFilter: (value: string) => void
  onAssignRole: (user: ManagedUser) => void
  onChangeDepartment: (user: ManagedUser) => void
  onChangeActive: (user: ManagedUser) => void
  onRevokeRole: (user: ManagedUser, grant: RoleGrant) => void
}

export function UserDirectory({
  users, total, departments, search, departmentFilter, onSearch, onDepartmentFilter, onAssignRole, onChangeDepartment,
  onChangeActive, onRevokeRole,
}: UserDirectoryProps) {
  const departmentNames = new Map(departments.map(({ id, name }) => [id, name]))
  const [selectedUserId, setSelectedUserId] = useState<string | null>(null)
  const selectedUser = users.find((user) => user.id === selectedUserId)
  const assignments = new Map<string, RoleGrant[]>()
  for (const grant of selectedUser?.roles ?? []) {
    const scopes = assignments.get(grant.name) ?? []
    scopes.push(grant)
    assignments.set(grant.name, scopes)
  }
  const dialog = useRef<HTMLDialogElement>(null)
  const dialogTitle = useId()
  const showRoles = selectedUser != null

  useEffect(() => {
    const element = dialog.current
    if (showRoles && element && !element.open) element.showModal()
    if (!showRoles && element?.open) element.close()
  }, [showRoles])

  return (
    <section className="directory-card admin-directory" aria-labelledby="directory-title">
      <div className="directory-tools">
        <div>
          <h2 id="directory-title">Users</h2>
          <p>{users.length} of {total} accounts</p>
        </div>
        <div className="directory-filters">
          <label className="directory-search">
            <span className="sr-only">Search users</span>
            <input type="search" placeholder="Search name or email" value={search}
              onChange={(event) => onSearch(event.target.value)} />
          </label>
          <label className="directory-department-filter">
            <span className="sr-only">Filter by department</span>
            <select value={departmentFilter} onChange={(event) => onDepartmentFilter(event.target.value)}>
              <option value="">All departments</option>
              <option value="unassigned">Unassigned</option>
              {departments.map(({ id, name }) => <option key={id} value={id}>{name}</option>)}
            </select>
          </label>
        </div>
      </div>
      {users.length === 0 ? (
        <p className="directory-state">{search.trim() || departmentFilter ? 'No users match the current filters.' : 'No users have been created.'}</p>
      ) : (
        <div className="directory-table-wrap" role="region" aria-label="User directory" tabIndex={0}>
          <table className="directory-table admin-user-table">
            <thead>
              <tr><th scope="col">Name</th><th scope="col">Department</th><th scope="col">Roles</th>
                <th scope="col" className="admin-status-column">Status</th>
                <th scope="col" className="admin-actions-column" aria-label="Actions" /></tr>
            </thead>
            <tbody>
              {users.map((user) => (
                <tr key={user.id}>
                  <th scope="row">
                    <span className="directory-user-name">{user.displayName}</span>
                    <span className="directory-email">{user.email}</span>
                  </th>
                  <td>{(user.departmentId && departmentNames.get(user.departmentId)) || 'Unassigned'}</td>
                  <td>{user.roles.length === 0 ? 'No roles assigned' : (
                    <button type="button" className="secondary-button directory-view-roles" aria-haspopup="dialog"
                      aria-label={`View roles for ${user.displayName} (${user.roles.length} assignments)`}
                      onClick={() => setSelectedUserId(user.id)}>View roles ({user.roles.length})</button>
                  )}</td>
                  <td className="admin-status-column"><span className={user.isActive ? 'user-status active' : 'user-status'}>{user.isActive ? 'Active' : 'Inactive'}</span></td>
                  <td className="admin-actions-column">
                    <ActionMenu label={`Row actions for ${user.displayName}`} trigger={<Ellipsis aria-hidden="true" size={20} />}
                      actions={[
                        { label: 'Assign role', onSelect: () => onAssignRole(user) },
                        { label: 'Change department', onSelect: () => onChangeDepartment(user) },
                        ...(!user.roles.some(grant => grant.name === 'SystemAdministrator') ? [
                          { label: user.isActive ? 'Deactivate staff' : 'Reactivate staff', onSelect: () => onChangeActive(user) },
                        ] : []),
                      ]} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <dialog className="user-dialog directory-roles-dialog" ref={dialog} aria-labelledby={dialogTitle}
        onClose={() => setSelectedUserId(null)}>
        <header>
          <h2 id={dialogTitle}>Role assignments</h2>
          <p>{selectedUser?.displayName}</p>
        </header>
        <div className="directory-role-groups">
          {[...assignments.entries()].map(([role, scopes]) => (
            <section key={role}>
              <h3>{roleLabel(role)}</h3>
              <ul>{scopes.map(grant => (
                <li key={grant.departmentId ?? 'global'}>
                  {grant.departmentId ? departmentNames.get(grant.departmentId) ?? 'Department' : 'Organization-wide'}
                  {role !== 'SystemAdministrator' && selectedUser && <button type="button" className="secondary-button"
                    onClick={() => { dialog.current?.close(); onRevokeRole(selectedUser, grant) }}>Remove role</button>}
                </li>
              ))}</ul>
            </section>
          ))}
        </div>
        <div className="dialog-actions">
          <button type="button" className="secondary-button" onClick={() => dialog.current?.close()}>Close</button>
        </div>
      </dialog>
    </section>
  )
}
