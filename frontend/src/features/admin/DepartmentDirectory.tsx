import type { CatalogEntry, ManagedUser } from './api'

type DepartmentDirectoryProps = {
  departments: CatalogEntry[]
  users: ManagedUser[]
  onViewUsers: (departmentId: string) => void
}

export function DepartmentDirectory({ departments, users, onViewUsers }: DepartmentDirectoryProps) {
  const members = new Map<string, number>()
  for (const { departmentId } of users) {
    if (departmentId) members.set(departmentId, (members.get(departmentId) ?? 0) + 1)
  }

  return (
    <section className="directory-card" aria-labelledby="department-list-title">
      <div className="directory-tools">
        <div>
          <h2 id="department-list-title">Department directory</h2>
          <p>{departments.length} {departments.length === 1 ? 'department' : 'departments'}</p>
        </div>
      </div>
      {departments.length === 0 ? (
        <p className="directory-state">Create a department to assign users and scope roles.</p>
      ) : (
        <div className="directory-table-wrap" role="region" aria-label="Department directory" tabIndex={0}>
          <table className="directory-table department-table">
            <thead><tr><th scope="col">Name</th><th scope="col">Users</th><th scope="col">Actions</th></tr></thead>
            <tbody>
              {departments.map((department) => (
                <tr key={department.id}>
                  <th scope="row">{department.name}</th>
                  <td>{members.get(department.id) ?? 0}</td>
                  <td>
                    <button className="secondary-button" type="button" aria-label={`View users in ${department.name}`}
                      onClick={() => onViewUsers(department.id)}>View users</button>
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
