import { useEffect, useRef, useState } from 'react'
import type { Account } from '../features/auth/api'
import { getRegister, reassignTask } from '../features/compliance/api'
import type { ComplianceTask, Obligation, Register } from '../features/compliance/api'
import { ObligationDetails } from '../features/compliance/ObligationDetails'
import { ObligationDialog } from '../features/compliance/ObligationDialog'
import { ComplianceDetailJump } from '../features/compliance/TaskOverview'
import { ComplianceNavigation } from '../widgets/ComplianceNavigation'
import { WorkspaceLayout } from '../widgets/WorkspaceLayout'
import { FormDialog } from '../shared/FormDialog'
import './compliance-register.css'

type ComplianceRegisterProps = {
  account: Account; onSignedOut: () => void; onOpenAdmin?: () => void;
  onOpenTasks?: () => void; onOpenReviewQueue: () => void; onOpenGrievances?: () => void; onOpenIntake?: () => void
}

export function ComplianceRegisterPage({
  account, onSignedOut, onOpenAdmin, onOpenTasks, onOpenReviewQueue, onOpenGrievances, onOpenIntake,
}: ComplianceRegisterProps) {
  const [register, setRegister] = useState<Register | null>(null)
  const [loadError, setLoadError] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [search, setSearch] = useState('')
  const [departmentFilter, setDepartmentFilter] = useState('')
  const [selectedId, setSelectedId] = useState('')
  const [editor, setEditor] = useState<'create' | 'assign' | null>(null)
  const [reassigning, setReassigning] = useState<{ obligationId: string; task: ComplianceTask } | null>(null)
  const [notice, setNotice] = useState('')
  const heading = useRef<HTMLHeadingElement>(null)

  useEffect(() => {
    heading.current?.focus()
  }, [])

  useEffect(() => {
    const controller = new AbortController()
    getRegister(controller.signal).then(
      (data) => { if (!controller.signal.aborted) setRegister(data) },
      (failure: unknown) => {
        if (!controller.signal.aborted) {
          setLoadError(failure instanceof Error ? failure.message : 'Couldn’t load the obligation register.')
        }
      },
    )
    return () => controller.abort()
  }, [attempt])

  function addObligation(obligation: Obligation) {
    setRegister((current) => current && {
      ...current, obligations: [...current.obligations, obligation],
    })
    setSearch('')
    setDepartmentFilter('')
    setSelectedId(obligation.id)
    setNotice(`Created ${obligation.title}.`)
  }

  function addTask(obligationId: string, task: ComplianceTask) {
    setRegister((current) => current && {
      ...current,
      obligations: current.obligations.map((obligation) => obligation.id === obligationId
        ? { ...obligation, tasks: [...obligation.tasks, task].sort((first, second) => first.dueDate.localeCompare(second.dueDate)) }
        : obligation),
    })
    setNotice(`Assigned a task to ${task.ownerName}.`)
  }

  const query = search.trim().toLowerCase()
  const obligations = (register?.obligations ?? [])
    .filter((item) => !departmentFilter || item.departmentId === departmentFilter)
    .filter((item) => item.title.toLowerCase().includes(query) || item.sourceReference?.toLowerCase().includes(query))
    .sort((first, second) => first.title.localeCompare(second.title))
  const selected = obligations.find((item) => item.id === selectedId) ?? obligations[0]
  const assignees = register?.assignees.filter((user) => user.departmentId === selected?.departmentId) ?? []
  const departments = new Map(register?.departments.map((department) => [department.id, department.name]))

  return (
    <WorkspaceLayout auditEndpoint="/api/compliance/audit-log" name={account.displayName} role="Compliance Manager" onSignedOut={onSignedOut}
      navigation={
        <ComplianceNavigation current="register" onOpenAdmin={onOpenAdmin} onOpenRegister={() => heading.current?.focus()}
          onOpenReviewQueue={onOpenReviewQueue} onOpenTasks={onOpenTasks} onOpenGrievances={onOpenGrievances}
          onOpenIntake={onOpenIntake} />
      }>
      <header className="directory-heading">
        <div>
          <h1 ref={heading} tabIndex={-1}>Obligation register</h1>
        </div>
        <button className="primary-button dashboard-create" type="button"
          disabled={!register?.departments.length} onClick={() => { setNotice(''); setEditor('create') }}>
          <span aria-hidden="true">+</span> Create obligation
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
      ) : !register ? <p className="directory-state" role="status">Loading obligations…</p> : (
        <div className="compliance-register">
          <section className="directory-card obligation-register-list" aria-labelledby="register-list-title">
            <div className="directory-tools">
              <div>
                <h2 id="register-list-title">Obligations</h2>
                <p>{obligations.length} of {register.obligations.length}</p>
              </div>
              {register.departments.length > 1 && (
                <label className="directory-department-filter">
                  <span className="sr-only">Filter by department</span>
                  <select value={departmentFilter} onChange={(event) => setDepartmentFilter(event.target.value)}>
                    <option value="">All departments</option>
                    {register.departments.map((department) => <option key={department.id} value={department.id}>{department.name}</option>)}
                  </select>
                </label>
              )}
              <label className="directory-search">
                <span className="sr-only">Search obligations</span>
                <input type="search" placeholder="Search title or reference" value={search}
                  onChange={(event) => setSearch(event.target.value)} />
              </label>
            </div>
            {selected && <ComplianceDetailJump target="selected-obligation">Go to selected obligation</ComplianceDetailJump>}
            {obligations.length > 0 ? (
              <ul className="obligation-list">
                {obligations.map((item) => (
                  <li key={item.id}>
                    <button className="obligation-list-item" type="button"
                      aria-pressed={selected?.id === item.id} onClick={() => { setNotice(''); setSelectedId(item.id) }}>
                      <span className="obligation-list-title">{item.title}</span>
                      <span className="obligation-list-department">{departments.get(item.departmentId)}</span>
                      <span className="obligation-list-count">{item.tasks.length} {item.tasks.length === 1 ? 'task' : 'tasks'}</span>
                    </button>
                  </li>
                ))}
              </ul>
            ) : (
              <p className="directory-state">{query || departmentFilter ? 'No obligations match the current filters.'
                : register.departments.length > 0 ? 'No obligations have been created.'
                : 'Ask an administrator to set up a department before creating obligations.'}</p>
            )}
          </section>
          {selected && <ObligationDetails obligation={selected} canAssign={assignees.length > 0}
            onAssign={() => { setNotice(''); setEditor('assign') }} onOpenReviewQueue={onOpenReviewQueue}
            onReassign={(task) => { setNotice(''); setReassigning({ obligationId: selected.id, task }) }} />}
        </div>
      )}
      {editor === 'create' && register && <ObligationDialog mode="create" departments={register.departments}
        selectedDepartment={departmentFilter} onCreated={addObligation} onClose={() => setEditor(null)} />}
      {editor === 'assign' && selected && <ObligationDialog mode="assign" obligation={selected} assignees={assignees}
        onAssigned={addTask} onClose={() => setEditor(null)} />}
      {reassigning && <FormDialog title="Reassign task" submitLabel="Reassign task"
        description={`Current owner: ${reassigning.task.ownerName}. The due date, progress and evidence stay with the task.`}
        onClose={() => setReassigning(null)} onSubmit={async (fields) => {
          const owner = await reassignTask(reassigning.obligationId, reassigning.task.id, String(fields.get('ownerId') ?? ''))
          setRegister(current => current && { ...current, obligations: current.obligations.map(obligation =>
            obligation.id === reassigning.obligationId ? { ...obligation, tasks: obligation.tasks.map(task =>
              task.id === reassigning.task.id ? { ...task, ...owner } : task) } : obligation) })
          setNotice(`Reassigned the task to ${owner.ownerName}.`)
        }}>
        <div className="field"><label htmlFor="replacement-owner">New owner</label>
          <select id="replacement-owner" name="ownerId" required>
            <option value="">Choose a Compliance Owner</option>
            {assignees.filter(user => user.id !== reassigning.task.ownerId).map(user =>
              <option key={user.id} value={user.id}>{user.displayName} · {user.email}</option>)}
          </select>
        </div>
      </FormDialog>}
    </WorkspaceLayout>
  )
}
