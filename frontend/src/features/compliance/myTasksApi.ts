import { tabFetch } from '../../shared/tabSession'
import { readJsonResponse, writeWithCsrf } from '../../shared/api'
import type { Evidence, ReviewDetails, TaskStatus } from './api'

export type MyTask = {
  id: string
  title: string
  description: string
  sourceReference: string | null
  departmentName: string
  dueDate: string
  status: TaskStatus
  progressNote: string | null
  evidence: Evidence[]
  latestReview: ReviewDetails | null
}

const tasksPath = '/api/compliance/my-tasks'

function readResponse<T>(response: Response): Promise<T> {
  if (response.status === 413) throw new Error('Choose a file no larger than 5 MB.')
  return readJsonResponse<T>(response, 'You need Compliance Owner access for this task.')
}

export async function getMyTasks(signal: AbortSignal) {
  return readResponse<MyTask[]>(await tabFetch(tasksPath, { cache: 'no-store', signal }))
}

export async function saveProgress(taskId: string, note: string) {
  return readResponse<Pick<MyTask, 'status' | 'progressNote'>>(
    await writeWithCsrf(`${tasksPath}/${taskId}/progress`, { note }, 'PUT'),
  )
}

export async function sendEvidence(taskId: string, form: FormData) {
  return readResponse<{ status: TaskStatus; evidence: Evidence }>(
    await writeWithCsrf(`${tasksPath}/${taskId}/evidence`, form),
  )
}

export function ownerEvidenceUrl(taskId: string, evidenceId: string) {
  return `${tasksPath}/${taskId}/evidence/${evidenceId}`
}
