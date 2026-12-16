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
        <ul className="admin-records" role="list">
          {users.map((user) => (
            <li key={user.id}>
              <article className="admin-record" aria-labelledby={`user-name-${user.id}`}>
                <header className="admin-record-identity">
                  <h3 id={`user-name-${user.id}`}>{user.displayName}</h3>
                  <p className="directory-email">{user.email}</p>
                  <span className={user.isActive ? 'user-status active' : 'user-status'}>{user.isActive ? 'Active' : 'Inactive'}</span>
                </header>
                <dl className="admin-record-info">
                  <div>
                    <dt>Department</dt>
                    <dd>{(user.departmentId && departmentNames.get(user.departmentId)) || 'Unassigned'}</dd>
                  </div>
                  <div>
                    <dt>Roles</dt>
                    <dd>{user.roles.length === 0 ? 'No roles assigned' : (
                      <ul className="directory-roles" role="list">
                        {user.roles.map((grant) => (
                          <li key={`${grant.roleId}:${grant.departmentId ?? 'global'}`}>
                            <strong>{roleLabel(grant.name)}</strong>
                            <span>{grant.departmentId ? departmentNames.get(grant.departmentId) ?? 'Department' : 'Organization-wide'}</span>
                          </li>
                        ))}
                      </ul>
                    )}</dd>
                  </div>
                </dl>
                <div className="directory-actions admin-record-actions">
                  <button className="secondary-button admin-action-emphasis" type="button" aria-label={`Assign role to ${user.displayName}`}
                    onClick={() => onAssignRole(user)}>Assign role</button>
                  <button className="secondary-button" type="button" aria-label={`Change department for ${user.displayName}`}
                    onClick={() => onChangeDepartment(user)}>Change department</button>
                </div>
              </article>
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}
