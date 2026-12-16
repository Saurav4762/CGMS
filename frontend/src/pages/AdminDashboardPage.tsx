import { useEffect, useRef, useState } from 'react'
import { createDepartment, getDirectory, roleLabel } from '../features/admin/api'
import type { AdminDirectory, ManagedDepartment, ManagedUser, RoleGrant } from '../features/admin/api'
import { FormDialog } from '../shared/FormDialog'
import { DepartmentDirectory } from '../features/admin/DepartmentDirectory'
import { GrievanceCategories } from '../features/admin/GrievanceCategories'
import { WorkflowDeadlines } from '../features/admin/WorkflowDeadlines'
import { AuditLog } from '../features/admin/AuditLog'
import { UserDialog } from '../features/admin/UserDialog'
import { UserDirectory } from '../features/admin/UserDirectory'
import type { Account } from '../features/auth/api'
import { AdminLayout } from '../widgets/AdminLayout'
import { ReportingDashboard } from '../features/admin/ReportingDashboard'
import type { AdminSection } from '../widgets/AdminLayout'
import './admin-dashboard.css'

type AdminDashboardProps = {
  account: Account; onSignedOut: () => void; onOpenCompliance?: () => void;
  onOpenTasks?: () => void; onOpenGrievances?: () => void; onOpenIntake?: () => void
}
type Editor = { mode: 'create-user' | 'create-department' } | { mode: 'assign' | 'department'; user: ManagedUser }
type DirectoryNotice = { message: string; createdUserId?: string }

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
  const [notice, setNotice] = useState<DirectoryNotice | null>(null)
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
    setNotice({ message: `Created ${user.displayName}.`, createdUserId: user.id })
  }

  function openRoleEditor(user: ManagedUser) {
    setEditor({ mode: 'assign', user })
  }

  function addRole(user: ManagedUser, grant: RoleGrant) {
    setDirectory((current) => current && {
      ...current,
      users: current.users.map((entry) => entry.id === user.id
        ? { ...entry, roles: [...entry.roles, grant] }
        : entry),
    })
    setNotice({ message: `Assigned ${roleLabel(grant.name)} to ${user.displayName}.` })
  }

  function addDepartment(department: ManagedDepartment) {
    setDirectory((current) => current && {
      ...current,
      departments: [...current.departments, department].sort((first, second) => first.name.localeCompare(second.name)),
    })
    setNotice({ message: `Created ${department.name}.` })
  }

  function saveDepartmentContact(department: ManagedDepartment) {
    setDirectory((current) => current && { ...current,
      departments: current.departments.map((item) => item.id === department.id ? department : item),
    })
    setNotice({ message: `Saved the escalation contact for ${department.name}.` })
  }

  function changeUserDepartment(userId: string, departmentId: string | null) {
    setDirectory((current) => current && {
      ...current,
      users: current.users.map((user) => user.id === userId ? { ...user, departmentId } : user),
    })
    setNotice({ message: 'Saved the user’s department.' })
  }

  function changeSection(next: AdminSection) {
    setNotice(null)
    if (next === 'users') setDepartmentFilter('')
    setSection(next)
  }

  function viewDepartmentUsers(departmentId: string) {
    setNotice(null)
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
  const createdUser = directory?.users.find((user) => user.id === notice?.createdUserId)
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
          <p>{showingDepartments ? 'Manage department members and escalation contacts.' : 'Create accounts and manage role assignments.'}</p>
        </div>
        <button className="primary-button dashboard-create" type="button" disabled={!directory}
          onClick={() => { setNotice(null); setEditor({ mode: showingDepartments ? 'create-department' : 'create-user' }) }}>
          <span aria-hidden="true">+</span> {showingDepartments ? 'Create department' : 'Create user'}
        </button>
      </header>
      <div className={notice ? 'directory-success admin-directory-notice' : undefined}>
        <span role="status">{notice?.message}</span>
        {createdUser && <button className="secondary-button" type="button"
          onClick={() => openRoleEditor(createdUser)}>Assign role now</button>}
      </div>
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
        <UserDirectory users={users ?? []} total={directory.users.length} departments={directory.departments}
          search={search} departmentFilter={departmentFilter} onSearch={setSearch} onDepartmentFilter={setDepartmentFilter}
          onAssignRole={openRoleEditor}
          onChangeDepartment={(user) => { setNotice(null); setEditor({ mode: 'department', user }) }} />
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
