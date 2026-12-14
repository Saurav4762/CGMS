import type { TaskStatus } from './api'

export const taskStatusLabels: Record<TaskStatus, string> = {
  Assigned: 'Assigned',
  InProgress: 'In progress',
  AwaitingReview: 'Awaiting review',
  ChangesRequested: 'Changes requested',
  Completed: 'Completed',
}

export function isOpenTask(status: TaskStatus) {
  return status === 'Assigned' || status === 'InProgress' || status === 'ChangesRequested'
}

const dueDateFormat = new Intl.DateTimeFormat(undefined, { dateStyle: 'medium', timeZone: 'UTC' })

export function formatDueDate(date: string) {
  return dueDateFormat.format(new Date(`${date}T00:00:00Z`))
}

export function isOverdue(dueDate: string, status: TaskStatus) {
  const today = new Date()
  const year = today.getFullYear()
  const month = String(today.getMonth() + 1).padStart(2, '0')
  const day = String(today.getDate()).padStart(2, '0')
  return isOpenTask(status) && dueDate < `${year}-${month}-${day}`
}
