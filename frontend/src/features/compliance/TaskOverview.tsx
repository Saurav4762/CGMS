import type { ReactNode } from 'react'
import type { TaskStatus } from './api'
import { formatDueDate, isOverdue, taskStatusLabels } from './taskPresentation'

export function TaskStatusBadge({ status }: { status: TaskStatus }) {
  return <span className={`task-status task-status-${status}`}>{taskStatusLabels[status]}</span>
}

export function TaskDueDate({ date, status, showLabel = false }: { date: string; status: TaskStatus; showLabel?: boolean }) {
  return (
    <span className="task-due-date">
      {showLabel && 'Due '}
      <time dateTime={date}>{formatDueDate(date)}</time>
      {isOverdue(date, status) && <span className="task-overdue">Overdue</span>}
    </span>
  )
}

export function TaskOverview({ headingId, title, status, dueDate }: {
  headingId: string; title: string; status: TaskStatus; dueDate: string
}) {
  return (
    <header className="obligation-summary">
      <div className="task-heading">
        <h2 id={headingId}>{title}</h2>
        <span><span className="sr-only">Task status: </span><TaskStatusBadge status={status} /></span>
      </div>
      <p className="task-overview-due"><TaskDueDate date={dueDate} status={status} showLabel /></p>
    </header>
  )
}

export function ComplianceNextAction({ hint, children }: { hint: string; children?: ReactNode }) {
  return (
    <div className="owner-task-section compliance-next-action">
      <h3>Next action</h3>
      <p>{hint}</p>
      {children && <div className="task-options">{children}</div>}
    </div>
  )
}

export function ComplianceDetailJump({ target, children }: { target: string; children: ReactNode }) {
  return (
    <a className="compliance-detail-jump" href={`#${target}`} onClick={(event) => {
      const detail = document.getElementById(target)
      if (!detail) return
      event.preventDefault()
      detail.focus({ preventScroll: true })
      detail.scrollIntoView({ block: 'start' })
    }}>{children}</a>
  )
}
