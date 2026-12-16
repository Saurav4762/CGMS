import { Ellipsis } from 'lucide-react'
import { ActionMenu } from '../../shared/ActionMenu'
import { roleLabel } from './api'
import type { CatalogEntry, ManagedUser } from './api'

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
}

export function UserDirectory({
  users, total, departments, search, departmentFilter, onSearch, onDepartmentFilter, onAssignRole, onChangeDepartment,
}: UserDirectoryProps) {
  const departmentNames = new Map(departments.map(({ id, name }) => [id, name]))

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
                <th scope="col" className="admin-actions-column"><span className="sr-only">Actions</span></th></tr>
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
                    <ul className="directory-roles" role="list">
                      {user.roles.map((grant) => {
                        const role = roleLabel(grant.name)
                        const scope = grant.departmentId ? departmentNames.get(grant.departmentId) ?? 'Department' : 'Organization-wide'
                        return <li key={`${grant.roleId}:${grant.departmentId ?? 'global'}`} title={`${role} · ${scope}`}>{role} · {scope}</li>
                      })}
                    </ul>
                  )}</td>
                  <td className="admin-status-column"><span className={user.isActive ? 'user-status active' : 'user-status'}>{user.isActive ? 'Active' : 'Inactive'}</span></td>
                  <td className="admin-actions-column">
                    <ActionMenu label={`Row actions for ${user.displayName}`} trigger={<Ellipsis aria-hidden="true" size={20} />}
                      actions={[
                        { label: 'Assign role', onSelect: () => onAssignRole(user) },
                        { label: 'Change department', onSelect: () => onChangeDepartment(user) },
                      ]} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}
