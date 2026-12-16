import { useEffect, useRef, useState } from 'react'
import { createDepartment, getDirectory, roleLabel } from '../features/admin/api'
import type { AdminDirectory, ManagedDepartment, ManagedUser, RoleGrant } from '../features/admin/api'
import { FormDialog } from '../shared/FormDialog'
import { DepartmentDirectory } from '../features/admin/DepartmentDirectory'
import { GrievanceCategories } from '../features/admin/GrievanceCategories'
import { WorkflowDeadlines } from '../features/admin/WorkflowDeadlines'
import { AuditLog } from '../features/admin/AuditLog'
import { UserDialog } from '../features/admin/UserDialog'
import type { Account } from '../features/auth/api'
import { AdminLayout } from '../widgets/AdminLayout'
import { ReportingDashboard } from '../features/admin/ReportingDashboard'
import type { AdminSection } from '../widgets/AdminLayout'

type AdminDashboardProps = {
  account: Account; onSignedOut: () => void; onOpenCompliance?: () => void;
  onOpenTasks?: () => void; onOpenGrievances?: () => void; onOpenIntake?: () => void
}
type Editor = { mode: 'create-user' | 'create-department' } | { mode: 'assign' | 'department'; user: ManagedUser }

export function AdminDashboardPage({
  account, onSignedOut, onOpenCompliance, onOpenTasks, onOpenGrievances, onOpenIntake,
}: AdminDashboardProps) {
  const [directory, setDirectory] = useState<AdminDirectory | null>(null)
  const [loadError, setLoadError] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [search, setSearch] = useState('')
  const [section, setSection] = useState<AdminSection>('users')
  const [departmentFilter, setDepartmentFilter] = useState('')
  const [editor, setEditor] = useState<Editor | null>(null)
  const [notice, setNotice] = useState('')
  const heading = useRef<HTMLHeadingElement>(null)

  useEffect(() => {
    heading.current?.focus()
  }, [section])

  useEffect(() => {
    const controller = new AbortController()
    getDirectory(controller.signal).then(
      (data) => { if (!controller.signal.aborted) setDirectory(data) },
      (failure: unknown) => {
        if (!controller.signal.aborted) {
          setLoadError(failure instanceof Error ? failure.message : 'Couldn’t load the user directory.')
        }
      },
    )
    return () => controller.abort()
  }, [attempt])

  function addUser(user: ManagedUser) {
    setDirectory((current) => current && { ...current, users: [...current.users, user] })
    setSearch('')
    setDepartmentFilter('')
    setNotice(`Created ${user.displayName}. You can now assign a role.`)
  }

  function addRole(user: ManagedUser, grant: RoleGrant) {
    setDirectory((current) => current && {
      ...current,
      users: current.users.map((entry) => entry.id === user.id
        ? { ...entry, roles: [...entry.roles, grant] }
        : entry),
    })
    setNotice(`Assigned ${roleLabel(grant.name)} to ${user.displayName}.`)
  }

  function addDepartment(department: ManagedDepartment) {
    setDirectory((current) => current && {
      ...current,
      departments: [...current.departments, department].sort((first, second) => first.name.localeCompare(second.name)),
    })
    setNotice(`Created ${department.name}.`)
  }

  function saveDepartmentContact(department: ManagedDepartment) {
    setDirectory((current) => current && { ...current,
      departments: current.departments.map((item) => item.id === department.id ? department : item),
    })
    setNotice(`Saved the escalation contact for ${department.name}.`)
  }

  function changeUserDepartment(userId: string, departmentId: string | null) {
    setDirectory((current) => current && {
      ...current,
      users: current.users.map((user) => user.id === userId ? { ...user, departmentId } : user),
    })
    setNotice('Saved the user’s department.')
  }

  function changeSection(next: AdminSection) {
    setNotice('')
    if (next === 'users') setDepartmentFilter('')
    setSection(next)
  }

  function viewDepartmentUsers(departmentId: string) {
    setNotice('')
    setSearch('')
    setDepartmentFilter(departmentId)
    setSection('users')
  }

  const query = search.trim().toLowerCase()
  const membership = departmentFilter === 'unassigned' ? null : departmentFilter || undefined
  const users = directory?.users
    .filter((user) => membership === undefined || user.departmentId === membership)
    .filter((user) => user.displayName.toLowerCase().includes(query) || user.email.toLowerCase().includes(query))
    .sort((first, second) => first.displayName.localeCompare(second.displayName) || first.email.localeCompare(second.email))
  const departmentNames = new Map(directory?.departments.map((department) => [department.id, department.name]))
  const showingDepartments = section === 'departments'

  return (
    <AdminLayout name={account.displayName} onSignedOut={onSignedOut} onOpenCompliance={onOpenCompliance}
      onOpenTasks={onOpenTasks} onOpenGrievances={onOpenGrievances} onOpenIntake={onOpenIntake}
      section={section} onSectionChange={changeSection}>
      {section === 'reporting' ? <ReportingDashboard /> : section === 'audit' ? <AuditLog />
        : section === 'grievance-categories' ? <GrievanceCategories />
          : section === 'workflow-deadlines' ? <WorkflowDeadlines /> : <>
      <header className="directory-heading">
        <div>
          <h1 ref={heading} tabIndex={-1}>{showingDepartments ? 'Departments' : 'User management'}</h1>
          <p>{showingDepartments
            ? 'Manage departments, user membership, and escalation contacts.'
            : 'Manage user accounts, departments, and role assignments.'}</p>
        </div>
        <button className="primary-button dashboard-create" type="button" disabled={!directory}
          onClick={() => { setNotice(''); setEditor({ mode: showingDepartments ? 'create-department' : 'create-user' }) }}>
          <span aria-hidden="true">+</span> {showingDepartments ? 'Create department' : 'Create user'}
        </button>
      </header>
      <div role="status">{notice && <p className="directory-success">{notice}</p>}</div>
      {loadError ? (
        <div className="directory-state">
          <p className="notice" role="alert">{loadError}</p>
          <button className="secondary-button" type="button" onClick={() => {
            setLoadError('')
            setAttempt((current) => current + 1)
          }}>Try again</button>
        </div>
      ) : !directory ? <p className="directory-state" role="status">Loading directory…</p> : showingDepartments ? (
        <DepartmentDirectory departments={directory.departments} users={directory.users} onViewUsers={viewDepartmentUsers}
          onContactSaved={saveDepartmentContact} />
      ) : (
        <section className="directory-card" aria-labelledby="directory-title">
          <div className="directory-tools">
            <div>
              <h2 id="directory-title">Users</h2>
              <p>{users?.length ?? 0} of {directory.users.length} accounts</p>
            </div>
            <div className="directory-filters">
              <label className="directory-search">
                <span className="sr-only">Search users</span>
                <input type="search" placeholder="Search name or email" value={search}
                  onChange={(event) => setSearch(event.target.value)} />
              </label>
              <label className="directory-department-filter">
                <span className="sr-only">Filter by department</span>
                <select value={departmentFilter} onChange={(event) => setDepartmentFilter(event.target.value)}>
                  <option value="">All departments</option>
                  <option value="unassigned">Unassigned</option>
                  {directory.departments.map((department) =>
                    <option key={department.id} value={department.id}>{department.name}</option>)}
                </select>
              </label>
            </div>
          </div>
          {users && users.length > 0 ? (
            <div className="directory-table-wrap" role="region" aria-label="User directory" tabIndex={0}>
              <table className="directory-table">
                <thead><tr><th scope="col">Name</th><th scope="col">Department</th><th scope="col">Roles</th>
                  <th scope="col">Status</th><th scope="col">Actions</th></tr></thead>
                <tbody>
                  {users.map((user) => (
                    <tr key={user.id}>
                      <th scope="row">
                        <span className="directory-user-name">{user.displayName}</span>
                        <span className="directory-email">{user.email}</span>
                      </th>
                      <td>{(user.departmentId && departmentNames.get(user.departmentId)) || 'Unassigned'}</td>
                      <td>{user.roles.length === 0 ? <span className="directory-email">No roles</span> : (
                        <ul className="directory-roles">
                          {user.roles.map((grant) => (
                            <li key={`${grant.roleId}:${grant.departmentId ?? 'global'}`}>
                              {roleLabel(grant.name)}
                              {grant.departmentId && ` · ${departmentNames.get(grant.departmentId) ?? 'Department'}`}
                            </li>
                          ))}
                        </ul>
                      )}</td>
                      <td><span className={user.isActive ? 'user-status active' : 'user-status'}>{user.isActive ? 'Active' : 'Inactive'}</span></td>
                      <td>
                        <div className="directory-actions">
                          <button className="secondary-button" type="button" aria-label={`Assign role to ${user.displayName}`}
                            onClick={() => { setNotice(''); setEditor({ mode: 'assign', user }) }}>
                            Assign role
                          </button>
                          <button className="secondary-button" type="button" aria-label={`Change department for ${user.displayName}`}
                            onClick={() => { setNotice(''); setEditor({ mode: 'department', user }) }}>
                            Change department
                          </button>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          ) : <p className="directory-state">{query || departmentFilter ? 'No users match the current filters.' : 'No users have been created.'}</p>}
        </section>
      )}
      {editor?.mode === 'create-department' && (
        <FormDialog title="Create department" submitLabel="Create department" onClose={() => setEditor(null)}
          onSubmit={async (fields) => addDepartment(await createDepartment(String(fields.get('name') ?? '')))}>
          <div className="field">
            <label htmlFor="department-name">Department name</label>
            <input id="department-name" name="name" maxLength={200} required />
          </div>
        </FormDialog>
      )}
      {editor?.mode === 'create-user' && directory && (
        <UserDialog mode="create" departments={directory.departments} onCreated={addUser} onClose={() => setEditor(null)} />
      )}
      {editor?.mode === 'department' && directory && (
        <UserDialog mode="department" user={editor.user} departments={directory.departments}
          onDepartmentChanged={changeUserDepartment} onClose={() => setEditor(null)} />
      )}
      {editor?.mode === 'assign' && directory && (
        <UserDialog mode="assign" user={editor.user} roles={directory.roles} departments={directory.departments}
          onAssigned={addRole} onClose={() => setEditor(null)} />
      )}
      </>}
    </AdminLayout>
  )
}
