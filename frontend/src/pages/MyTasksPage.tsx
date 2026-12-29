import { WorkspaceNavButton } from '../widgets/WorkspaceNavButton'
import { useEffect, useRef, useState } from 'react'
import type { Account } from '../features/auth/api'
import type { TaskStatus } from '../features/compliance/api'
import { EvidenceList } from '../features/compliance/EvidenceList'
import { getMyTasks, ownerEvidenceUrl } from '../features/compliance/myTasksApi'
import type { MyTask } from '../features/compliance/myTasksApi'
import { MyTaskDialog } from '../features/compliance/MyTaskDialog'
import { isOpenTask, taskStatusLabels } from '../features/compliance/taskPresentation'
import { ComplianceDetailJump, ComplianceNextAction, TaskDueDate, TaskOverview, TaskStatusBadge } from '../features/compliance/TaskOverview'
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

const ownerNextAction: Record<TaskStatus, string> = {
  Assigned: 'Update progress as you work, then submit evidence when it’s ready.',
  InProgress: 'Submit evidence when the work is ready for review.',
  ChangesRequested: 'Read the reviewer’s feedback below and submit revised evidence.',
  AwaitingReview: 'Your evidence is with the reviewer. Check back here for their decision.',
  Completed: 'Your evidence was approved. This task is complete.',
}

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
    <WorkspaceLayout auditEndpoint="/api/compliance/my-tasks/audit-log" name={account.displayName} role="Compliance Owner" onSignedOut={onSignedOut}
      navigation={(
        <>
          {onOpenAdmin && <WorkspaceNavButton onClick={onOpenAdmin}>Administration</WorkspaceNavButton>}
          {onOpenRegister && <WorkspaceNavButton onClick={onOpenRegister}>Obligation register</WorkspaceNavButton>}
          <WorkspaceNavButton aria-current="page" onClick={() => heading.current?.focus()}>My Tasks</WorkspaceNavButton>
          {onOpenGrievances && <WorkspaceNavButton onClick={onOpenGrievances}>My grievances</WorkspaceNavButton>}
          {onOpenIntake && <WorkspaceNavButton onClick={onOpenIntake}>Intake queue</WorkspaceNavButton>}
        </>
      )}>
      <header className="directory-heading">
        <div>
          <h1 ref={heading} tabIndex={-1}>My Tasks</h1>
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
            {selected && <ComplianceDetailJump target="selected-task">Go to selected task</ComplianceDetailJump>}
            {shown.length === 0 ? (
              <p className="directory-state">{filter ? 'No tasks match this status.' : 'You have no assigned tasks in your scope.'}</p>
            ) : (
              <ul className="obligation-list">
                {shown.map((task) => (
                  <li key={task.id}>
                    <button className="obligation-list-item" type="button" aria-pressed={selected?.id === task.id}
                      onClick={() => { setSelectedId(task.id); setNotice('') }}>
                      <span className="obligation-list-title">{task.title}</span>
                      <span className="obligation-list-department">{task.departmentName}</span>
                      <span className="obligation-list-count"><TaskStatusBadge status={task.status} /></span>
                      <span className="obligation-list-due"><TaskDueDate date={task.dueDate} status={task.status} showLabel /></span>
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </section>
          {selected && (
            <section id="selected-task" tabIndex={-1} className="directory-card obligation-details" aria-labelledby="owner-task-title">
              <TaskOverview headingId="owner-task-title" title={selected.title} status={selected.status} dueDate={selected.dueDate} />
              <ComplianceNextAction hint={ownerNextAction[selected.status]}>
                {isOpenTask(selected.status) && <>
                  <button className="secondary-button" type="button" onClick={() => { setNotice(''); setEditor('progress') }}>Update progress</button>
                  <button className="primary-button" type="button" onClick={() => { setNotice(''); setEditor('evidence') }}>Submit evidence</button>
                </>}
              </ComplianceNextAction>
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
                <h3>Task details</h3>
                <p className="obligation-description">{selected.description}</p>
                {selected.sourceReference && <dl className="obligation-source">
                  <div><dt>Source reference</dt><dd>{selected.sourceReference}</dd></div>
                </dl>}
              </div>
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
            </section>
          )}
        </div>
      )}
      {editor && selected && <MyTaskDialog mode={editor} task={selected} onSaved={saveTask} onClose={() => setEditor(null)} />}
    </WorkspaceLayout>
  )
}
