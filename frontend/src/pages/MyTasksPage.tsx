import { useEffect, useRef, useState } from 'react'
import type { Account } from '../features/auth/api'
import type { TaskStatus } from '../features/compliance/api'
import { EvidenceList } from '../features/compliance/EvidenceList'
import { getMyTasks, ownerEvidenceUrl } from '../features/compliance/myTasksApi'
import type { MyTask } from '../features/compliance/myTasksApi'
import { MyTaskDialog } from '../features/compliance/MyTaskDialog'
import { formatDueDate, isOpenTask, isOverdue, taskStatusLabels } from '../features/compliance/taskPresentation'
import { WorkspaceLayout } from '../widgets/WorkspaceLayout'
import './compliance-register.css'

type MyTasksProps = {
  account: Account
  onSignedOut: () => void
  onOpenAdmin?: () => void
  onOpenRegister?: () => void
  onOpenGrievances?: () => void
  onOpenIntake?: () => void
}

const reviewDate = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeStyle: 'short' })

export function MyTasksPage({
  account, onSignedOut, onOpenAdmin, onOpenRegister, onOpenGrievances, onOpenIntake,
}: MyTasksProps) {
  const heading = useRef<HTMLHeadingElement>(null)
  const [tasks, setTasks] = useState<MyTask[] | null>(null)
  const [loadError, setLoadError] = useState('')
  const [attempt, setAttempt] = useState(0)
  const [filter, setFilter] = useState<TaskStatus | ''>('')
  const [selectedId, setSelectedId] = useState('')
  const [editor, setEditor] = useState<'progress' | 'evidence' | null>(null)
  const [notice, setNotice] = useState('')

  useEffect(() => { heading.current?.focus() }, [])

  useEffect(() => {
    const controller = new AbortController()
    getMyTasks(controller.signal).then(
      (items) => { if (!controller.signal.aborted) setTasks(items) },
      (failure: unknown) => {
        if (!controller.signal.aborted) {
          setLoadError(failure instanceof Error ? failure.message : 'Couldn’t load your tasks.')
        }
      },
    )
    return () => controller.abort()
  }, [attempt])

  function saveTask(task: MyTask, message: string) {
    setTasks((current) => current?.map((entry) => entry.id === task.id ? task : entry) ?? null)
    setFilter('')
    setSelectedId(task.id)
    setNotice(message)
  }

  const shown = tasks?.filter((task) => !filter || task.status === filter) ?? []
  const selected = shown.find((task) => task.id === selectedId) ?? shown[0]
  return (
    <WorkspaceLayout name={account.displayName} role="Compliance Owner" onSignedOut={onSignedOut}
      navigation={(
        <>
          {onOpenAdmin && <button className="admin-nav-link" type="button" onClick={onOpenAdmin}>Administration</button>}
          {onOpenRegister && <button className="admin-nav-link" type="button" onClick={onOpenRegister}>Obligation register</button>}
          <button className="admin-nav-link" type="button" aria-current="page" onClick={() => heading.current?.focus()}>My Tasks</button>
          {onOpenGrievances && <button className="admin-nav-link" type="button" onClick={onOpenGrievances}>My grievances</button>}
          {onOpenIntake && <button className="admin-nav-link" type="button" onClick={onOpenIntake}>Intake queue</button>}
        </>
      )}>
      <header className="directory-heading">
        <div>
          <h1 ref={heading} tabIndex={-1}>My Tasks</h1>
          <p>Track due dates, update progress, and submit evidence for review.</p>
        </div>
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
      ) : !tasks ? <p className="directory-state" role="status">Loading tasks…</p> : (
        <div className="compliance-register">
          <section className="directory-card obligation-register-list" aria-labelledby="owner-task-list-title">
            <div className="directory-tools">
              <div>
                <h2 id="owner-task-list-title">Assigned tasks</h2>
                <p>{shown.length} of {tasks.length} tasks</p>
              </div>
              {tasks.length > 0 && (
                <label className="directory-department-filter">
                  <span className="sr-only">Filter by status</span>
                  <select value={filter} onChange={(event) => setFilter(event.target.value as TaskStatus | '')}>
                    <option value="">All statuses</option>
                    {Object.entries(taskStatusLabels).map(([status, label]) => <option key={status} value={status}>{label}</option>)}
                  </select>
                </label>
              )}
            </div>
            {shown.length === 0 ? (
              <p className="directory-state">{filter ? 'No tasks match this status.' : 'You have no assigned tasks in your scope.'}</p>
            ) : (
              <ul className="obligation-list">
                {shown.map((task) => (
                  <li key={task.id}>
                    <button className="obligation-list-item" type="button" aria-pressed={selected?.id === task.id}
                      onClick={() => { setSelectedId(task.id); setNotice('') }}>
                      <span className="obligation-list-title">{task.title}</span>
                      <span className="obligation-list-department">{task.departmentName} · <time dateTime={task.dueDate}>{formatDueDate(task.dueDate)}</time></span>
                      <span className={`obligation-list-count user-status ${isOverdue(task.dueDate, task.status) ? 'overdue' : 'active'}`}>
                        {isOverdue(task.dueDate, task.status) ? 'Overdue' : taskStatusLabels[task.status]}
                      </span>
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </section>
          {selected && (
            <section className="directory-card obligation-details" aria-labelledby="owner-task-title">
              <div className="obligation-summary">
                <h2 id="owner-task-title">{selected.title}</h2>
                <p className="obligation-description">{selected.description}</p>
                <dl className="obligation-source task-metadata">
                  <div><dt>Due date</dt><dd><time dateTime={selected.dueDate}>{formatDueDate(selected.dueDate)}</time></dd></div>
                  <div><dt>Status</dt><dd>{taskStatusLabels[selected.status]}</dd></div>
                  {selected.sourceReference && <div><dt>Source reference</dt><dd>{selected.sourceReference}</dd></div>}
                </dl>
              </div>
              {selected.latestReview && (
                <div className="owner-task-section">
                  <h3>Latest review</h3>
                  <p className="review-outcome">
                    <strong>{selected.latestReview.decision === 'Approved' ? 'Approved' : 'Changes requested'}</strong>
                    <time dateTime={selected.latestReview.reviewedAt}>
                      {reviewDate.format(new Date(selected.latestReview.reviewedAt))}
                    </time>
                  </p>
                  {selected.latestReview.note && <p className="obligation-description">{selected.latestReview.note}</p>}
                </div>
              )}
              <div className="owner-task-section">
                <h3>Progress</h3>
                <p className="obligation-description">{selected.progressNote || 'No progress note yet.'}</p>
              </div>
              <div className="owner-task-section">
                <h3>Evidence</h3>
                {selected.evidence.length > 0
                  ? <EvidenceList files={selected.evidence} downloadUrl={(id) => ownerEvidenceUrl(selected.id, id)} />
                  : <p className="obligation-description">No evidence submitted yet.</p>}
              </div>
              {isOpenTask(selected.status) && (
                <div className="owner-task-section task-options">
                  <button className="secondary-button" type="button" onClick={() => { setNotice(''); setEditor('progress') }}>Update progress</button>
                  <button className="primary-button" type="button" onClick={() => { setNotice(''); setEditor('evidence') }}>Submit evidence</button>
                </div>
              )}
            </section>
          )}
        </div>
      )}
      {editor && selected && <MyTaskDialog mode={editor} task={selected} onSaved={saveTask} onClose={() => setEditor(null)} />}
    </WorkspaceLayout>
  )
}
