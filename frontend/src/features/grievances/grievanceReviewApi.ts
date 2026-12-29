import { tabFetch } from '../../shared/tabSession'
import { readJsonResponse, writeWithCsrf } from '../../shared/api'
import type { GrievanceTargets } from './GrievanceTargetDate'

export type GrievanceReviewItem = {
  reference: string
  subject: string
  category: string | null
  department: string | null
  proposalId: string
  officer: string
  submittedAt: string
}

export type GrievanceReviewDetails = {
  case: GrievanceReviewItem
  description: string
  proposal: string
  notes: { id: string; text: string; author: string; createdAt: string }[]
  targets: GrievanceTargets
}

const root = '/api/grievance-reviews'
const denied = 'You need Grievance Reviewer access for this workspace.'

export async function getGrievanceReviews(signal: AbortSignal) {
  return readJsonResponse<GrievanceReviewItem[]>(await tabFetch(root, { signal, cache: 'no-store' }), denied)
}

export async function getGrievanceReview(reference: string, signal: AbortSignal) {
  const response = await tabFetch(`${root}/${encodeURIComponent(reference)}`, { signal, cache: 'no-store' })
  return readJsonResponse<GrievanceReviewDetails>(response, denied)
}

export async function reviewGrievance(item: GrievanceReviewItem, approve: boolean, feedback: string) {
  const response = await writeWithCsrf(`${root}/${encodeURIComponent(item.reference)}/decision`, {
    proposalId: item.proposalId, approve, feedback,
  })
  return readJsonResponse<{ status: 'Resolved' | 'Investigating' }>(response, denied)
}
