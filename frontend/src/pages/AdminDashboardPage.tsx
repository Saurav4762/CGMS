import { useEffect, useRef, useState } from 'react'
import { createDepartment, getDirectory, inviteStaff, revokeRole, roleLabel, setStaffActive } from '../features/admin/api'
import type { AdminDirectory, ManagedDepartment, ManagedUser, RoleGrant } from '../features/admin/api'
import { FormDialog } from '../shared/FormDialog'
import { DepartmentDirectory } from '../features/admin/DepartmentDirectory'
import { GrievanceCategories } from '../features/admin/GrievanceCategories'
import { WorkflowDeadlines } from '../features/admin/WorkflowDeadlines'
import { AuditLog } from '../features/admin/AuditLog'
import { UserDialog } from '../features/admin/UserDialog'
import { StudentRoster } from '../features/admin/StudentRoster'
import { StaffInvitations } from '../features/admin/StaffInvitations'
import { UserDirectory } from '../features/admin/UserDirectory'
import type { Account } from '../features/auth/api'
import { AdminLayout } from '../widgets/AdminLayout'
import { ReportingDashboard } from '../features/admin/ReportingDashboard'
import type { AdminSection } from '../widgets/AdminLayout'
import { readTabSelection, rememberTabSelection } from '../shared/tabNavigation'
import './admin-dashboard.css'

type AdminDashboardProps = {
  account: Account; onSignedOut: () => void; onOpenCompliance?: () => void;
  onOpenTasks?: () => void; onOpenGrievances?: () => void; onOpenIntake?: () => void
}
type Editor = { mode: 'invite-staff' | 'create-department' } | { mode: 'assign' | 'department' | 'active'; user: ManagedUser }
  | { mode: 'revoke'; user: ManagedUser; grant: RoleGrant }

const adminSections: readonly AdminSection[] = ['users', 'departments', 'student-roster', 'grievance-categories', 'workflow-deadlines', 'reporting', 'audit']

