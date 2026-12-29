import { tabFetch } from '../../shared/tabSession'
import { readJsonResponse, writeWithCsrf } from '../../shared/api'
import type { Evidence, ReviewDecision, ReviewDetails } from './api'

export type QueuedReview = {
  taskId: string
  obligationId: string
  title: string
  description: string
  sourceReference: string | null
  departmentName: string
  ownerName: string
  dueDate: string
  progressNote: string | null
  evidence: Evidence
}

const queuePath = '/api/compliance/review-queue'
const accessDenied = 'You don’t have Compliance Manager access for this review.'

export async function getReviewQueue(signal: AbortSignal) {
  return readJsonResponse<QueuedReview[]>(await tabFetch(queuePath, { cache: 'no-store', signal }), accessDenied)
}

export async function recordReview(item: QueuedReview, decision: ReviewDecision, note: string) {
  const response = await writeWithCsrf(`${queuePath}/${item.taskId}/decision`, {
    evidenceId: item.evidence.id, decision, note,
  })
  return readJsonResponse<ReviewDetails>(response, accessDenied)
}

export function reviewEvidenceUrl(item: QueuedReview) {
  return `/api/compliance/obligations/${item.obligationId}/tasks/${item.taskId}/evidence/${item.evidence.id}`
}