export function AdminDashboardPage({
  account, onSignedOut, onOpenCompliance, onOpenTasks, onOpenGrievances, onOpenIntake,
}: AdminDashboardProps) {
  const [directory, setDirectory] = useState<AdminDirectory | null>(null)
  const [loadError, setLoadError] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [search, setSearch] = useState('')
  const [section, setSection] = useState(() => readTabSelection(account.navigationSessionId, 'admin-section', adminSections, 'users'))
  const [departmentFilter, setDepartmentFilter] = useState('')
  const [editor, setEditor] = useState<Editor | null>(null)
  const [notice, setNotice] = useState<{ message: string } | null>(null)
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

  function refreshDirectory() {
    setLoadError('')
    setAttempt((current) => current + 1)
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
    rememberTabSelection(account.navigationSessionId, 'admin-section', next)
    setSection(next)
  }

  function viewDepartmentUsers(departmentId: string) {
    changeSection('users')
    setSearch('')
    setDepartmentFilter(departmentId)
  }

  const query = search.trim().toLowerCase()
  const membership = departmentFilter === 'unassigned' ? null : departmentFilter || undefined
  const users = directory?.users
    .filter((user) => membership === undefined || user.departmentId === membership)
    .filter((user) => user.displayName.toLowerCase().includes(query) || user.email.toLowerCase().includes(query))
    .sort((first, second) => first.displayName.localeCompare(second.displayName) || first.email.localeCompare(second.email))
  const showingDepartments = section === 'departments'

  return (
    <AdminLayout name={account.displayName} onSignedOut={onSignedOut} onOpenCompliance={onOpenCompliance}
      onOpenTasks={onOpenTasks} onOpenGrievances={onOpenGrievances} onOpenIntake={onOpenIntake}
      section={section} onSectionChange={changeSection}>
      {section === 'student-roster' ? <StudentRoster /> : section === 'reporting' ? <ReportingDashboard /> : section === 'audit' ? <AuditLog />
        : section === 'grievance-categories' ? <GrievanceCategories departments={directory?.departments ?? []} />
          : section === 'workflow-deadlines' ? <WorkflowDeadlines /> : <>
      <header className="directory-heading">
        <div>
          <h1 ref={heading} tabIndex={-1}>{showingDepartments ? 'Departments' : 'User management'}</h1>
          <p>{showingDepartments ? 'Manage department members and escalation contacts.' : 'Invite staff and manage their department and role assignments.'}</p>
        </div>
        <div className="directory-actions">
          {!showingDepartments && <button className="secondary-button" type="button" onClick={refreshDirectory}>Refresh directory</button>}
          <button className="primary-button dashboard-create" type="button" disabled={!directory}
            onClick={() => { setNotice(null); setEditor({ mode: showingDepartments ? 'create-department' : 'invite-staff' }) }}>
            <span aria-hidden="true">+</span> {showingDepartments ? 'Create department' : 'Invite staff'}
          </button>
        </div>
      </header>
      <div className={notice ? 'directory-success admin-directory-notice' : undefined}>
        <span role="status">{notice?.message}</span>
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
        <>
          <UserDirectory users={users ?? []} total={directory.users.length} departments={directory.departments}
            search={search} departmentFilter={departmentFilter} onSearch={setSearch} onDepartmentFilter={setDepartmentFilter}
            onAssignRole={openRoleEditor}
            onChangeActive={(user) => { setNotice(null); setEditor({ mode: 'active', user }) }}
            onRevokeRole={(user, grant) => { setNotice(null); setEditor({ mode: 'revoke', user, grant }) }}
            onChangeDepartment={(user) => { setNotice(null); setEditor({ mode: 'department', user }) }} />
          <StaffInvitations revision={attempt} refresh={refreshDirectory} />
        </>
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
      {editor?.mode === 'invite-staff' && (
        <FormDialog title="Invite staff" submitLabel="Send invitation" onClose={() => setEditor(null)}
          onSubmit={async (fields) => {
            const sent = await inviteStaff(String(fields.get('email') ?? ''), String(fields.get('department') ?? '') || null,
              String(fields.get('role') ?? '') || null)
            setNotice({ message: "Invitation sent to " + sent.email + "." })
            refreshDirectory()
          }}>
          <div className="field">
            <label htmlFor="staff-invite-email">Email address</label>
            <input id="staff-invite-email" name="email" type="email" maxLength={254} required />
          </div>
          <div className="field">
            <label htmlFor="staff-invite-department">Department</label>
            <select id="staff-invite-department" name="department" aria-describedby="staff-invite-department-hint">
              <option value="">Unassigned</option>
              {directory?.departments.map((department) =>
                <option key={department.id} value={department.id}>{department.name}</option>)}
            </select>
            <p className="field-hint" id="staff-invite-department-hint">Staff join this department when they accept.</p>
          </div>
          <div className="field">
            <label htmlFor="staff-invite-role">Role</label>
            <select id="staff-invite-role" name="role" aria-describedby="staff-invite-role-hint">
              <option value="">Assign later</option>
              {directory?.roles.map((role) => <option key={role.id} value={role.id}>{roleLabel(role.name)}</option>)}
            </select>
            <p className="field-hint" id="staff-invite-role-hint">The role starts when staff accept. With no department, the role applies organization-wide.</p>
          </div>
        </FormDialog>
      )}
      {editor?.mode === 'department' && directory && (
        <UserDialog mode="department" user={editor.user} departments={directory.departments}
          onDepartmentChanged={changeUserDepartment} onClose={() => setEditor(null)} />
      )}
      {editor?.mode === 'assign' && directory && (
        <UserDialog mode="assign" user={editor.user} roles={directory.roles} departments={directory.departments}
          onAssigned={addRole} onClose={() => setEditor(null)} />
      )}
      {editor?.mode === 'revoke' && <FormDialog title="Remove role" submitLabel="Remove role"
        description={`Remove ${roleLabel(editor.grant.name)} for ${editor.user.displayName} at ${editor.grant.departmentId
          ? directory?.departments.find(department => department.id === editor.grant.departmentId)?.name ?? 'this department'
          : 'organization-wide scope'}?`}
        onClose={() => setEditor(null)} onSubmit={async () => {
          const grant = await revokeRole(editor.user.id, editor.grant)
          setDirectory(current => current && { ...current, users: current.users.map(user => user.id === editor.user.id
            ? { ...user, roles: user.roles.filter(role => role.roleId !== grant.roleId || role.departmentId !== grant.departmentId) }
            : user) })
          setNotice({ message: 'Removed the role assignment.' })
        }} />}
      {editor?.mode === 'active' && <FormDialog
        title={editor.user.isActive ? 'Deactivate staff' : 'Reactivate staff'}
        submitLabel={editor.user.isActive ? 'Deactivate staff' : 'Reactivate staff'}
        description={editor.user.isActive
          ? `${editor.user.displayName} will lose access. Their roles and history will be kept. Review ${editor.user.openCases} open officer cases and ${editor.user.openTasks} incomplete tasks for reassignment.`
          : `${editor.user.displayName} will regain access with their saved roles.`}
        onClose={() => setEditor(null)} onSubmit={async () => {
          const result = await setStaffActive(editor.user.id, !editor.user.isActive)
          setDirectory(current => current && { ...current, users: current.users.map(user => user.id === result.userId
            ? { ...user, isActive: result.isActive } : user) })
          setNotice({ message: result.isActive ? 'Staff account reactivated.' : 'Staff account deactivated.' })
        }} />}
      </>}
    </AdminLayout>
  )
}
